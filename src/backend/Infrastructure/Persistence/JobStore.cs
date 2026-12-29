using Microsoft.EntityFrameworkCore;
using Npgsql;
using SirketKarnesi.Application.Abstractions;
using SirketKarnesi.Application.Jobs;
using SirketKarnesi.Domain.Jobs;
using SirketKarnesi.Domain.QuotePipeline;

namespace SirketKarnesi.Infrastructure.Persistence;

/// <summary>
/// Specs 0007 and 0008, through the tenant-scoped context: row-level security and the query filters apply to
/// every statement, the counter's and the quote lock's included.
/// </summary>
internal sealed class JobStore(AppDbContext db, ITenantContext tenant) : IJobStore
{
    public async Task<string> TimeZoneAsync(CancellationToken cancellationToken) =>
        await db.Organizations.AsNoTracking().Select(o => o.TimeZone).SingleAsync(cancellationToken);

    /// <summary>
    /// <c>FOR UPDATE</c> waits for another request on this quote (an action or another opening) and then
    /// reads its committed row; whether it has a job is read after the lock.
    /// </summary>
    public async Task<QuoteForJob?> LockQuoteAsync(Guid quoteId, CancellationToken cancellationToken)
    {
        var quote = await db.Quotes.FromSql($"SELECT * FROM quotes WHERE id = {quoteId} FOR UPDATE").AsNoTracking()
            .SingleOrDefaultAsync(cancellationToken);
        if (quote is null)
        {
            return null;
        }

        var hasJob = await db.Jobs.AsNoTracking().AnyAsync(j => j.QuoteId == quoteId, cancellationToken);
        return new QuoteForJob(quote.Id, quote.Number, quote.Title, quote.State, quote.Amount, quote.CurrentRevision,
            quote.CustomerId, quote.ResponsibleUserId, hasJob);
    }

    public Task<bool> CustomerExistsAsync(Guid customerId, CancellationToken cancellationToken) =>
        db.Customers.AsNoTracking().AnyAsync(c => c.Id == customerId, cancellationToken);

    public async Task<JobPerson?> GetPersonAsync(Guid userId, CancellationToken cancellationToken) =>
        await db.Users.AsNoTracking().Where(u => u.Id == userId)
            .Select(u => new JobPerson(u.Id, u.Name, u.Role)).SingleOrDefaultAsync(cancellationToken);

    public async Task<JobNumber> NextNumberAsync(CancellationToken cancellationToken)
    {
        var tenantId = tenant.TenantId ?? throw new MissingTenantContextException("job number");
        var next = await db.Database.SqlQuery<int>($"""
            INSERT INTO job_number_counters (tenant_id, last_sequence) VALUES ({tenantId}, 1)
            ON CONFLICT (tenant_id) DO UPDATE SET last_sequence = job_number_counters.last_sequence + 1
            RETURNING last_sequence AS "Value"
            """).ToListAsync(cancellationToken);
        return new JobNumber(next.Single());
    }

