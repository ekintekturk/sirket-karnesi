using SirketKarnesi.Application.Abstractions;
using SirketKarnesi.Domain.Common;
using SirketKarnesi.Domain.Scorecard;
using SirketKarnesi.Domain.Tenancy;

namespace SirketKarnesi.Application.Scorecard;

/// <summary>
/// Spec 0003: the caller's scorecard. It has no field on purpose: the organization and the user come
/// from the verified caller only, never from the request (R3).
/// </summary>
[AllowedRoles(Role.Owner, Role.Sales, Role.Finance, Role.Viewer)]
public sealed record GetScorecardQuery : IRequest<Scorecard>;

/// <summary>The scorecard of this slice: who and which month, and that there is no data yet (R2, R5).</summary>
public sealed record Scorecard(string OrganizationName, string UserName, Role Role, int Year, int Month, bool IsEmpty);

/// <summary>The caller's organization and user, read inside the caller's tenant.</summary>
public sealed record ScorecardSubject(string OrganizationName, string TimeZone, string UserName, Role Role);

public interface IScorecardReader
{
    Task<ScorecardSubject?> ReadAsync(Guid userId, CancellationToken cancellationToken);
}

internal sealed class GetScorecardHandler(IScorecardReader reader, ICallerIdentity caller, TimeProvider time)
    : IRequestHandler<GetScorecardQuery, Scorecard>
{
    public async Task<Result<Scorecard>> HandleAsync(GetScorecardQuery request, CancellationToken cancellationToken)
    {
        if (caller.UserId is not { } userId || await reader.ReadAsync(userId, cancellationToken) is not { } subject)
        {
            return Result<Scorecard>.Failure(new Error("not_found", "The caller's user does not exist."));
        }

        // R4: the month of the organization's time zone, from the service's clock.
        var period = ScorecardPeriod.Of(time.GetUtcNow(), subject.TimeZone);
        return Result<Scorecard>.Success(
            new Scorecard(subject.OrganizationName, subject.UserName, subject.Role, period.Year, period.Month, IsEmpty: true));
    }
}
