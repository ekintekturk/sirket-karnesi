using System.Globalization;
using Docker.DotNet.Models;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Configurations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using SirketKarnesi.Application;
using SirketKarnesi.Application.Abstractions;
using SirketKarnesi.Application.Tenancy;
using SirketKarnesi.Domain.Common;
using SirketKarnesi.Infrastructure;
using SirketKarnesi.Infrastructure.Persistence;
using Testcontainers.PostgreSql;
using Xunit;

namespace SirketKarnesi.Integration.Tests;

/// <summary>
/// One PostgreSQL per run, with the roles from deploy/postgres/init-roles.sh: the same file the
/// local environment uses, so the tests prove the real role setup.
/// </summary>
public sealed class DatabaseFixture : IAsyncLifetime
{
    private const string Label = "sirket-karnesi.integration-tests";
    private const string Database = "sirket_karnesi";
    private static readonly TimeSpan LeftoverAge = TimeSpan.FromHours(1);

    private readonly string _migratorPassword = Guid.NewGuid().ToString("N");
    private readonly string _runtimePassword = Guid.NewGuid().ToString("N");
    private readonly PostgreSqlContainer _container;

    public DatabaseFixture() =>
        _container = new PostgreSqlBuilder("postgres:18-alpine")
            .WithDatabase(Database)
            .WithUsername("postgres")
            .WithPassword(Guid.NewGuid().ToString("N"))
            .WithEnvironment("APP_MIGRATOR_PASSWORD", _migratorPassword)
            .WithEnvironment("APP_RUNTIME_PASSWORD", _runtimePassword)
            .WithResourceMapping(
                new FileInfo(RepositoryFile("deploy/postgres/init-roles.sh")),
                new FileInfo("/docker-entrypoint-initdb.d/init-roles.sh"))
            .WithLabel(Label, DateTimeOffset.FromUnixTimeSeconds(
                TimeProvider.System.GetUtcNow().ToUnixTimeSeconds()).ToString("O", CultureInfo.InvariantCulture))
            .Build();

    /// <summary>Superuser: sees every row. For arranging and for checking what really is stored.</summary>
    public string AdminConnection => _container.GetConnectionString();

    public string MigratorConnection => ConnectionFor("app_migrator", _migratorPassword);

    public string RuntimeConnection => ConnectionFor("app_runtime", _runtimePassword);

    public async ValueTask InitializeAsync()
    {
        await RemoveLeftoversAsync();
        await _container.StartAsync();
        await Migrator.MigrateAsync(MigratorConnection, CancellationToken.None);
    }

    public ValueTask DisposeAsync() => _container.DisposeAsync();

    public Task PauseAsync() => _container.PauseAsync();

    public Task UnpauseAsync() => _container.UnpauseAsync();

