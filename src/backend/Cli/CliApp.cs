using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using SirketKarnesi.Application;
using SirketKarnesi.Application.Abstractions;
using SirketKarnesi.Application.Tenancy;
using SirketKarnesi.Domain.Tenancy;
using SirketKarnesi.Infrastructure;
using SirketKarnesi.Infrastructure.Persistence;

namespace SirketKarnesi.Cli;

/// <summary>Operator commands. Exit codes: 0 done, 1 refused or failed, 2 wrong usage.</summary>
public sealed class CliApp
{
    private const string Usage = """
        usage: cli migrate                    apply database migrations (ConnectionStrings:Migrator)
               cli org create --file <json>   create an organization with its users (ConnectionStrings:Runtime)
        """;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    public static async Task<int> RunAsync(
        string[] args,
        IConfiguration configuration,
        TextWriter output,
        TextWriter error,
        CancellationToken cancellationToken)
    {
        try
        {
            switch (args)
            {
                case ["migrate"]:
                    await Migrator.MigrateAsync(
                        configuration.GetRequiredConnectionString(
                            Infrastructure.DependencyInjection.MigratorConnection),
                        cancellationToken);
                    await output.WriteLineAsync("Database is up to date.");
                    return 0;
                case ["org", "create", "--file", var path]:
                    return await CreateOrganizationAsync(path, configuration, output, error, cancellationToken);
                default:
                    await error.WriteLineAsync(Usage);
                    return 2;
            }
        }
        catch (MissingSettingException exception)
        {
            await error.WriteLineAsync(exception.Message);
        }
        catch (JsonException)
        {
            await error.WriteLineAsync("The file is not a valid organization file.");
        }
        catch (IOException)
        {
            await error.WriteLineAsync("The file cannot be read.");
        }
        catch (PostgresException exception)
        {
            await error.WriteLineAsync($"The database refused the operation ({exception.SqlState}).");
        }
        catch (NpgsqlException)
        {
            await error.WriteLineAsync("The database cannot be reached.");
        }

        return 1;
    }

    private static async Task<int> CreateOrganizationAsync(
        string path,
        IConfiguration configuration,
        TextWriter output,
        TextWriter error,
        CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(path);
        var file = await JsonSerializer.DeserializeAsync<OrganizationFile>(stream, Json, cancellationToken)
            ?? throw new JsonException();

        var services = new ServiceCollection();
        services.AddApplication().AddOperatorCommands().AddInfrastructure(configuration);
        await using var provider = services.BuildServiceProvider(validateScopes: true);
        await using var scope = provider.CreateAsyncScope();
        var result = await scope.ServiceProvider.GetRequiredService<IDispatcher>().SendAsync(
            new CreateOrganizationCommand(
                file.Id,
                file.Name,
                file.TimeZone ?? Organization.DefaultTimeZone,
                [.. file.Users.Select(u => new NewUser(u.Name, u.Email, u.Role))]),
            cancellationToken);
        if (!result.IsSuccess)
        {
            await error.WriteLineAsync(result.Error!.Message);
            return 1;
        }

        await output.WriteLineAsync(result.Value.Created
            ? "Organization created."
            : "Organization already exists; nothing changed.");
        return 0;
    }

    private sealed record OrganizationFile(
        [property: JsonRequired] Guid Id,
        [property: JsonRequired] string Name,
        string? TimeZone,
        [property: JsonRequired] IReadOnlyList<UserEntry> Users);

    private sealed record UserEntry(
        [property: JsonRequired] string Name,
        [property: JsonRequired] string Email,
        [property: JsonRequired] string Role);
}
