using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Shouldly;
using SirketKarnesi.Cli;
using Xunit;

namespace SirketKarnesi.Integration.Tests;

/// <summary>Spec 0002, AC-12: the operator command for first passwords, called as the console calls it.</summary>
public sealed class SetInitialPasswordTests(DatabaseFixture database) : IDisposable
{
    private const string Secret = "ilk-parola-uzun-123"; // gitleaks:allow — a made-up test password
    private readonly DirectoryInfo _files = Directory.CreateTempSubdirectory("sirket-karnesi-");

    public void Dispose() => _files.Delete(recursive: true);

    [Fact]
    public async Task A_password_from_the_environment_lets_the_user_sign_in()
    {
        var tenant = await database.CreateTenantAsync("Password A");
        (await RunAsync(tenant, password: Secret)).ShouldBe((0, "Password set.", ""));
        await using var api = new TestApi(database);
        (await api.Client("192.0.2.71").SignInAsync(tenant.Email, Secret)).StatusCode.ShouldBe(System.Net.HttpStatusCode.OK);
    }

    [Fact]
    public async Task Without_the_environment_variable_the_password_is_asked_for()
    {
        var tenant = await database.CreateTenantAsync("Password B");
        var prompt = new FixedPrompt(Secret);
        (await RunAsync(tenant, prompt: prompt)).Code.ShouldBe(0);
        prompt.Asked.ShouldBeTrue();
        (await Hash(tenant)).ShouldNotBe("");
    }

    [Fact]
    public async Task With_nobody_to_ask_it_names_the_missing_setting_and_writes_nothing()
    {
        var tenant = await database.CreateTenantAsync("Password C");
        var run = await RunAsync(tenant, prompt: new FixedPrompt(null));
        run.Code.ShouldBe(1);
        run.Error.ShouldContain("INITIAL_PASSWORD");
        (await Hash(tenant)).ShouldBe("");
    }

    /// <summary>Review 0002, L-3: user-secrets is a file; a password there is not taken.</summary>
    [Fact]
    public async Task A_password_in_the_settings_is_not_taken()
    {
        var tenant = await database.CreateTenantAsync("Password J");
        var settings = database.Settings();
        settings["INITIAL_PASSWORD"] = Secret;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var prompt = new FixedPrompt(null);
        using var output = new StringWriter();
        using var error = new StringWriter();

        var code = await CliApp.RunAsync(
            ["user", "set-password", "--org", tenant.Id.ToString(), "--email", tenant.Email],
            configuration, output, error, TestContext.Current.CancellationToken, prompt, () => null);

        code.ShouldBe(1);
        prompt.Asked.ShouldBeTrue();
        error.ToString().ShouldContain("INITIAL_PASSWORD");
        (await Hash(tenant)).ShouldBe("");
    }

    [Theory]
    [InlineData(11)]
    [InlineData(129)]
    public async Task A_length_outside_twelve_to_one_hundred_twenty_eight_is_refused(int length)
    {
        var tenant = await database.CreateTenantAsync("Password D");
        var password = new string('ş', length);
        var run = await RunAsync(tenant, password: password);
        run.Code.ShouldBe(1);
        run.Error.ShouldContain("12 to 128");
        run.Error.ShouldNotContain(password);
        (await Hash(tenant)).ShouldBe("");
    }

    /// <summary>VERIFY round 1, L-2: a control character would make the form unable to sign in, for good.</summary>
    [Theory]
    [InlineData("ilk-parola-uzun-123\r")]
    [InlineData("ilk-parola\tuzun-123")]
    [InlineData("ilk-parola\nuzun-123")]
    [InlineData("ilk-parola\0uzun-123")]
    [InlineData("\u007Filk-parola-uzun-123")]
    public async Task A_password_with_a_control_character_is_refused_and_nothing_is_written(string password)
    {
        var tenant = await database.CreateTenantAsync("Password K");
        var run = await RunAsync(tenant, password: password);
        run.Code.ShouldBe(1);
        run.Error.ShouldContain("control character");
        run.Error.ShouldNotContain(password.Trim());
        (await Hash(tenant)).ShouldBe("");
    }

