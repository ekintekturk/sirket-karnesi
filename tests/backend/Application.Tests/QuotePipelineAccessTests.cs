using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using SirketKarnesi.Application.Abstractions;
using SirketKarnesi.Application.QuotePipeline;
using SirketKarnesi.Domain.QuotePipeline;
using SirketKarnesi.Domain.Tenancy;
using Xunit;

namespace SirketKarnesi.Application.Tests;

/// <summary>Spec 0005, R6: who may send which pipeline request, before any store is reached.</summary>
public sealed class QuotePipelineAccessTests
{
    private static readonly Guid Tenant = Guid.CreateVersion7();
    private static readonly Guid Me = Guid.CreateVersion7();
    private static readonly Guid Other = Guid.CreateVersion7();

    public static TheoryData<string, Role[]> Matrix => new()
    {
        { nameof(FindCustomersQuery), [Role.Owner, Role.Sales, Role.Finance] },
        { nameof(CreateCustomerCommand), [Role.Owner, Role.Sales] },
        { nameof(EditCustomerCommand), [Role.Owner, Role.Sales] },
        { nameof(ListQuotesQuery), [Role.Owner, Role.Sales, Role.Finance] },
        { nameof(GetQuoteQuery), [Role.Owner, Role.Sales, Role.Finance] },
        { nameof(OpenQuoteCommand), [Role.Owner, Role.Sales] },
        { nameof(HandOverQuoteCommand), [Role.Owner] },
        { nameof(ListResponsiblesQuery), [Role.Owner, Role.Finance] },
    };

    [Theory]
    [MemberData(nameof(Matrix))]
    public async Task Each_request_is_open_to_its_roles_only(string name, Role[] allowed)
    {
        foreach (var role in Enum.GetValues<Role>())
        {
            var store = new Store();
            var result = await Send(Request(name), store, role);
            if (allowed.Contains(role))
            {
                result.ShouldNotBe("forbidden", $"{name} as {role}");
            }
            else
            {
                result.ShouldBe("forbidden", $"{name} as {role}");
                store.Calls.ShouldBeEmpty($"{name} as {role}");
            }
        }
    }

    [Fact]
    public async Task A_salesperson_lists_own_quotes_whatever_is_asked()
    {
        var store = new Store();
        await Send(new ListQuotesQuery(StateFilter.Open, PeriodFilter.All, Other, null), store, Role.Sales);
        store.Selection!.ResponsibleUserId.ShouldBe(Me);
    }

    [Fact]
    public async Task A_salesperson_cannot_open_a_quote_for_someone_else()
    {
        var store = new Store();
        (await Send(new OpenQuoteCommand(Guid.CreateVersion7(), "T", 1000m, null, Other), store, Role.Sales)).ShouldBe("forbidden");
        store.Calls.ShouldBeEmpty();
    }

    [Fact]
    public void No_request_carries_an_organization() =>
        typeof(OpenQuoteCommand).Assembly.GetTypes()
            .Where(t => t.Namespace == typeof(OpenQuoteCommand).Namespace && t.Name.EndsWith("Command", StringComparison.Ordinal)
                || t.Namespace == typeof(OpenQuoteCommand).Namespace && t.Name.EndsWith("Query", StringComparison.Ordinal))
            .SelectMany(t => t.GetProperties())
            .Select(p => p.Name)
            .ShouldNotContain(n => n.Contains("Tenant", StringComparison.OrdinalIgnoreCase)
                || n.Contains("Organization", StringComparison.OrdinalIgnoreCase));

    private static object Request(string name) => name switch
    {
        nameof(FindCustomersQuery) => new FindCustomersQuery("vega"),
        nameof(CreateCustomerCommand) => new CreateCustomerCommand("Vega", null, null),
        nameof(EditCustomerCommand) => new EditCustomerCommand(Guid.CreateVersion7(), "Vega", null, null),
        nameof(ListQuotesQuery) => new ListQuotesQuery(StateFilter.Open, PeriodFilter.All, null, null),
        nameof(GetQuoteQuery) => new GetQuoteQuery(Guid.CreateVersion7()),
        nameof(OpenQuoteCommand) => new OpenQuoteCommand(Guid.CreateVersion7(), "T", 1000m, null, null),
        nameof(HandOverQuoteCommand) => new HandOverQuoteCommand(Guid.CreateVersion7(), Other),
        _ => new ListResponsiblesQuery(),
    };

