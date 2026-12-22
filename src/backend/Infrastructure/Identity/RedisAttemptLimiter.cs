using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using SirketKarnesi.Application.Identity;
using StackExchange.Redis;

namespace SirketKarnesi.Infrastructure.Identity;

/// <summary>Spec 0002, R4. The defaults are the spec's values; tests shorten them.</summary>
public sealed record AttemptLimits
{
    public int AttemptsPerMinute { get; init; } = 30;
    public TimeSpan AttemptWindow { get; init; } = TimeSpan.FromMinutes(1);
    public int FailuresPerHour { get; init; } = 100;
    public TimeSpan FailureWindow { get; init; } = TimeSpan.FromHours(1);
    public int PairFailures { get; init; } = 5;
    public TimeSpan PairBlock { get; init; } = TimeSpan.FromMinutes(15);
    public int AccountFreeFailures { get; init; } = 5;
    public TimeSpan AccountFirstWait { get; init; } = TimeSpan.FromSeconds(1);
    public TimeSpan AccountMaxWait { get; init; } = TimeSpan.FromSeconds(8);
    public TimeSpan AccountMemory { get; init; } = TimeSpan.FromMinutes(15);
    public TimeSpan KnownAddressLifetime { get; init; } = TimeSpan.FromDays(30);
}

