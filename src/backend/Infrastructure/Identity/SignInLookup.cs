using Npgsql;
using SirketKarnesi.Application.Identity;

namespace SirketKarnesi.Infrastructure.Identity;

/// <summary>
/// Calls the database function that is the sign-in exception (ADR 0002). No tenant and no transaction:
/// the function itself decides what can be seen, and that is one user's three values.
/// </summary>
internal sealed class SignInLookup(NpgsqlDataSource dataSource) : ISignInLookup
{
    public async Task<SignInIdentity?> FindAsync(string normalizedEmail, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand(
            "SELECT user_id, tenant_id, password_hash FROM sign_in.find_sign_in_identity($1)");
        command.Parameters.Add(new NpgsqlParameter { Value = normalizedEmail });
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new SignInIdentity(reader.GetGuid(0), reader.GetGuid(1), reader.IsDBNull(2) ? null : reader.GetString(2))
            : null;
    }
}
