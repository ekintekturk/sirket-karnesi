using System.Text.RegularExpressions;
using Shouldly;
using Xunit;
using YamlDotNet.Core;
using YamlDotNet.Core.Events;
using YamlDotNet.Serialization;

namespace SirketKarnesi.Architecture.Tests;

/// <summary>
/// AC-9, plan 0001: the table owner's credentials stay in the migration step. The check is an allow
/// list over every service: one that is not named here may receive no database secret at all.
/// </summary>
public sealed partial class ComposeCredentialTests
{
    private static readonly Dictionary<string, (string[] Variables, string? User)> Allowed = new()
    {
        ["postgres"] = (["POSTGRES_PASSWORD", "APP_MIGRATOR_PASSWORD", "APP_RUNTIME_PASSWORD"], null),
        ["migrate"] = (["APP_MIGRATOR_PASSWORD"], "app_migrator"),
        ["api"] = (["APP_RUNTIME_PASSWORD", "AUTH_TOKEN_KEY", "AUTH_DIGEST_KEY"], "app_runtime"),
        ["cli"] = (["APP_RUNTIME_PASSWORD"], "app_runtime"),
    };

    /// <summary>The only mounts, word for word: any other could carry .env into a container.</summary>
    private static readonly Dictionary<string, string[]> AllowedVolumes = new()
    {
        ["postgres"] =
        [
            "postgres:/var/lib/postgresql",
            "./deploy/postgres/init-roles.sh:/docker-entrypoint-initdb.d/init-roles.sh:ro",
        ],
        ["cli"] = ["./deploy/sample:/sample:ro"],
    };

    /// <summary>Keys that could bring in settings this test does not see.</summary>
    private static readonly string[] OpaqueKeys = ["env_file", "extends", "secrets", "configs", "volumes_from"];

    [Fact]
    public void Every_service_receives_only_the_credentials_it_is_allowed()
    {
        var files = ComposeFiles();
        files.ShouldContain(file => Path.GetFileName(file) == "compose.yaml");
        files.SelectMany(file => Violations(File.ReadAllText(file))).ShouldBeEmpty();
        string[] required = [.. Allowed.Keys, "public-api", "web"];
        required.ShouldBeSubsetOf(Services(Repository.Read("compose.yaml")).Keys);
    }

    [Fact]
    public void Migration_runs_in_its_own_container()
    {
        var services = Services(Repository.Read("compose.yaml"));
        services.Where(s => Text(s.Value).Contains("app_migrator;", StringComparison.Ordinal))
            .Select(s => s.Key).ShouldBe(["migrate"]);
        Repository.Read("src/backend/Dockerfile").ShouldNotContain("migrator", Case.Insensitive);
    }

    /// <summary>The account that sees past row-level security exists in the integration tests only.</summary>
    [Fact]
    public void No_shipped_configuration_holds_an_account_that_bypasses_isolation()
    {
        string[] hosts = ["Api", "PublicApi", "Cli"];
        var settings = hosts
            .SelectMany(host => Directory.EnumerateFiles(
                Repository.Path($"src/backend/{host}"), "*.json", SearchOption.AllDirectories))
            .Where(file => Path.GetFileName(file) != "packages.lock.json" && !BuildOutput().IsMatch(file))
            .ToList();
        settings.ShouldNotBeEmpty();
        settings.Where(file => File.ReadAllText(file).Contains("ConnectionStrings", StringComparison.OrdinalIgnoreCase))
            .ShouldBeEmpty("connection strings come from the environment, never from a file");

        Directory.EnumerateFiles(Repository.Path("src/backend"), "*.cs", SearchOption.AllDirectories)
            .Where(file => Superuser().IsMatch(File.ReadAllText(file)))
            .ShouldBeEmpty();

        Services(Repository.Read("compose.yaml"))
            .Where(service => service.Key != "postgres" && Superuser().IsMatch(Text(service.Value)))
            .Select(service => service.Key).ShouldBeEmpty();

        var roles = Repository.Read("deploy/postgres/init-roles.sh").Split('\n')
            .Where(line => line.StartsWith("CREATE ROLE", StringComparison.Ordinal)).ToList();
        roles.Count.ShouldBe(3);
        roles.ShouldAllBe(line => line.Contains("NOSUPERUSER") && line.Contains("NOBYPASSRLS"));
        roles.Single(line => line.Contains("app_sign_in_lookup")).ShouldContain(" NOLOGIN ");
    }

