using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using SirketKarnesi.Application.Abstractions;
using SirketKarnesi.Domain.Common;
using SirketKarnesi.Domain.Tenancy;
using Xunit;

namespace SirketKarnesi.Application.Tests;

public sealed class PipelineTests
{
    private readonly List<string> _log = [];

    [Fact]
    public async Task A_request_without_a_tenant_throws_and_its_handler_never_runs()
    {
        await Should.ThrowAsync<MissingTenantContextException>(() => Dispatcher(tenant: null)
            .SendAsync(new TenantQuery("x"), TestContext.Current.CancellationToken));
        _log.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_tenant_request_runs_inside_the_callers_scope()
    {
        var tenant = Guid.CreateVersion7();
        var result = await Dispatcher(tenant)
            .SendAsync(new TenantQuery("x"), TestContext.Current.CancellationToken);
        result.IsSuccess.ShouldBeTrue();
        _log.ShouldBe([$"enter {tenant}", "handle", "leave"]);
    }

    [Fact]
    public async Task An_invalid_request_fails_before_any_scope_opens()
    {
        var result = await Dispatcher(Guid.CreateVersion7())
            .SendAsync(new TenantQuery(""), TestContext.Current.CancellationToken);
        result.Error!.Code.ShouldBe("validation");
        _log.ShouldBeEmpty();
    }

    private IDispatcher Dispatcher(Guid? tenant)
    {
        var services = new ServiceCollection();
        services.AddSingleton<ICallerTenant>(new Caller(tenant));
        services.AddSingleton<ITenantScope>(new LoggingScope(_log));
        services.AddSingleton(_log);
        services.AddScoped<IRequestHandler<TenantQuery, string>, TenantQueryHandler>();
        services.AddScoped<IValidator<TenantQuery>, TenantQueryValidator>();
        services.AddApplication();
        return services.BuildServiceProvider().GetRequiredService<IDispatcher>();
    }

    [AllowedRoles(Role.Owner, Role.Sales, Role.Finance, Role.Viewer)]
    private sealed record TenantQuery(string Text) : IRequest<string>;

    private sealed class TenantQueryValidator : AbstractValidator<TenantQuery>
    {
        public TenantQueryValidator() => RuleFor(q => q.Text).NotEmpty();
    }

    private sealed class TenantQueryHandler(List<string> log) : IRequestHandler<TenantQuery, string>
    {
        public Task<Result<string>> HandleAsync(TenantQuery request, CancellationToken cancellationToken)
        {
            log.Add("handle");
            return Task.FromResult(Result<string>.Success("ok"));
        }
    }

    private sealed record Caller(Guid? TenantId) : ICallerTenant;

    private sealed class LoggingScope(List<string> log) : ITenantScope
    {
        public async Task<Result<T>> ExecuteAsync<T>(
            Guid tenantId, Func<CancellationToken, Task<Result<T>>> work, CancellationToken cancellationToken)
        {
            log.Add($"enter {tenantId}");
            var result = await work(cancellationToken);
            log.Add("leave");
            return result;
        }
    }
}
