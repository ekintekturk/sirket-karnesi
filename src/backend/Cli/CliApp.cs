using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using SirketKarnesi.Application;
using SirketKarnesi.Application.Abstractions;
using SirketKarnesi.Application.Identity;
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
               cli user set-password --org <id> --email <e-mail>
                                              set a user's first password: asked without echo, or read
                                              from the environment variable INITIAL_PASSWORD
        """;

    /// <summary>Never an argument or a file: those end up in shell history and process lists (spec 0002, R6).</summary>
    public const string PasswordSetting = "INITIAL_PASSWORD";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true,
    };

    public static async Task<int> RunAsync(
        string[] args,
        IConfiguration configuration,
        TextWriter output,
        TextWriter error,
        CancellationToken cancellationToken,
        IPasswordPrompt? prompt = null,
        Func<string?>? environmentPassword = null)
    {
        if (args.Any(arg => arg.StartsWith("--password", StringComparison.OrdinalIgnoreCase)
            || arg.StartsWith("--pass", StringComparison.OrdinalIgnoreCase)))
        {
            await error.WriteLineAsync(
                $"A password is never given as an argument: it is asked for, or read from {PasswordSetting}.");
            return 2;
        }

        try
        {
            switch (args)
            {
                case ["user", "set-password", "--org", var org, "--email", var email]
                    when Guid.TryParse(org, out var organizationId):
                    return await SetPasswordAsync(
                        organizationId,
                        email,
                        configuration,
                        environmentPassword ?? (() => Environment.GetEnvironmentVariable(PasswordSetting)),
                        prompt ?? new ConsolePrompt(),
                        output,
                        error,
                        cancellationToken);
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
        catch (SettingException exception)
        {
            await error.WriteLineAsync(exception.Message);
        }
        catch (JsonException)
        {
            await error.WriteLineAsync("The file is not a valid organization file.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            await error.WriteLineAsync("The file cannot be read.");
        }
        catch (PostgresException exception)
        {
            await error.WriteLineAsync($"The database refused the operation ({exception.SqlState}).");
        }
        catch (Exception exception) when (exception is NpgsqlException || exception.InnerException is NpgsqlException)
        {
            await error.WriteLineAsync(exception.InnerException is PostgresException refused
                ? $"The database refused the operation ({refused.SqlState})."
                : "The database cannot be reached.");
        }
        catch (Exception exception)
        {
            // Last resort: the type only, because a message can quote input or settings.
            await error.WriteLineAsync($"The command failed unexpectedly ({exception.GetType().Name}).");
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
        if (!File.Exists(path))
        {
            throw new FileNotFoundException();
        }

        var content = await File.ReadAllBytesAsync(path, cancellationToken);
        if (HoldsPassword(content))
        {
            await error.WriteLineAsync(
                $"Passwords are never read from the organization file: use 'user set-password' ({PasswordSetting} or the prompt).");
            return 1;
        }

        var file = JsonSerializer.Deserialize<OrganizationFile>(content, Json) ?? throw new JsonException();
        if (file.Users.Any(user => user is null))
        {
            throw new JsonException();
        }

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

    private static async Task<int> SetPasswordAsync(
        Guid organizationId,
        string email,
        IConfiguration configuration,
        Func<string?> environmentPassword,
        IPasswordPrompt prompt,
        TextWriter output,
        TextWriter error,
        CancellationToken cancellationToken)
    {
        // The process environment only: configuration also reads user-secrets, a file (review 0002, L-3).
        var password = environmentPassword() is { Length: > 0 } fromEnvironment
            ? fromEnvironment
            : prompt.Ask();
        if (password is null)
        {
            await error.WriteLineAsync(
                $"Missing setting '{PasswordSetting}': set the environment variable, or run the command in a terminal to be asked.");
            return 1;
        }

        var services = new ServiceCollection();
        services.AddApplication().AddOperatorCommands().AddInfrastructure(configuration);
        await using var provider = services.BuildServiceProvider(validateScopes: true);
        await using var scope = provider.CreateAsyncScope();
        var result = await scope.ServiceProvider.GetRequiredService<IDispatcher>().SendAsync(
            new SetInitialPasswordCommand(organizationId, email, password), cancellationToken);
        if (!result.IsSuccess)
        {
            await error.WriteLineAsync(result.Error!.Message);
            return 1;
        }

        await output.WriteLineAsync(result.Value.Set
            ? "Password set."
            : "The user already has a password; nothing changed.");
        return 0;
    }

    /// <summary>Any property named like a password, anywhere in the file.</summary>
    private static bool HoldsPassword(byte[] content)
    {
        try
        {
            using var document = JsonDocument.Parse(content);
            return Holds(document.RootElement);
        }
        catch (JsonException)
        {
            return false;
        }

        static bool Holds(JsonElement element) => element.ValueKind switch
        {
            JsonValueKind.Object => element.EnumerateObject().Any(p =>
                p.Name.Contains("password", StringComparison.OrdinalIgnoreCase) || Holds(p.Value)),
            JsonValueKind.Array => element.EnumerateArray().Any(Holds),
            _ => false,
        };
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
