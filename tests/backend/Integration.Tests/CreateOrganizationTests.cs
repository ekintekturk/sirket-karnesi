using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Shouldly;
using SirketKarnesi.Cli;
using Xunit;

namespace SirketKarnesi.Integration.Tests;

/// <summary>AC-10: the operator command, called the way the console calls it.</summary>
public sealed class CreateOrganizationTests(DatabaseFixture database) : IDisposable
{
    private readonly DirectoryInfo _files = Directory.CreateTempSubdirectory("sirket-karnesi-");

    public void Dispose() => _files.Delete(recursive: true);

    [Fact]
    public async Task It_creates_the_organization_with_its_users_and_roles()
    {
        var id = Guid.CreateVersion7();
        var mark = $"{id:N}";
        var run = await RunAsync(File(id, Users(mark, "Owner", "Sales", "Finance", "Viewer")));

        run.ShouldBe((0, "Organization created.", ""));
        (await database.AdminQueryAsync("SELECT name FROM organizations WHERE id = $1", id)).ShouldBe(["Örnek A.Ş."]);
        (await database.AdminQueryAsync("SELECT role FROM users WHERE tenant_id = $1 ORDER BY role", id))
            .ShouldBe(["Finance", "Owner", "Sales", "Viewer"]);
    }

    [Fact]
    public async Task Repeating_it_changes_nothing()
    {
        var id = Guid.CreateVersion7();
        var file = File(id, Users($"{id:N}", "Owner"));
        (await RunAsync(file)).Code.ShouldBe(0);
        var before = await database.SnapshotAsync(id);

        (await RunAsync(file)).ShouldBe((0, "Organization already exists; nothing changed.", ""));
        (await database.SnapshotAsync(id)).ShouldBe(before);
    }

    [Fact]
    public async Task The_same_id_with_other_data_is_refused()
    {
        var id = Guid.CreateVersion7();
        (await RunAsync(File(id, Users($"{id:N}", "Owner")))).Code.ShouldBe(0);
        var before = await database.SnapshotAsync(id);

        var run = await RunAsync(File(id, Users($"{id:N}", "Viewer")));
        run.Code.ShouldBe(1);
        run.Error.ShouldBe("This organization already exists with different data.");
        (await database.SnapshotAsync(id)).ShouldBe(before);
    }

    [Theory]
    [InlineData("Boss")]
    [InlineData("1")]
    [InlineData("owner")]
    public async Task An_unknown_role_stops_it_and_nothing_is_written(string role)
    {
        var id = Guid.CreateVersion7();
        var run = await RunAsync(File(id, Users($"{id:N}", "Owner", role)));
        run.Code.ShouldBe(1);
        run.Error.ShouldContain($"Unknown role '{role}'");
        (await database.SnapshotAsync(id)).ShouldBeEmpty();
    }

    [Fact]
    public async Task An_email_used_elsewhere_stops_it_in_any_case_and_reveals_nothing()
    {
        var other = await database.CreateTenantAsync("Gizli Rakip");
        var id = Guid.CreateVersion7();
        var run = await RunAsync(File(id, [("Ad", other.Email.ToUpperInvariant(), "Owner")]));

        run.Code.ShouldBe(1);
        run.Error.ShouldBe("One of the e-mail addresses is already in use.");
        (await database.SnapshotAsync(id)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Two_users_with_the_same_email_in_one_file_are_refused()
    {
        var id = Guid.CreateVersion7();
        var run = await RunAsync(File(
            id, [("Ad", $"{id:N}@ornek.test", "Owner"), ("Ad", $"{id:N}@ORNEK.test", "Viewer")]));
        run.Code.ShouldBe(1);
        run.Error.ShouldBe("Two users have the same e-mail.");
        (await database.SnapshotAsync(id)).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("org")]
    [InlineData("migrate")]
    public async Task A_missing_secret_stops_it_and_names_only_the_setting(string command)
    {
        var id = Guid.CreateVersion7();
        var empty = new ConfigurationBuilder().Build();
        var run = command == "migrate"
            ? await RunAsync(["migrate"], empty)
            : await RunAsync(File(id, Users($"{id:N}", "Owner")), empty);

        run.Code.ShouldBe(1);
        run.Error.ShouldStartWith("Missing setting 'ConnectionStrings:");
        run.Error.ShouldNotContain("Password");
        (await database.SnapshotAsync(id)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_wrong_password_is_reported_without_the_password()
    {
        var secret = Guid.NewGuid().ToString("N");
        var id = Guid.CreateVersion7();
        var wrong = new Npgsql.NpgsqlConnectionStringBuilder(database.RuntimeConnection) { Password = secret };
        var run = await RunAsync(
            File(id, Users($"{id:N}", "Owner")), database.Configuration(wrong.ConnectionString));
        run.Code.ShouldBe(1);
        run.Error.ShouldNotBeEmpty();
        run.Error.ShouldNotContain(secret);
    }

    [Theory]
    [InlineData("org")]
    [InlineData("migrate")]
    public async Task A_password_that_breaks_the_connection_string_is_never_quoted(string command)
    {
        var id = Guid.CreateVersion7();
        const string broken = "Host=db;Username=x;Password=abc;TopSecretTail=1";
        var settings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Runtime"] = broken,
            ["ConnectionStrings:Migrator"] = broken,
        }).Build();
        var run = command == "migrate"
            ? await RunAsync(["migrate"], settings)
            : await RunAsync(File(id, Users($"{id:N}", "Owner")), settings);

        run.Code.ShouldBe(1);
        run.Error.ShouldStartWith("Invalid setting 'ConnectionStrings:");
        run.Error.ShouldNotContain("topsecrettail", Case.Insensitive);
        run.Error.ShouldNotContain("abc");
    }

    [Theory]
    [InlineData("org")]
    [InlineData("migrate")]
    public async Task A_connection_string_without_a_host_names_the_setting(string command)
    {
        const string noHost = "Username=u;Password=TopSecret";
        var settings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Runtime"] = noHost,
            ["ConnectionStrings:Migrator"] = noHost,
        }).Build();
        var run = await RunAsync(
            command == "migrate" ? ["migrate"] : File(Guid.CreateVersion7(), Users("x", "Owner")), settings);
        run.Code.ShouldBe(1);
        run.Error.ShouldMatch("^Invalid setting 'ConnectionStrings:(Runtime|Migrator)': it names no host\\.$");
    }

