using Microsoft.EntityFrameworkCore;
using Npgsql;
using SirketKarnesi.Application.Abstractions;
using SirketKarnesi.Application.QuotePipeline;
using SirketKarnesi.Domain.QuotePipeline;
using SirketKarnesi.Domain.Tenancy;

namespace SirketKarnesi.Infrastructure.Persistence;

/// <summary>
/// Spec 0005, through the tenant-scoped context: row-level security and the query filters apply to
/// every statement, the number counter's included (it goes through EF Core, so the tenant guard sees it).
/// </summary>
internal sealed class PipelineStore(AppDbContext db, ITenantContext tenant) : IPipelineStore
{
    public async Task<string> TimeZoneAsync(CancellationToken cancellationToken) =>
        await db.Organizations.AsNoTracking().Select(o => o.TimeZone).SingleAsync(cancellationToken);

    public async Task<IReadOnlyList<Customer>> FindCustomersAsync(string normalizedTerm, int max, CancellationToken cancellationToken) =>
        await db.Customers.AsNoTracking()
            .Where(c => normalizedTerm == string.Empty || c.NormalizedName.Contains(normalizedTerm))
            .OrderBy(c => c.NormalizedName)
            .Take(max)
            .ToListAsync(cancellationToken);

    public Task<Customer?> GetCustomerAsync(Guid id, CancellationToken cancellationToken) =>
        db.Customers.SingleOrDefaultAsync(c => c.Id == id, cancellationToken);

    public Task<(CustomerSave Outcome, Customer? Existing)> AddCustomerAsync(Customer customer, CancellationToken cancellationToken)
    {
        db.Customers.Add(customer);
        return SaveCardAsync(customer, cancellationToken);
    }

    public Task<(CustomerSave Outcome, Customer? Existing)> SaveCustomerAsync(Customer customer, CancellationToken cancellationToken) =>
        SaveCardAsync(customer, cancellationToken);

