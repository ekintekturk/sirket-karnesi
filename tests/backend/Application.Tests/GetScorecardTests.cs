using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using SirketKarnesi.Application;
using SirketKarnesi.Application.Abstractions;
using SirketKarnesi.Application.Scorecard;
using SirketKarnesi.Domain.Tenancy;
using Xunit;

namespace SirketKarnesi.Application.Tests;

/// <summary>Spec 0003, R1–R5: the empty scorecard of the caller's own organization.</summary>
public sealed class GetScorecardTests
{
    private static readonly Guid Tenant = Guid.CreateVersion7();
    private static readonly Guid User = Guid.CreateVersion7();

    // 21:00 UTC on 30 November = 00:00 on 1 December in Istanbul.
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 21, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(Role.Owner)]
    [InlineData(Role.Sales)]
    [InlineData(Role.Finance)]
    [InlineData(Role.Viewer)]
    public async Task Every_role_gets_its_empty_scorecard(Role role)
    {
        var reader = new Reader(new ScorecardSubject("Örnek Mühendislik A.Ş.", "Europe/Istanbul", "Ayşe Yılmaz", role));
        var result = await Dispatcher(reader, role).SendAsync(new GetScorecardQuery(), TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBe(new Scorecard.Scorecard("Örnek Mühendislik A.Ş.", "Ayşe Yılmaz", role, 2026, 12, IsEmpty: true));
        reader.AskedFor.ShouldBe([User]);
    }

    [Fact]
    public async Task The_period_uses_the_organization_time_zone()
    {
        var reader = new Reader(new ScorecardSubject("Org", "America/New_York", "Bob", Role.Owner));
        var result = await Dispatcher(reader, Role.Owner).SendAsync(new GetScorecardQuery(), TestContext.Current.CancellationToken);
        (result.Value.Year, result.Value.Month).ShouldBe((2026, 11));
    }

    [Fact]
    public async Task A_user_that_no_longer_exists_gets_no_scorecard()
    {
        var result = await Dispatcher(new Reader(null), Role.Owner)
            .SendAsync(new GetScorecardQuery(), TestContext.Current.CancellationToken);
        result.Error!.Code.ShouldBe("not_found");
    }

    [Fact]
    public async Task Without_a_caller_nothing_is_read()
    {
        var reader = new Reader(new ScorecardSubject("Org", "Europe/Istanbul", "Bob", Role.Owner));
        // The pipeline fails loudly without a caller (docs/architecture.md, tenant context).
        await Should.ThrowAsync<MissingTenantContextException>(() =>
            Dispatcher(reader, role: null).SendAsync(new GetScorecardQuery(), TestContext.Current.CancellationToken));
        reader.AskedFor.ShouldBeEmpty();
    }

    [Fact]
    public void The_query_carries_nothing_that_could_name_an_organization() =>
        typeof(GetScorecardQuery).GetProperties().ShouldBeEmpty();

    private static IDispatcher Dispatcher(Reader reader, Role? role)
    {
        var services = new ServiceCollection();
        var caller = new Caller(role is null ? null : Tenant, role is null ? null : User, role);
        services.AddSingleton<ICallerTenant>(caller);
        services.AddSingleton<ICallerIdentity>(caller);
        services.AddSingleton<ITenantScope>(new PassThroughScope());
        services.AddSingleton<IScorecardReader>(reader);
        services.AddSingleton<TimeProvider>(new FixedClock(Now));
        services.AddApplication();
        return services.BuildServiceProvider().GetRequiredService<IDispatcher>();
    }

    private sealed class Reader(ScorecardSubject? subject) : IScorecardReader
    {
        public List<Guid> AskedFor { get; } = [];

        public Task<ScorecardSubject?> ReadAsync(Guid userId, CancellationToken cancellationToken)
        {
            AskedFor.Add(userId);
            return Task.FromResult(subject);
        }
    }

    private sealed record Caller(Guid? TenantId, Guid? UserId, Role? Role) : ICallerTenant, ICallerIdentity;

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class PassThroughScope : ITenantScope
    {
        public Task<Domain.Common.Result<T>> ExecuteAsync<T>(
            Guid tenantId, Func<CancellationToken, Task<Domain.Common.Result<T>>> work, CancellationToken cancellationToken) =>
            work(cancellationToken);
    }
}