    /// <summary>The unique index on the job's quote is the guard behind the quote lock.</summary>
    public async Task<JobSave> AddJobAsync(Job job, IReadOnlyList<RevenueLine> lines, CancellationToken cancellationToken)
    {
        db.Jobs.Add(job);
        db.RevenueLines.AddRange(lines);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return JobSave.Saved;
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: AppDbContext.UniqueJobQuoteIndex,
        })
        {
            db.ChangeTracker.Clear();
            return JobSave.QuoteHasJob;
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.ForeignKeyViolation,
        })
        {
            db.ChangeTracker.Clear();
            return JobSave.ReferenceNotFound;
        }
    }

    public async Task<StoredJobPage> ListJobsAsync(Guid? responsibleUserId, int page, int pageSize, CancellationToken cancellationToken)
    {
        var jobs = Visible(responsibleUserId);
        var total = await jobs.CountAsync(cancellationToken);
        var active = jobs.Where(j => j.State == JobState.Active);
        var activeTotal = await active.SumAsync(j => (decimal?)j.ContractAmount, cancellationToken) ?? 0m;
        var activeCount = await active.CountAsync(cancellationToken);
        var rows = await Rows(jobs).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);
        return new StoredJobPage(rows, total, activeTotal, activeCount);
    }

    public async Task<IReadOnlyList<StoredLine>> PlanLinesAsync(Guid? responsibleUserId, CancellationToken cancellationToken) =>
        await (from l in db.RevenueLines.AsNoTracking()
               join j in Visible(responsibleUserId) on l.JobId equals j.Id
               where l.State == RevenueLineState.Pending || l.State == RevenueLineState.Collected
               select new StoredLine(l.Year, l.MonthNumber, l.Amount, l.State)).ToListAsync(cancellationToken);

    /// <summary><c>FOR UPDATE</c> waits for another action on this job, then reads its committed row (T19).</summary>
    public Task<Job?> LockJobAsync(Guid id, CancellationToken cancellationToken) =>
        db.Jobs.FromSql($"SELECT * FROM jobs WHERE id = {id} FOR UPDATE").SingleOrDefaultAsync(cancellationToken);

    public Task<RevenueLine?> LockLineAsync(Guid jobId, Guid lineId, CancellationToken cancellationToken) =>
        db.RevenueLines.FromSql($"SELECT * FROM revenue_lines WHERE id = {lineId} AND job_id = {jobId} FOR UPDATE")
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<RevenueLine>> LockLinesAsync(Guid jobId, CancellationToken cancellationToken) =>
        await db.RevenueLines.FromSql($"SELECT * FROM revenue_lines WHERE job_id = {jobId} ORDER BY id FOR UPDATE")
            .ToListAsync(cancellationToken);

    public Task<RevenueLine?> GetLineAsync(Guid jobId, Guid lineId, CancellationToken cancellationToken) =>
        db.RevenueLines.AsNoTracking().SingleOrDefaultAsync(l => l.Id == lineId && l.JobId == jobId, cancellationToken);

    /// <summary>Tracked entities: only the changed columns are written, which the column grants allow.</summary>
    public async Task SaveAsync(RevenueLine? added, CancellationToken cancellationToken)
    {
        if (added is not null)
        {
            db.RevenueLines.Add(added);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<StoredJobRow?> GetJobAsync(Guid id, CancellationToken cancellationToken) =>
        await Rows(db.Jobs.AsNoTracking().Where(j => j.Id == id)).SingleOrDefaultAsync(cancellationToken);

    public Task<Job?> GetJobEntityAsync(Guid id, CancellationToken cancellationToken) =>
        db.Jobs.AsNoTracking().SingleOrDefaultAsync(j => j.Id == id, cancellationToken);

    public async Task<IReadOnlyList<RevenueLine>> LinesAsync(Guid jobId, CancellationToken cancellationToken) =>
        await db.RevenueLines.AsNoTracking().Where(l => l.JobId == jobId).ToListAsync(cancellationToken);

    public async Task<StoredJobSource?> SourceAsync(Guid quoteId, CancellationToken cancellationToken) =>
        await db.Quotes.AsNoTracking().Where(q => q.Id == quoteId)
            .Select(q => new StoredJobSource(q.Id, q.Number, q.CurrentRevision, q.Amount)).SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<StoredJobRow>> JobsOfQuotesAsync(IReadOnlyList<Guid> quoteIds, CancellationToken cancellationToken)
    {
        var ids = quoteIds.ToList();
        return await Rows(db.Jobs.AsNoTracking().Where(j => j.QuoteId != null && ids.Contains(j.QuoteId.Value)))
            .ToListAsync(cancellationToken);
    }

    private IQueryable<Job> Visible(Guid? responsibleUserId)
    {
        var jobs = db.Jobs.AsNoTracking();
        return responsibleUserId is { } responsible ? jobs.Where(j => j.ResponsibleUserId == responsible) : jobs;
    }

    /// <summary>Newest first (R6); the quote number when the job came from one.</summary>
    private IQueryable<StoredJobRow> Rows(IQueryable<Job> jobs) =>
        from j in jobs
        join c in db.Customers.AsNoTracking() on j.CustomerId equals c.Id
        join u in db.Users.AsNoTracking() on j.ResponsibleUserId equals u.Id
        join q in db.Quotes.AsNoTracking() on j.QuoteId equals (Guid?)q.Id into source
        from q in source.DefaultIfEmpty()
        orderby j.CreatedAt descending, j.Sequence descending
        select new StoredJobRow(j.Id, j.Number, j.Title, j.QuoteId, q == null ? null : q.Number, c.Id, c.Name, j.ContractAmount,
            j.State, j.ResponsibleUserId, u.Name,
            db.RevenueLines.Where(l => l.JobId == j.Id && l.State == RevenueLineState.Collected).Sum(l => (decimal?)l.Amount) ?? 0m,
            db.RevenueLines.Where(l => l.JobId == j.Id && l.State == RevenueLineState.Pending).Sum(l => (decimal?)l.Amount) ?? 0m);
}