    public IConfiguration Configuration(string? runtimeConnection = null) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Runtime"] = runtimeConnection ?? RuntimeConnection,
            ["ConnectionStrings:Migrator"] = MigratorConnection,
        }).Build();

    /// <summary>The real application services against this database.</summary>
    public ServiceProvider Services(string? runtimeConnection = null) =>
        new ServiceCollection()
            .AddApplication()
            .AddOperatorCommands()
            .AddInfrastructure(Configuration(runtimeConnection))
            .BuildServiceProvider(validateScopes: true);

    /// <summary>Creates an organization with one user the way the operator command does.</summary>
    public async Task<TestTenant> CreateTenantAsync(string name)
    {
        var tenant = new TestTenant(Guid.CreateVersion7(), name, $"{Guid.NewGuid():N}@ornek.test");
        await using var services = Services();
        await using var scope = services.CreateAsyncScope();
        var result = await scope.ServiceProvider.GetRequiredService<IDispatcher>().SendAsync(
            new CreateOrganizationCommand(
                tenant.Id, name, "Europe/Istanbul", [new NewUser($"{name} user", tenant.Email, "Owner")]));
        return result.IsSuccess ? tenant : throw new InvalidOperationException(result.Error!.Message);
    }

    /// <summary>Runs work through the application's tenant scope and database context.</summary>
    internal Task<T> InTenantAsync<T>(Guid tenantId, Func<AppDbContext, Task<T>> work) =>
        InTenantAsync(RuntimeConnection, tenantId, work);

    /// <summary>
    /// The same over the server's superuser, whom row-level security does not bind: what is still
    /// hidden is hidden by the application's filter. Exists in this test project only (plan 0001, A-2).
    /// </summary>
    internal Task<T> PastRowLevelSecurityAsync<T>(Guid tenantId, Func<AppDbContext, Task<T>> work) =>
        InTenantAsync(AdminConnection, tenantId, work);

    private async Task<T> InTenantAsync<T>(string connection, Guid tenantId, Func<AppDbContext, Task<T>> work)
    {
        await using var services = Services(connection);
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var result = await scope.ServiceProvider.GetRequiredService<ITenantScope>().ExecuteAsync(
            tenantId, async _ => Result<T>.Success(await work(db)), CancellationToken.None);
        return result.Value;
    }

    /// <summary>Plain SQL as the application's account: no application filter in the way.</summary>
    public async Task<T> AsRuntimeAsync<T>(Guid? tenantId, Func<NpgsqlConnection, Task<T>> work)
    {
        await using var connection = new NpgsqlConnection(RuntimeConnection);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        if (tenantId is not null)
        {
            await using var set = new NpgsqlCommand("SELECT set_config('app.tenant_id', $1, true)", connection);
            set.Parameters.Add(new NpgsqlParameter { Value = tenantId.Value.ToString() });
            await set.ExecuteNonQueryAsync();
        }

        var result = await work(connection);
        await transaction.CommitAsync();
        return result;
    }

    public async Task<List<string>> AdminQueryAsync(string sql, params object[] parameters)
    {
        await using var connection = new NpgsqlConnection(AdminConnection);
        await connection.OpenAsync();
        return await connection.RowsAsync(sql, parameters);
    }

    /// <summary>Everything stored for one tenant, read past every isolation layer.</summary>
    public async Task<string> SnapshotAsync(Guid tenantId) => string.Join("\n", await AdminQueryAsync(
        """
        SELECT o::text FROM organizations o WHERE o.id = $1
        UNION ALL SELECT u::text FROM users u WHERE u.tenant_id = $1 ORDER BY 1
        """, tenantId));

    private string ConnectionFor(string user, string password) =>
        new NpgsqlConnectionStringBuilder(AdminConnection) { Username = user, Password = password }.ConnectionString;

    internal static string RepositoryFile(string relative)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(directory!.FullName, "SirketKarnesi.slnx")))
        {
            directory = directory.Parent;
        }

        return Path.Combine(directory.FullName, relative);
    }

    /// <summary>
    /// Ryuk is off (Known trap T7), so a killed run can leave its container behind. Only containers
    /// with our label and older than any real run are removed: a parallel run keeps its own.
    /// </summary>
    private static async Task RemoveLeftoversAsync()
    {
        using var docker = TestcontainersSettings.OS.DockerEndpointAuthConfig.GetDockerClientBuilder().Build();
        var found = await docker.Containers.ListContainersAsync(new ContainersListParameters
        {
            All = true,
            Filters = new Dictionary<string, IDictionary<string, bool>>
            {
                ["label"] = new Dictionary<string, bool> { [Label] = true },
            },
        });
        foreach (var container in found)
        {
            var started = DateTimeOffset.Parse(container.Labels[Label], CultureInfo.InvariantCulture);
            if (TimeProvider.System.GetUtcNow() - started > LeftoverAge)
            {
                await docker.Containers.RemoveContainerAsync(
                    container.ID, new ContainerRemoveParameters { Force = true, RemoveVolumes = true });
            }
        }
    }
}

public sealed record TestTenant(Guid Id, string Name, string Email);

internal static class SqlExtensions
{
    public static async Task<List<string>> RowsAsync(
        this NpgsqlConnection connection, string sql, params object[] parameters)
    {
        await using var command = Command(connection, sql, parameters);
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<string>();
        while (await reader.ReadAsync())
        {
            rows.Add(Convert.ToString(reader.GetValue(0), CultureInfo.InvariantCulture)!);
        }

        return rows;
    }

    public static async Task<int> RunAsync(
        this NpgsqlConnection connection, string sql, params object[] parameters)
    {
        await using var command = Command(connection, sql, parameters);
        return await command.ExecuteNonQueryAsync();
    }

    private static NpgsqlCommand Command(NpgsqlConnection connection, string sql, object[] parameters)
    {
        var command = new NpgsqlCommand(sql, connection);
        foreach (var parameter in parameters)
        {
            command.Parameters.Add(new NpgsqlParameter { Value = parameter });
        }

        return command;
    }
}
