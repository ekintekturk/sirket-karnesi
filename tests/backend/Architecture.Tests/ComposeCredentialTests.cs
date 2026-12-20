using System.Text.RegularExpressions;
using Shouldly;
using Xunit;
using YamlDotNet.Core;
using YamlDotNet.Core.Events;
using YamlDotNet.Serialization;

namespace SirketKarnesi.Architecture.Tests;

/// <summary>
/// AC-9, plan 0001: the table owner's credentials never reach a web host. The check is an allow
/// list: a web host may be given the app_runtime password and nothing else.
/// </summary>
public sealed partial class ComposeCredentialTests
{
    private static readonly string[] WebHosts = ["api", "public-api"];
    private static readonly string[] AllowedVariables = ["APP_RUNTIME_PASSWORD"];

    /// <summary>Keys that could bring in settings this test does not see.</summary>
    private static readonly string[] OpaqueKeys = ["env_file", "extends", "secrets", "configs", "volumes", "volumes_from"];

    [Fact]
    public void Web_hosts_receive_no_credentials_but_the_runtime_accounts()
    {
        var files = ComposeFiles();
        files.ShouldContain(file => Path.GetFileName(file) == "compose.yaml");
        files.SelectMany(file => Violations(File.ReadAllText(file))).ShouldBeEmpty();
        WebHosts.ShouldBeSubsetOf(Services(Repository.Read("compose.yaml")).Keys);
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
            .SelectMany(host => Directory.EnumerateFiles(Repository.Path($"src/backend/{host}"), "*.json"))
            .Where(file => Path.GetFileName(file) != "packages.lock.json")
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
        roles.Count.ShouldBe(2);
        roles.ShouldAllBe(line => line.Contains("NOSUPERUSER") && line.Contains("NOBYPASSRLS"));
    }

    [Theory]
    [InlineData("environment: { ConnectionStrings__Migrator: x }")]
    [InlineData("environment: [APP_MIGRATOR_PASSWORD]")]
    [InlineData("environment: { A: 'Username=app_runtime;Password=${OTHER_PASSWORD}' }")]
    [InlineData("environment: { A: 'Username=postgres;Password=x' }")]
    [InlineData("env_file: .env")]
    [InlineData("<<: *owner")]
    public void A_leak_is_reported(string leak) =>
        Violations($$"""
            x-owner: &owner
              environment: { ConnectionStrings__Migrator: x }
            services:
              api:
                image: x
                {{leak}}
            """).ShouldNotBeEmpty();

    /// <summary>Every file compose would read on its own, an override included.</summary>
    private static List<string> ComposeFiles() =>
        [.. Directory.EnumerateFiles(Repository.Path("."))
            .Where(file => ComposeFileName().IsMatch(Path.GetFileName(file)))];

    private static IEnumerable<string> Violations(string yaml)
    {
        foreach (var (name, service) in Services(yaml).Where(s => WebHosts.Contains(s.Key)))
        {
            foreach (var key in service.Keys.Intersect(OpaqueKeys))
            {
                yield return $"{name}: '{key}' can carry settings this test cannot see";
            }

            var text = Text(service);
            if (text.Contains("migrator", StringComparison.OrdinalIgnoreCase))
            {
                yield return $"{name}: refers to the migrator";
            }

            foreach (var variable in Variable().Matches(text).Select(m => m.Groups[1].Value).Except(AllowedVariables))
            {
                yield return $"{name}: receives {variable}";
            }

            foreach (var user in UserName().Matches(text).Select(m => m.Groups[1].Value).Where(u => u != "app_runtime"))
            {
                yield return $"{name}: connects as {user}";
            }
        }
    }

    private static Dictionary<string, Dictionary<string, object>> Services(string yaml)
    {
        var parser = new MergingParser(new Parser(new StringReader(yaml)));
        parser.Consume<StreamStart>();
        var file = new DeserializerBuilder().IgnoreUnmatchedProperties().Build().Deserialize<ComposeFile>(parser);
        return file.Services;
    }

    private static string Text(Dictionary<string, object> service) =>
        new SerializerBuilder().DisableAliases().Build().Serialize(service);

    [GeneratedRegex(@"^(docker-)?compose.*\.ya?ml$")]
    private static partial Regex ComposeFileName();

    [GeneratedRegex(@"\$\{?([A-Za-z_][A-Za-z0-9_]*)")]
    private static partial Regex Variable();

    [GeneratedRegex(@"User(?:name| Id)\s*=\s*([^;'""\s]*)", RegexOptions.IgnoreCase)]
    private static partial Regex UserName();

    /// <summary>The server's own superuser: its password, or a connection as that user.</summary>
    [GeneratedRegex(@"POSTGRES_PASSWORD|User(name| Id)\s*=\s*postgres", RegexOptions.IgnoreCase)]
    private static partial Regex Superuser();

    private sealed class ComposeFile
    {
        [YamlMember(Alias = "services")]
        public Dictionary<string, Dictionary<string, object>> Services { get; set; } = [];
    }
}