    /// <summary>
    /// The name is checked before the write, so the existing card can be returned; the unique index
    /// catches a concurrent request in between. EF Core wraps the save in a savepoint, so the request's
    /// transaction stays usable after the refusal and the winner's card is read (PipelineStoreTests).
    /// </summary>
    private async Task<(CustomerSave Outcome, Customer? Existing)> SaveCardAsync(Customer customer, CancellationToken cancellationToken)
    {
        var existing = await db.Customers.AsNoTracking()
            .SingleOrDefaultAsync(c => c.NormalizedName == customer.NormalizedName && c.Id != customer.Id, cancellationToken);
        if (existing is not null)
        {
            db.ChangeTracker.Clear();
            return (CustomerSave.DuplicateName, existing);
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return (CustomerSave.Saved, null);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: AppDbContext.UniqueCustomerNameIndex,
        })
        {
            db.ChangeTracker.Clear();
            var winner = await db.Customers.AsNoTracking()
                .SingleOrDefaultAsync(c => c.NormalizedName == customer.NormalizedName, cancellationToken);
            return (CustomerSave.DuplicateName, winner);
        }
    }

    public async Task<PipelinePerson?> GetPersonAsync(Guid userId, CancellationToken cancellationToken) =>
        await db.Users.AsNoTracking().Where(u => u.Id == userId)
            .Select(u => new PipelinePerson(u.Id, u.Name, u.Role)).SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<PipelinePerson>> ListPeopleAsync(IReadOnlyList<Role> roles, CancellationToken cancellationToken) =>
        await db.Users.AsNoTracking().Where(u => roles.Contains(u.Role)).OrderBy(u => u.Name)
            .Select(u => new PipelinePerson(u.Id, u.Name, u.Role)).ToListAsync(cancellationToken);

    public async Task<QuoteNumber> NextNumberAsync(int year, CancellationToken cancellationToken)
    {
        var tenantId = tenant.TenantId ?? throw new MissingTenantContextException("quote number");
        var next = await db.Database.SqlQuery<int>($"""
            INSERT INTO quote_number_counters (tenant_id, year, last_sequence) VALUES ({tenantId}, {year}, 1)
            ON CONFLICT (tenant_id, year) DO UPDATE SET last_sequence = quote_number_counters.last_sequence + 1
            RETURNING last_sequence AS "Value"
            """).ToListAsync(cancellationToken);
        return new QuoteNumber(year, next.Single());
    }

    public async Task<QuoteSave> AddQuoteAsync(Quote quote, QuoteRevision r0, CancellationToken cancellationToken)
    {
        db.Quotes.Add(quote);
        db.QuoteRevisions.Add(r0);
        return await SaveReferencesAsync(cancellationToken);
    }

    public Task<Quote?> GetQuoteAsync(Guid id, CancellationToken cancellationToken) =>
        db.Quotes.SingleOrDefaultAsync(q => q.Id == id, cancellationToken);

    public Task<QuoteSave> SaveQuoteAsync(Quote quote, CancellationToken cancellationToken) => SaveReferencesAsync(cancellationToken);

    /// <summary>
    /// Spec 0006, R4: <c>FOR UPDATE</c> waits for another action on this quote and then reads its
    /// committed row. The tenant filter and row-level security apply to the locked read as to any other.
    /// </summary>
    public Task<Quote?> LockQuoteAsync(Guid id, CancellationToken cancellationToken) =>
        db.Quotes.FromSql($"SELECT * FROM quotes WHERE id = {id} FOR UPDATE").SingleOrDefaultAsync(cancellationToken);

    /// <summary>A repeated revision number is the conflict guard behind the lock and the version.</summary>
    public async Task<QuoteSave> SaveActionAsync(QuoteRevision? revision, CancellationToken cancellationToken)
    {
        if (revision is not null)
        {
            db.QuoteRevisions.Add(revision);
        }

        try
        {
            return await SaveReferencesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
        })
        {
            db.ChangeTracker.Clear();
            return QuoteSave.Conflict;
        }
    }

    public async Task<StoredFigures> FiguresAsync(DateOnly from, DateOnly to, Guid? responsibleUserId,
        CancellationToken cancellationToken)
    {
        var closed = db.Quotes.AsNoTracking()
            .Where(q => q.ClosedOn >= from && q.ClosedOn <= to && (q.State == QuoteState.Won || q.State == QuoteState.Lost));
        if (responsibleUserId is { } responsible)
        {
            closed = closed.Where(q => q.ResponsibleUserId == responsible);
        }

        var groups = await closed.GroupBy(q => q.State)
            .Select(g => new { State = g.Key, Count = g.Count(), Amount = g.Sum(q => q.Amount) })
            .ToListAsync(cancellationToken);
        var won = groups.SingleOrDefault(g => g.State == QuoteState.Won);
        var lost = groups.SingleOrDefault(g => g.State == QuoteState.Lost);
        return new StoredFigures(won?.Count ?? 0, lost?.Count ?? 0, won?.Amount ?? 0m, lost?.Amount ?? 0m);
    }

    /// <summary>A reference the database refuses belongs to no row of this tenant (composite keys).</summary>
    private async Task<QuoteSave> SaveReferencesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return QuoteSave.Saved;
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.ForeignKeyViolation,
        })
        {
            db.ChangeTracker.Clear();
            return QuoteSave.ReferenceNotFound;
        }
    }

    public async Task<IReadOnlyList<QuoteRevision>> RevisionsAsync(Guid quoteId, CancellationToken cancellationToken) =>
        await db.QuoteRevisions.AsNoTracking().Where(r => r.QuoteId == quoteId).OrderBy(r => r.RevisionNo)
            .ToListAsync(cancellationToken);

    public async Task<StoredQuotePage> ListQuotesAsync(QuoteSelection selection, CancellationToken cancellationToken)
    {
        var quotes = db.Quotes.AsNoTracking().AsQueryable();
        if (selection.OpenedFrom is { } from)
        {
            quotes = quotes.Where(q => q.OpenedOn >= from);
        }

        if (selection.OpenedBefore is { } before)
        {
            quotes = quotes.Where(q => q.OpenedOn < before);
        }

        if (selection.ResponsibleUserId is { } responsible)
        {
            quotes = quotes.Where(q => q.ResponsibleUserId == responsible);
        }

        var states = selection.States.ToList();
        var selected = quotes.Where(q => states.Contains(q.State));
        QuoteState[] open = [QuoteState.Draft, QuoteState.Sent, QuoteState.Revising];
        var openSelected = selected.Where(q => open.Contains(q.State));
        var openTotal = await openSelected.SumAsync(q => (decimal?)q.Amount, cancellationToken) ?? 0m;
        var openCount = await openSelected.CountAsync(cancellationToken);
        var total = await selected.CountAsync(cancellationToken);

        var rows = from q in selected
                   join c in db.Customers.AsNoTracking() on q.CustomerId equals c.Id
                   join u in db.Users.AsNoTracking() on q.ResponsibleUserId equals u.Id
                   orderby q.CreatedAt descending, q.Sequence descending
                   select new StoredQuoteRow(q.Id, q.Number, q.Title, q.CurrentRevision, c.Id, c.Name, q.Amount, q.State,
                       q.OpenedOn, q.ResponsibleUserId, u.Name);
        if (selection.Page is { } page)
        {
            rows = rows.Skip((page - 1) * selection.PageSize).Take(selection.PageSize);
        }

        return new StoredQuotePage(await rows.ToListAsync(cancellationToken), openTotal, openCount, total);
    }
}