    private static async Task<string?> Send(object request, Store store, Role role)
    {
        var services = new ServiceCollection();
        var caller = new Caller(Tenant, Me, role);
        services.AddSingleton<ICallerTenant>(caller);
        services.AddSingleton<ICallerIdentity>(caller);
        services.AddSingleton<ITenantScope>(new PassThroughScope());
        services.AddSingleton<IPipelineStore>(store);
        services.AddSingleton<IEventLog>(new NoEventLog());
        services.AddSingleton<TimeProvider>(new FixedClock(new DateTimeOffset(2026, 12, 25, 9, 0, 0, TimeSpan.Zero)));
        services.AddApplication();
        var dispatcher = services.BuildServiceProvider().GetRequiredService<IDispatcher>();
        dynamic result = await dispatcher.SendAsync((dynamic)request, TestContext.Current.CancellationToken);
        return result.IsSuccess ? null : (string)result.Error.Code;
    }


    private sealed class NoEventLog : IEventLog
    {
        public void Record(Domain.History.EventEntry entry)
        {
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

    private sealed class Store : IPipelineStore
    {
        public List<string> Calls { get; } = [];

        public QuoteSelection? Selection { get; private set; }

        private T Note<T>(string call, T value)
        {
            Calls.Add(call);
            return value;
        }

        public Task<string> TimeZoneAsync(CancellationToken c) => Task.FromResult(Note("zone", "Europe/Istanbul"));

        public Task<IReadOnlyList<Customer>> FindCustomersAsync(string n, int m, CancellationToken c) =>
            Task.FromResult(Note<IReadOnlyList<Customer>>("find", []));

        public Task<Customer?> GetCustomerAsync(Guid id, CancellationToken c) => Task.FromResult(Note<Customer?>("customer", null));

        public Task<(CustomerSave Outcome, Customer? Existing)> AddCustomerAsync(Customer x, CancellationToken c) =>
            Task.FromResult(Note("add", (CustomerSave.Saved, (Customer?)null)));

        public Task<(CustomerSave Outcome, Customer? Existing)> SaveCustomerAsync(Customer x, CancellationToken c) =>
            Task.FromResult(Note("save", (CustomerSave.Saved, (Customer?)null)));

        public Task<PipelinePerson?> GetPersonAsync(Guid id, CancellationToken c) =>
            Task.FromResult(Note<PipelinePerson?>("person", new PipelinePerson(id, "Kişi", Role.Sales)));

        public Task<IReadOnlyList<PipelinePerson>> ListPeopleAsync(IReadOnlyList<Role> r, CancellationToken c) =>
            Task.FromResult(Note<IReadOnlyList<PipelinePerson>>("people", []));

        public Task<QuoteNumber> NextNumberAsync(int y, CancellationToken c) => Task.FromResult(Note("number", new QuoteNumber(y, 1)));

        public Task<QuoteSave> AddQuoteAsync(Quote q, QuoteRevision r, CancellationToken c) => Task.FromResult(Note("addQuote", QuoteSave.Saved));

        public Task<Quote?> GetQuoteAsync(Guid id, CancellationToken c) => Task.FromResult(Note<Quote?>("quote", null));

        public Task<QuoteSave> SaveQuoteAsync(Quote q, CancellationToken c) => Task.FromResult(Note("saveQuote", QuoteSave.Saved));

        public Task<IReadOnlyList<QuoteRevision>> RevisionsAsync(Guid id, CancellationToken c) =>
            Task.FromResult(Note<IReadOnlyList<QuoteRevision>>("revisions", []));

        public Task<StoredQuotePage> ListQuotesAsync(QuoteSelection s, CancellationToken c)
        {
            Selection = s;
            return Task.FromResult(Note("list", new StoredQuotePage([], 0m, 0, 0)));
        }

        public Task<Quote?> LockQuoteAsync(Guid id, CancellationToken c) => Task.FromResult(Note<Quote?>("quote", null));

        public Task<QuoteSave> SaveActionAsync(QuoteRevision? r, CancellationToken c) => Task.FromResult(Note("saveAction", QuoteSave.Saved));

        public Task<StoredFigures> FiguresAsync(DateOnly from, DateOnly to, Guid? responsible, CancellationToken c) =>
            Task.FromResult(Note("figures", new StoredFigures(0, 0, 0m, 0m)));
    }
}
