using SirketKarnesi.Application.Abstractions;
using SirketKarnesi.Domain.Common;

namespace SirketKarnesi.Application.SystemStatus;

/// <summary>Asks whether the service can reach its database. Touches no tenant data.</summary>
public sealed record GetSystemStatusQuery : IRequest<SystemStatusResult>, ITenantlessRequest;

public sealed record SystemStatusResult(bool DatabaseReachable);

public interface IDatabaseProbe
{
    Task<bool> IsReachableAsync(CancellationToken cancellationToken);
}

internal sealed class GetSystemStatusHandler(IDatabaseProbe probe)
    : IRequestHandler<GetSystemStatusQuery, SystemStatusResult>
{
    public async Task<Result<SystemStatusResult>> HandleAsync(
        GetSystemStatusQuery request, CancellationToken cancellationToken) =>
        Result<SystemStatusResult>.Success(
            new SystemStatusResult(await probe.IsReachableAsync(cancellationToken)));
}
