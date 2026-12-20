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