    [Theory]
    [InlineData("""{ "id": "ID", "name": "X", "users": null }""")]
    [InlineData("""{ "id": "ID", "name": "X", "users": [null] }""")]
    [InlineData("""{ "id": "ID", "name": null, "users": [] }""")]
    [InlineData("""{ "id": "ID", "name": "X", "users": [{ "name": null, "email": "a@b.test", "role": "Owner" }] }""")]
    [InlineData("""{ "id": "ID", "name": "X" }""")]
    [InlineData("null")]
    [InlineData("not json")]
    public async Task A_malformed_file_is_refused_plainly(string content)
    {
        var id = Guid.CreateVersion7();
        var path = Path.Combine(_files.FullName, "malformed.json");
        await System.IO.File.WriteAllTextAsync(
            path, content.Replace("ID", id.ToString()), TestContext.Current.CancellationToken);
        (await RunAsync(["org", "create", "--file", path]))
            .ShouldBe((1, "", "The file is not a valid organization file."));
        (await database.SnapshotAsync(id)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_control_character_is_refused_plainly()
    {
        var id = Guid.CreateVersion7();
        var run = await RunAsync(File(id, [("Ad\0Soyad", $"{id:N}@ornek.test", "Owner")]));
        run.ShouldBe((1, "", "A user's name and e-mail must not contain control characters."));
        (await database.SnapshotAsync(id)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_path_that_is_no_readable_file_is_refused_plainly()
    {
        foreach (var path in new[] { _files.FullName, Path.Combine(_files.FullName, "missing.json"), "" })
        {
            (await RunAsync(["org", "create", "--file", path]))
                .ShouldBe((1, "", "The file cannot be read."));
        }
    }

    [Fact]
    public async Task An_unreachable_database_is_reported_plainly()
    {
        var id = Guid.CreateVersion7();
        var closed = new Npgsql.NpgsqlConnectionStringBuilder(database.RuntimeConnection) { Host = "127.0.0.1", Port = 1 };
        (await RunAsync(File(id, Users($"{id:N}", "Owner")), database.Configuration(closed.ConnectionString)))
            .ShouldBe((1, "", "The database cannot be reached."));
    }

    [Fact]
    public async Task The_same_file_run_several_times_at_once_creates_one_organization()
    {
        for (var round = 0; round < 5; round++)
        {
            var id = Guid.CreateVersion7();
            var file = File(id, Users($"{id:N}", "Owner", "Viewer"));
            var runs = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Task.Run(() => RunAsync(file))));

            runs.Select(run => run.Error).ShouldAllBe(error => error == "");
            runs.Count(run => run.Output == "Organization created.").ShouldBe(1);
            (await database.AdminQueryAsync("SELECT id FROM users WHERE tenant_id = $1", id)).Count.ShouldBe(2);
        }
    }

    [Fact]
    public async Task Migrating_twice_is_harmless_and_unknown_usage_is_explained()
    {
        (await RunAsync(["migrate"])).ShouldBe((0, "Database is up to date.", ""));
        (await RunAsync(["drop"])).Code.ShouldBe(2);
    }

    [Fact]
    public async Task The_sample_file_is_valid()
    {
        var run = await RunAsync(
            ["org", "create", "--file", DatabaseFixture.RepositoryFile("deploy/sample/organization.json")]);
        run.ShouldBe((0, "Organization created.", ""));
    }

    private static (string, string, string)[] Users(string mark, params string[] roles) =>
        [.. roles.Select((role, i) => ("Ad Soyad", $"{mark}-{i}@ornek.test", role))];

    private string[] File(Guid id, (string Name, string Email, string Role)[] users)
    {
        var path = Path.Combine(_files.FullName, $"{Guid.NewGuid():N}.json");
        System.IO.File.WriteAllText(path, JsonSerializer.Serialize(new
        {
            id,
            name = "Örnek A.Ş.",
            users = users.Select(u => new { name = u.Name, email = u.Email, role = u.Role }),
        }));
        return ["org", "create", "--file", path];
    }

    private async Task<(int Code, string Output, string Error)> RunAsync(
        string[] args, IConfiguration? configuration = null)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var code = await CliApp.RunAsync(
            args, configuration ?? database.Configuration(), output, error, CancellationToken.None);
        return (code, output.ToString().Trim(), error.ToString().Trim());
    }
}
