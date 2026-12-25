using SirketKarnesi.Domain.QuotePipeline;
using SirketKarnesi.Domain.Tenancy;

namespace SirketKarnesi.Application.QuotePipeline;

/// <summary>A user who can appear as a quote's responsible person, or is asked about as one.</summary>
public sealed record PipelinePerson(Guid Id, string Name, Role Role);

/// <summary>What a pipeline list asks for; null means no limit on that field.</summary>
public sealed record QuoteSelection(
    IReadOnlyList<QuoteState> States, DateOnly? OpenedFrom, DateOnly? OpenedBefore, Guid? ResponsibleUserId,
    int? Page, int PageSize);

/// <summary>One row of the pipeline as stored; age is computed by the handler.</summary>
public sealed record StoredQuoteRow(
    Guid Id, string Number, string Title, int CurrentRevision, Guid CustomerId, string CustomerName, decimal Amount,
    QuoteState State, DateOnly OpenedOn, Guid ResponsibleUserId, string ResponsibleName);

public sealed record StoredQuotePage(IReadOnlyList<StoredQuoteRow> Rows, decimal OpenTotal, int OpenCount, int TotalRows);

public enum CustomerSave
{
    Saved,

    /// <summary>Another card of this organization has the same normalized name.</summary>
    DuplicateName,
}

public enum QuoteSave
{
    Saved,

    /// <summary>The database refused a reference: the customer or a user is not of this tenant.</summary>
    ReferenceNotFound,

    /// <summary>Another action saved a revision with the same number first (spec 0006, R4).</summary>
    Conflict,
}

/// <summary>Won and lost quotes of one quarter: counts and the sums of their latest amounts.</summary>
public sealed record StoredFigures(int Won, int Lost, decimal WonAmount, decimal LostAmount);

/// <summary>Spec 0005: customers and quotes of the current tenant only (row-level security and filters).</summary>
public interface IPipelineStore
{
    Task<string> TimeZoneAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<Customer>> FindCustomersAsync(string normalizedTerm, int max, CancellationToken cancellationToken);

    Task<Customer?> GetCustomerAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// Adds the card unless another card has its normalized name; then returns that card. A name taken
    /// by a concurrent request in the meantime is DuplicateName without a card.
    /// </summary>
    Task<(CustomerSave Outcome, Customer? Existing)> AddCustomerAsync(Customer customer, CancellationToken cancellationToken);

    /// <summary>Saves an edited card on the same terms as <see cref="AddCustomerAsync"/>.</summary>
    Task<(CustomerSave Outcome, Customer? Existing)> SaveCustomerAsync(Customer customer, CancellationToken cancellationToken);

    Task<PipelinePerson?> GetPersonAsync(Guid userId, CancellationToken cancellationToken);

    Task<IReadOnlyList<PipelinePerson>> ListPeopleAsync(IReadOnlyList<Role> roles, CancellationToken cancellationToken);

    /// <summary>The next number of the year, under the counter's row lock, in the current transaction (BR-3).</summary>
    Task<QuoteNumber> NextNumberAsync(int year, CancellationToken cancellationToken);

    Task<QuoteSave> AddQuoteAsync(Quote quote, QuoteRevision r0, CancellationToken cancellationToken);

    Task<Quote?> GetQuoteAsync(Guid id, CancellationToken cancellationToken);

    Task<QuoteSave> SaveQuoteAsync(Quote quote, CancellationToken cancellationToken);

    Task<IReadOnlyList<QuoteRevision>> RevisionsAsync(Guid quoteId, CancellationToken cancellationToken);

    Task<StoredQuotePage> ListQuotesAsync(QuoteSelection selection, CancellationToken cancellationToken);

    /// <summary>Spec 0006, R4: the quote locked for this request's transaction, read after the lock.</summary>
    Task<Quote?> LockQuoteAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Saves the locked quote's change, with its new revision when there is one.</summary>
    Task<QuoteSave> SaveActionAsync(QuoteRevision? revision, CancellationToken cancellationToken);

    /// <summary>Spec 0006, R5: closed between the two days (inclusive), optionally of one responsible person.</summary>
    Task<StoredFigures> FiguresAsync(DateOnly from, DateOnly to, Guid? responsibleUserId, CancellationToken cancellationToken);
}