/// <summary>
/// Counters in Redis. The attempt is checked and reserved as a failure in one script, before the slow
/// password hash: parallel attempts cannot all pass a check that only a later step would update
/// (review 0002, H-1). A success gives the reservation back. Key names are keyed digests: neither an
/// e-mail nor an address is stored (spec 0002, R4).
/// </summary>
internal sealed class RedisAttemptLimiter(IConfiguration configuration, AuthSettings settings, AttemptLimits limits)
    : IAttemptLimiter, IAsyncDisposable
{
    private const string Prefix = "sk:attempt:";

    /// <summary>
    /// Address limits, the pair block, then the account's wait unless the address is known. An attempt
    /// let through is counted as a failure at once, and the block or wait it causes is set at once.
    /// </summary>
    private const string Begin = """
        local function left(key)
          local t = redis.call('PTTL', key)
          if t > 0 then return t end
          if t == -1 then return 1000 end
          return 0
        end
        if tonumber(redis.call('GET', KEYS[1]) or '0') >= tonumber(ARGV[1]) then return left(KEYS[1]) end
        if tonumber(redis.call('GET', KEYS[2]) or '0') >= tonumber(ARGV[2]) then return left(KEYS[2]) end
        local blocked = left(KEYS[3])
        if blocked > 0 then return blocked end
        if redis.call('EXISTS', KEYS[5]) == 0 then
          local wait = left(KEYS[4])
          if wait > 0 then return wait end
        end
        if redis.call('INCR', KEYS[1]) == 1 then redis.call('PEXPIRE', KEYS[1], ARGV[3]) end
        if redis.call('INCR', KEYS[2]) == 1 then redis.call('PEXPIRE', KEYS[2], ARGV[4]) end
        local pair = redis.call('INCR', KEYS[6])
        redis.call('PEXPIRE', KEYS[6], ARGV[6])
        if pair >= tonumber(ARGV[5]) then
          redis.call('SET', KEYS[3], '1', 'PX', ARGV[6])
          redis.call('DEL', KEYS[6])
        end
        local account = redis.call('INCR', KEYS[7])
        redis.call('PEXPIRE', KEYS[7], ARGV[7])
        local over = account - tonumber(ARGV[8])
        if over > 0 then
          local wait = math.min(tonumber(ARGV[9]) * 2 ^ (over - 1), tonumber(ARGV[10]))
          redis.call('SET', KEYS[4], '1', 'PX', math.floor(wait))
        end
        return 0
        """;

    /// <summary>The reservation was right: the account and pair start again, the address keeps one failure fewer.</summary>
    private const string Succeeded = """
        redis.call('DEL', KEYS[1], KEYS[2], KEYS[3], KEYS[4])
        if tonumber(redis.call('GET', KEYS[5]) or '0') > 0 then redis.call('DECR', KEYS[5]) end
        redis.call('SET', KEYS[6], '1', 'PX', ARGV[1])
        return 0
        """;

    private readonly SemaphoreSlim _connecting = new(1, 1);
    private ConnectionMultiplexer? _connection;

    public async Task<AttemptDecision> BeginAsync(string normalizedEmail, string address, CancellationToken cancellationToken)
    {
        var keys = Keys(normalizedEmail, address);
        var wait = (long)await RunAsync(Begin,
            [keys.AddressAttempts, keys.AddressFailures, keys.PairBlock, keys.AccountWait, keys.Known,
             keys.PairFailures, keys.AccountFailures],
            [limits.AttemptsPerMinute, limits.FailuresPerHour, Ms(limits.AttemptWindow), Ms(limits.FailureWindow),
             limits.PairFailures, Ms(limits.PairBlock), Ms(limits.AccountMemory),
             limits.AccountFreeFailures, Ms(limits.AccountFirstWait), Ms(limits.AccountMaxWait)]);
        return new AttemptDecision(TimeSpan.FromMilliseconds(wait));
    }

    /// <summary>Nothing left to count: <see cref="BeginAsync"/> reserved the attempt as a failure.</summary>
    public Task FailedAsync(string normalizedEmail, string address, CancellationToken cancellationToken) =>
        Task.CompletedTask;

    public Task SucceededAsync(string normalizedEmail, string address, CancellationToken cancellationToken)
    {
        var keys = Keys(normalizedEmail, address);
        return RunAsync(Succeeded,
            [keys.PairFailures, keys.PairBlock, keys.AccountFailures, keys.AccountWait, keys.AddressFailures, keys.Known],
            [Ms(limits.KnownAddressLifetime)]);
    }

    public async ValueTask DisposeAsync()
    {
        if (_connection is not null)
        {
            await _connection.DisposeAsync();
        }

        _connecting.Dispose();
    }

    private static long Ms(TimeSpan span) => (long)span.TotalMilliseconds;

    private async Task<RedisResult> RunAsync(string script, RedisKey[] keys, RedisValue[] values)
    {
        try
        {
            var database = (await ConnectAsync()).GetDatabase();
            return await database.ScriptEvaluateAsync(script, keys, values);
        }
        catch (Exception exception) when (exception is RedisException or TimeoutException or SettingException)
        {
            throw new AttemptLimiterUnavailableException(exception);
        }
    }

    private async Task<ConnectionMultiplexer> ConnectAsync()
    {
        if (_connection is { } existing)
        {
            return existing;
        }

        await _connecting.WaitAsync();
        try
        {
            if (_connection is null)
            {
                var setting = configuration.GetConnectionString("Redis");
                if (string.IsNullOrWhiteSpace(setting))
                {
                    throw new SettingException("Missing setting 'ConnectionStrings:Redis': supply it with user-secrets or an environment variable.");
                }

                var options = ConfigurationOptions.Parse(setting);
                options.AbortOnConnectFail = false;
                options.ConnectTimeout = 2000;
                options.AsyncTimeout = 2000;
                options.SyncTimeout = 2000;
                _connection = await ConnectionMultiplexer.ConnectAsync(options);
            }

            return _connection;
        }
        finally
        {
            _connecting.Release();
        }
    }

    private AttemptKeys Keys(string email, string address) => new(
        AddressAttempts: Key("address-attempts", address),
        AddressFailures: Key("address-failures", address),
        PairFailures: Key("pair-failures", $"{email}\n{address}"),
        PairBlock: Key("pair-block", $"{email}\n{address}"),
        AccountFailures: Key("account-failures", email),
        AccountWait: Key("account-wait", email),
        Known: Key("known-address", $"{email}\n{address}"));

    private RedisKey Key(string purpose, string value) =>
        Prefix + purpose + ":" + Convert.ToHexStringLower(
            HMACSHA256.HashData(settings.DerivedKey("attempt-" + purpose), Encoding.UTF8.GetBytes(value)));

    private sealed record AttemptKeys(
        RedisKey AddressAttempts, RedisKey AddressFailures, RedisKey PairFailures, RedisKey PairBlock,
        RedisKey AccountFailures, RedisKey AccountWait, RedisKey Known);
}