    /// <summary>The real path: the variable read from the process environment, as a CRLF .env leaves it.</summary>
    [Fact]
    public async Task A_carriage_return_in_the_environment_variable_is_refused()
    {
        var tenant = await database.CreateTenantAsync("Password L");
        Environment.SetEnvironmentVariable(CliApp.PasswordSetting, Secret + "\r");
        try
        {
            using var output = new StringWriter();
            using var error = new StringWriter();
            var code = await CliApp.RunAsync(
                ["user", "set-password", "--org", tenant.Id.ToString(), "--email", tenant.Email],
                new ConfigurationBuilder().AddInMemoryCollection(database.Settings()).Build(),
                output, error, TestContext.Current.CancellationToken, new FixedPrompt(null));

            code.ShouldBe(1);
            error.ToString().ShouldContain("control character");
            error.ToString().ShouldNotContain(Secret);
            (await Hash(tenant)).ShouldBe("");
        }
        finally
        {
            Environment.SetEnvironmentVariable(CliApp.PasswordSetting, null);
        }
    }

    [Theory]
    [InlineData(12)]
    [InlineData(128)]
    public async Task The_length_limits_themselves_are_accepted(int length)
    {
        var tenant = await database.CreateTenantAsync("Password E");
        (await RunAsync(tenant, password: new string('a', length))).Code.ShouldBe(0);
    }

    [Theory]
    [InlineData("--password")]
    [InlineData("--password=gizli-parola-123")]
    [InlineData("--pass")]
    public async Task A_password_as_an_argument_is_refused(string argument)
    {
        var tenant = await database.CreateTenantAsync("Password F");
        var run = await RunAsync(tenant, password: Secret, extra: [argument, "gizli-parola-123"]);
        run.Code.ShouldBe(2);
        run.Error.ShouldNotContain("gizli-parola-123");
        (await Hash(tenant)).ShouldBe("");
    }

    [Fact]
    public async Task A_password_in_the_organization_file_is_refused_and_nothing_is_created()
    {
        var id = Guid.CreateVersion7();
        var path = Path.Combine(_files.FullName, "org.json");
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(new
        {
            id,
            name = "Parolalı A.Ş.",
            users = new[] { new { name = "Ad", email = $"{id:N}@ornek.test", role = "Owner", password = "gizli-parola-123" } },
        }), TestContext.Current.CancellationToken);
        using var output = new StringWriter();
        using var error = new StringWriter();
        var code = await CliApp.RunAsync(
            ["org", "create", "--file", path], database.Configuration(), output, error, TestContext.Current.CancellationToken);

        code.ShouldBe(1);
        error.ToString().ShouldContain("never read from the organization file");
        error.ToString().ShouldNotContain("gizli-parola-123");
        (await database.AdminQueryAsync("SELECT 1 FROM organizations WHERE id = $1", id)).ShouldBeEmpty();
    }

    [Fact]
    public async Task An_existing_password_stays_unchanged()
    {
        var tenant = await database.CreateTenantAsync("Password G");
        (await RunAsync(tenant, password: Secret)).Code.ShouldBe(0);
        var before = await Hash(tenant);
        (await RunAsync(tenant, password: "baska-bir-parola-99")).ShouldBe((0, "The user already has a password; nothing changed.", ""));
        (await Hash(tenant)).ShouldBe(before);
    }

    [Fact]
    public async Task A_user_of_another_organization_is_not_found()
    {
        var tenant = await database.CreateTenantAsync("Password H");
        var other = await database.CreateTenantAsync("Password I");
        var run = await RunAsync(tenant with { Email = other.Email }, password: Secret);
        run.Code.ShouldBe(1);
        (await Hash(other)).ShouldBe("");
    }

    private async Task<string> Hash(TestTenant tenant) => (await database.AdminQueryAsync(
        "SELECT coalesce(password_hash, '') FROM users WHERE normalized_email = lower($1)", tenant.Email)).Single();

    private async Task<(int Code, string Output, string Error)> RunAsync(
        TestTenant tenant, string? password = null, IPasswordPrompt? prompt = null, string[]? extra = null)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(database.Settings()).Build();
        using var output = new StringWriter();
        using var error = new StringWriter();
        var code = await CliApp.RunAsync(
            ["user", "set-password", "--org", tenant.Id.ToString(), "--email", tenant.Email, .. extra ?? []],
            configuration, output, error, TestContext.Current.CancellationToken, prompt ?? new FixedPrompt(null), () => password);
        return (code, output.ToString().Trim(), error.ToString().Trim());
    }

    private sealed class FixedPrompt(string? answer) : IPasswordPrompt
    {
        public bool Asked { get; private set; }

        public string? Ask()
        {
            Asked = true;
            return answer;
        }
    }
}
