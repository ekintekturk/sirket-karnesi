using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SirketKarnesi.Application.Abstractions;
using SirketKarnesi.Application.History;
using SirketKarnesi.Application.Identity;
using SirketKarnesi.Application.Jobs;
using SirketKarnesi.Application.Pipeline;
using SirketKarnesi.Application.QuotePipeline;
using SirketKarnesi.Application.Scorecard;
using SirketKarnesi.Application.SystemStatus;
using SirketKarnesi.Application.Tenancy;

namespace SirketKarnesi.Application;

public static class DependencyInjection
{
    /// <summary>Order is the contract: validation, authorization, tenant, telemetry.</summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<IDispatcher, Dispatcher>();
        services.TryAddScoped<ICallerTenant, NoCallerTenant>();
        services.TryAddScoped<ICallerIdentity, NoCallerTenant>();
        services.AddScoped(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));
        services.AddScoped(typeof(IPipelineBehavior<,>), typeof(AuthorizationBehavior<,>));
        services.AddScoped(typeof(IPipelineBehavior<,>), typeof(TenantBehavior<,>));
        services.AddScoped(typeof(IPipelineBehavior<,>), typeof(TelemetryBehavior<,>));
        services.AddScoped<IRequestHandler<GetSystemStatusQuery, SystemStatusResult>, GetSystemStatusHandler>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IRequestHandler<SignInCommand, SignInOutcome>, SignInHandler>();
        services.AddScoped<IValidator<SignInCommand>, SignInValidator>();
        services.AddScoped<IRequestHandler<RenewSessionCommand, RenewOutcome>, RenewSessionHandler>();
        services.AddScoped<IRequestHandler<SignOutCommand, bool>, SignOutHandler>();
        services.AddScoped<IRequestHandler<GetCurrentSessionQuery, CurrentSession>, GetCurrentSessionHandler>();
        services.AddScoped<IRequestHandler<GetScorecardQuery, Scorecard.Scorecard>, GetScorecardHandler>();
        AddQuotePipeline(services);
        AddJobs(services);

        // Spec 0012: the history of a job and of a quote.
        services.AddScoped<IRequestHandler<JobHistoryQuery, HistoryPage>, JobHistoryHandler>();
        services.AddScoped<IRequestHandler<QuoteHistoryQuery, HistoryPage>, QuoteHistoryHandler>();
        return services;
    }

    private static void AddQuotePipeline(IServiceCollection services)
    {
        services.AddScoped<IRequestHandler<FindCustomersQuery, IReadOnlyList<CustomerCard>>, FindCustomersHandler>();
        services.AddScoped<IRequestHandler<CreateCustomerCommand, CustomerOutcome>, CreateCustomerHandler>();
        services.AddScoped<IValidator<CreateCustomerCommand>, CreateCustomerValidator>();
        services.AddScoped<IRequestHandler<EditCustomerCommand, CustomerOutcome>, EditCustomerHandler>();
        services.AddScoped<IValidator<EditCustomerCommand>, EditCustomerValidator>();
        services.AddScoped<IRequestHandler<OpenQuoteCommand, OpenedQuote>, OpenQuoteHandler>();
        services.AddScoped<IValidator<OpenQuoteCommand>, OpenQuoteValidator>();
        services.AddScoped<IRequestHandler<ListQuotesQuery, QuotePage>, ListQuotesHandler>();
        services.AddScoped<IRequestHandler<GetQuoteQuery, QuoteDetail>, GetQuoteHandler>();
        services.AddScoped<IRequestHandler<HandOverQuoteCommand, bool>, HandOverQuoteHandler>();
        services.AddScoped<IRequestHandler<ReviseQuoteCommand, QuoteChanged>, ReviseQuoteHandler>();
        services.AddScoped<IRequestHandler<SendQuoteCommand, QuoteChanged>, SendQuoteHandler>();
        services.AddScoped<IRequestHandler<CloseQuoteCommand, QuoteChanged>, CloseQuoteHandler>();
        services.AddScoped<IRequestHandler<ListResponsiblesQuery, IReadOnlyList<PipelinePerson>>, ListResponsiblesHandler>();
    }

    private static void AddJobs(IServiceCollection services)
    {
        services.AddScoped<IRequestHandler<OpenJobFromQuoteCommand, OpenedJob>, OpenJobFromQuoteHandler>();
        services.AddScoped<IValidator<OpenJobFromQuoteCommand>, OpenJobFromQuoteValidator>();
        services.AddScoped<IRequestHandler<OpenJobCommand, OpenedJob>, OpenJobHandler>();
        services.AddScoped<IValidator<OpenJobCommand>, OpenJobValidator>();
        services.AddScoped<IRequestHandler<ListJobsQuery, JobPage>, ListJobsHandler>();
        services.AddScoped<IRequestHandler<GetJobQuery, JobDetail>, GetJobHandler>();
        services.AddScoped<IRequestHandler<JobsOfQuotesQuery, IReadOnlyList<JobLink>>, JobsOfQuotesHandler>();
        services.AddScoped<IRequestHandler<CollectLineCommand, JobChanged>, CollectLineHandler>();
        services.AddScoped<IRequestHandler<PreviewCollectionQuery, CollectionPreview>, PreviewCollectionHandler>();
        services.AddScoped<IRequestHandler<UndoCollectionCommand, JobChanged>, UndoCollectionHandler>();
        services.AddScoped<IRequestHandler<CompleteJobCommand, JobChanged>, CompleteJobHandler>();
        services.AddScoped<IRequestHandler<CancelJobCommand, JobChanged>, CancelJobHandler>();
    }

    /// <summary>Commands that name their own tenant. Registered by the Cli only, never by a web host.</summary>
    public static IServiceCollection AddOperatorCommands(this IServiceCollection services)
    {
        services.AddScoped<
            IRequestHandler<CreateOrganizationCommand, CreateOrganizationResult>, CreateOrganizationHandler>();
        services.AddScoped<IValidator<CreateOrganizationCommand>, CreateOrganizationValidator>();
        services.AddScoped<
            IRequestHandler<SetInitialPasswordCommand, SetInitialPasswordResult>, SetInitialPasswordHandler>();
        services.AddScoped<IValidator<SetInitialPasswordCommand>, SetInitialPasswordValidator>();
        return services;
    }
}
