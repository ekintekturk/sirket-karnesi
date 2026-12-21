using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using SirketKarnesi.Application.Abstractions;
using SirketKarnesi.Domain.Common;
using SirketKarnesi.Domain.Tenancy;
using Xunit;

namespace SirketKarnesi.Application.Tests;

/// <summary>docs/security.md, "Default deny": a request runs only for the roles it names.</summary>
public sealed class AuthorizationBehaviorTests
{
    private readonly List<string> _log = [];

    [Fact]
    public async Task A_request_that_names_no_roles_is_refused_and_never_runs()
    {
        var result = await Dispatcher(Role.Owner).SendAsync(new Undeclared(), TestContext.Current.CancellationToken);
        result.Error!.Code.ShouldBe("forbidden");
        _log.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(Role.Owner, true)]
    [InlineData(Role.Finance, true)]
    [InlineData(Role.Sales, false)]
    [InlineData(Role.Viewer, false)]
    public async Task A_request_runs_only_for_its_roles(Role role, bool runs)
    {
        var result = await Dispatcher(role).SendAsync(new OwnerOrFinance(), TestContext.Current.CancellationToken);
        result.IsSuccess.ShouldBe(runs);
        if (!runs)
        {
            result.Error!.Code.ShouldBe("forbidden");
        }

        _log.Contains("handle").ShouldBe(runs);
    }

    [Fact]
    public async Task A_tenantless_request_needs_no_caller()
    {
        var result = await Dispatcher(role: null, tenant: null)
            .SendAsync(new Tenantless(), TestContext.Current.CancellationToken);
        result.IsSuccess.ShouldBeTrue();
    }

    private IDispatcher Dispatcher(Role? role, Guid? tenant = default)
    {
        var services = new ServiceCollection();
        var caller = new Caller(tenant ?? Guid.CreateVersion7(), Guid.CreateVersion7(), role);
        services.AddSingleton<ICallerTenant>(caller);
        services.AddSingleton<ICallerIdentity>(caller);
        services.AddSingleton<ITenantScope>(new PassThroughScope());
        services.AddSingleton(_log);
        services.AddScoped<IRequestHandler<Undeclared, string>, Handler<Undeclared>>();
        services.AddScoped<IRequestHandler<OwnerOrFinance, string>, Handler<OwnerOrFinance>>();
        services.AddScoped<IRequestHandler<Tenantless, string>, Handler<Tenantless>>();
        services.AddApplication();
        return services.BuildServiceProvider().GetRequiredService<IDispatcher>();
    }

    private sealed record Undeclared : IRequest<string>;

    [AllowedRoles(Role.Owner, Role.Finance)]
    private sealed record OwnerOrFinance : IRequest<string>;

    private sealed record Tenantless : IRequest<string>, ITenantlessRequest;

    private sealed class Handler<T>(List<string> log) : IRequestHandler<T, string>
        where T : IRequest<string>
    {
        public Task<Result<string>> HandleAsync(T request, CancellationToken cancellationToken)
        {
            log.Add("handle");
            return Task.FromResult(Result<string>.Success("ok"));
        }
    }

    private sealed record Caller(Guid? TenantId, Guid? UserId, Role? Role) : ICallerTenant, ICallerIdentity;

    private sealed class PassThroughScope : ITenantScope
    {
        public Task<Result<T>> ExecuteAsync<T>(
            Guid tenantId, Func<CancellationToken, Task<Result<T>>> work, CancellationToken cancellationToken) =>
            work(cancellationToken);
    }
}
