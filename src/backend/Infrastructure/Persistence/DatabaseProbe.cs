using Npgsql;
using SirketKarnesi.Application.SystemStatus;

namespace SirketKarnesi.Infrastructure.Persistence;

/// <summary>
/// Opens its own short-lived connection. A pooled one would wait on a frozen server for far longer
/// than a user does: after a timeout the driver first asks that same server to cancel.
/// </summary>
internal sealed class DatabaseProbe(string connectionString) : IDatabaseProbe
{
    private const int TimeoutSeconds = 2;

    private readonly string _connectionString = new NpgsqlConnectionStringBuilder(connectionString)
    {
        Pooling = false,
        Timeout = TimeoutSeconds,
        CommandTimeout = TimeoutSeconds,
        CancellationTimeout = -1,
    }.ConnectionString;

    public async Task<bool> IsReachableAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var connection = new NpgsqlConnection(_connectionString);
            await connection.OpenAsync(cancellationToken);
            await using var command = new NpgsqlCommand("SELECT 1", connection);
            await command.ExecuteScalarAsync(cancellationToken);
            return true;
        }
        catch (NpgsqlException)
        {
            return false;
        }
    }
}