    [Theory]
    [InlineData("environment: { ConnectionStrings__Migrator: x }")]
    [InlineData("environment: [APP_MIGRATOR_PASSWORD]")]
    [InlineData("environment: { A: 'Username=app_runtime;Password=${OTHER_PASSWORD}' }")]
    [InlineData("environment: { A: 'Username=postgres;Password=x' }")]
    [InlineData("environment: { A: 'User Name=postgres;Password=x' }")]
    [InlineData("environment: { A: 'UserId=postgres;Password=x' }")]
    [InlineData("environment: { A: 'UID=postgres;Password=x' }")]
    [InlineData("env_file: .env")]
    [InlineData("volumes: ['./.env:/app/.env']")]
    [InlineData("volumes: ['./:/repo:ro']")]
    [InlineData("volumes: [{ type: bind, source: ., target: /repo }]")]
    [InlineData("environment: { P: '${POSTGRES_PASSWORD}' }")]
    [InlineData("<<: *owner")]
    public void A_leak_is_reported(string leak)
    {
        foreach (var service in new[] { "api", "public-api", "web", "a-later-host" })
        {
            Violations($$"""
                x-owner: &owner
                  environment: { ConnectionStrings__Migrator: x }
                services:
                  {{service}}:
                    image: x
                    {{leak}}
                """).ShouldNotBeEmpty(service);
        }
    }

    [Fact]
    public void Another_file_pulled_in_is_reported() =>
        Violations("include: [other.yaml]\nservices: { api: { image: x } }").ShouldNotBeEmpty();

    /// <summary>Every file compose would read on its own, an override included.</summary>
    private static List<string> ComposeFiles() =>
        [.. Directory.EnumerateFiles(Repository.Path("."))
            .Where(file => ComposeFileName().IsMatch(Path.GetFileName(file)))];

    private static IEnumerable<string> Violations(string yaml)
    {
        var compose = Load(yaml);
        if (compose.Include is not null)
        {
            yield return "'include' pulls in a file this test does not read";
        }

        foreach (var (name, service) in compose.Services)
        {
            var (variables, user) = Allowed.GetValueOrDefault(name, ([], null));
            foreach (var key in service.Keys.Intersect(OpaqueKeys))
            {
                yield return $"{name}: '{key}' can carry settings this test cannot see";
            }

            var mounts = service.GetValueOrDefault("volumes") switch
            {
                null => [],
                List<object> list => list.Select(mount => mount as string ?? "a mount in long form"),
                _ => ["volumes in an unknown form"],
            };
            foreach (var mount in mounts.Except(AllowedVolumes.GetValueOrDefault(name, [])))
            {
                yield return $"{name}: mounts {mount}";
            }

            var text = Text(service);
            if (EnvFile().IsMatch(text))
            {
                yield return $"{name}: refers to an .env file";
            }

            if (text.Contains("migrator", StringComparison.OrdinalIgnoreCase)
                && !variables.Contains("APP_MIGRATOR_PASSWORD"))
            {
                yield return $"{name}: refers to the migrator";
            }

            foreach (var variable in Variable().Matches(text).Select(m => m.Groups[1].Value).Except(variables))
            {
                yield return $"{name}: receives {variable}";
            }

            foreach (var other in UserName().Matches(text).Select(m => m.Groups[1].Value).Where(u => u != user))
            {
                yield return $"{name}: connects as {other}";
            }
        }
    }

    private static Dictionary<string, Dictionary<string, object>> Services(string yaml) => Load(yaml).Services;

    private static ComposeFile Load(string yaml)
    {
        var parser = new MergingParser(new Parser(new StringReader(yaml)));
        parser.Consume<StreamStart>();
        return new DeserializerBuilder().IgnoreUnmatchedProperties().Build().Deserialize<ComposeFile>(parser);
    }

    private static string Text(Dictionary<string, object> service) =>
        new SerializerBuilder().DisableAliases().Build().Serialize(service);

    [GeneratedRegex(@"^(docker-)?compose.*\.ya?ml$")]
    private static partial Regex ComposeFileName();

    [GeneratedRegex(@"\$\{?([A-Za-z_][A-Za-z0-9_]*)")]
    private static partial Regex Variable();

    [GeneratedRegex(@"\bU(?:ser(?:\s*name|\s*id)?|id)\s*=\s*([^;'""\s]*)", RegexOptions.IgnoreCase)]
    private static partial Regex UserName();

    [GeneratedRegex(@"[\\/](bin|obj)[\\/]")]
    private static partial Regex BuildOutput();

    /// <summary>An .env file; `.env.example` appears in the error texts and holds names only.</summary>
    [GeneratedRegex(@"\.env(?!\.example)")]
    private static partial Regex EnvFile();

    /// <summary>The server's own superuser: its password, or a connection as that user.</summary>
    [GeneratedRegex(@"POSTGRES_PASSWORD|\bU(ser(\s*name|\s*id)?|id)\s*=\s*postgres", RegexOptions.IgnoreCase)]
    private static partial Regex Superuser();

    private sealed class ComposeFile
    {
        [YamlMember(Alias = "include")]
        public object? Include { get; set; }

        [YamlMember(Alias = "services")]
        public Dictionary<string, Dictionary<string, object>> Services { get; set; } = [];
    }
}
