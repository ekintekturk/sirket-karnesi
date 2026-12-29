using SirketKarnesi.Application.Abstractions;
using SirketKarnesi.Domain.Common;
using SirketKarnesi.Domain.History;
using SirketKarnesi.Domain.Jobs;
using SirketKarnesi.Domain.Tenancy;

namespace SirketKarnesi.Application.Jobs;

/// <summary>The job's version after the action; the next action names it.</summary>
public sealed record JobChanged(int Version);

/// <summary>R3: what a collection of this amount on this date would do; the screen shows it, it computes no money.</summary>
public sealed record CollectionPreview(decimal Collected, decimal Rest, int CountsInYear, int CountsInMonth);

/// <summary>Spec 0008, R1–R3: Owner and Finance collect a pending line, in full or in part.</summary>
[AllowedRoles(Role.Owner, Role.Finance)]
public sealed record CollectLineCommand(Guid JobId, Guid LineId, DateOnly Date, decimal Amount, string? Note, int Version)
    : IRequest<JobChanged>;

[AllowedRoles(Role.Owner, Role.Finance)]
public sealed record PreviewCollectionQuery(Guid JobId, Guid LineId, DateOnly Date, decimal Amount) : IRequest<CollectionPreview>;

/// <summary>R4: the Owner only.</summary>
[AllowedRoles(Role.Owner)]
public sealed record UndoCollectionCommand(Guid JobId, Guid LineId, int Version) : IRequest<JobChanged>;

/// <summary>R5: the Owner only.</summary>
[AllowedRoles(Role.Owner)]
public sealed record CompleteJobCommand(Guid JobId, int Version) : IRequest<JobChanged>;

/// <summary>R6: the Owner only.</summary>
[AllowedRoles(Role.Owner)]
public sealed record CancelJobCommand(Guid JobId, int Version) : IRequest<JobChanged>;

/// <summary>
/// The refusals of spec 0008 (409). After the job's (and line's) lock the checks run in this order:
/// a collection's own refusals first (job cancelled, line collected), then any other state that makes
/// the action impossible, then a version the caller saw that is no longer the job's (plan 0008, M-1, H-1).
/// </summary>
internal static class CollectionRules
{
    public const string LineCollected = "line_collected";
    public const string JobCancelled = "job_cancelled";
    public const string StateChanged = "state_changed";

    public static Error Refused(string code) => new(code, code switch
    {
        LineCollected => "the line is already collected",
        JobCancelled => "the job is cancelled",
        _ => "the job has changed",
    });

    /// <summary>The job, or not found; the role check has already run, and every role here sees every job.</summary>
    public static async Task<Job?> LockJobAsync(IJobStore store, ICallerIdentity caller, Guid id, CancellationToken cancellationToken) =>
        await store.LockJobAsync(id, cancellationToken) is { } job && JobRules.MaySee(caller, job.ResponsibleUserId) ? job : null;

    public static async Task<Result<JobChanged>> SaveAsync(IJobStore store, Job job, RevenueLine? added,
        CancellationToken cancellationToken)
    {
        await store.SaveAsync(added, cancellationToken);
        return Result<JobChanged>.Success(new JobChanged(job.Version));
    }
}

internal sealed class CollectLineHandler(IJobStore store, ICallerIdentity caller, TimeProvider time, IEventLog log)
    : IRequestHandler<CollectLineCommand, JobChanged>
{
    public async Task<Result<JobChanged>> HandleAsync(CollectLineCommand request, CancellationToken cancellationToken)
    {
        if (await CollectionRules.LockJobAsync(store, caller, request.JobId, cancellationToken) is not { } job
            || await store.LockLineAsync(job.Id, request.LineId, cancellationToken) is not { } line)
        {
            return Result<JobChanged>.Failure(JobRules.NotFound("job or line"));
        }

        var refusal = !job.CanCollect ? CollectionRules.JobCancelled
            : line.State == RevenueLineState.Collected ? CollectionRules.LineCollected
            : line.State != RevenueLineState.Pending || request.Version != job.Version ? CollectionRules.StateChanged
            : null;
        if (refusal is not null)
        {
            return Result<JobChanged>.Failure(CollectionRules.Refused(refusal));
        }

        var today = JobRules.Today(time, await store.TimeZoneAsync(cancellationToken));
        var errors = line.CheckCollection(request.Date, request.Amount, request.Note, today);
        if (errors.Count > 0)
        {
            return Result<JobChanged>.Failure(JobRules.Invalid(JobRules.Describe(errors)));
        }

        log.Record(EventEntry.Collected(line, request.Date, request.Amount, request.Note, caller.UserId!.Value, time.GetUtcNow()));
        var rest = line.Collect(request.Date, request.Amount, request.Note);
        job.Touch();
        return await CollectionRules.SaveAsync(store, job, rest, cancellationToken);
    }
}

internal sealed class PreviewCollectionHandler(IJobStore store, ICallerIdentity caller, TimeProvider time)
    : IRequestHandler<PreviewCollectionQuery, CollectionPreview>
{
    public async Task<Result<CollectionPreview>> HandleAsync(PreviewCollectionQuery request, CancellationToken cancellationToken)
    {
        if (await store.GetJobEntityAsync(request.JobId, cancellationToken) is not { } job
            || !JobRules.MaySee(caller, job.ResponsibleUserId)
            || await store.GetLineAsync(job.Id, request.LineId, cancellationToken) is not { } line)
        {
            return Result<CollectionPreview>.Failure(JobRules.NotFound("job or line"));
        }

        if (!job.CanCollect)
        {
            return Result<CollectionPreview>.Failure(CollectionRules.Refused(CollectionRules.JobCancelled));
        }

        if (line.State != RevenueLineState.Pending)
        {
            return Result<CollectionPreview>.Failure(CollectionRules.Refused(line.State == RevenueLineState.Collected
                ? CollectionRules.LineCollected
                : CollectionRules.StateChanged));
        }

        var today = JobRules.Today(time, await store.TimeZoneAsync(cancellationToken));
        var errors = line.CheckCollection(request.Date, request.Amount, null, today);
        if (errors.Count > 0)
        {
            return Result<CollectionPreview>.Failure(JobRules.Invalid(JobRules.Describe(errors)));
        }

        var counts = Month.Of(request.Date);
        return Result<CollectionPreview>.Success(
            new CollectionPreview(request.Amount, line.Amount - request.Amount, counts.Year, counts.Number));
    }
}

internal sealed class UndoCollectionHandler(IJobStore store, ICallerIdentity caller, TimeProvider time, IEventLog log)
    : IRequestHandler<UndoCollectionCommand, JobChanged>
{
    public async Task<Result<JobChanged>> HandleAsync(UndoCollectionCommand request, CancellationToken cancellationToken)
    {
        if (await CollectionRules.LockJobAsync(store, caller, request.JobId, cancellationToken) is not { } job
            || await store.LockLineAsync(job.Id, request.LineId, cancellationToken) is not { } line)
        {
            return Result<JobChanged>.Failure(JobRules.NotFound("job or line"));
        }

        if (!job.CanUndo || line.State != RevenueLineState.Collected || request.Version != job.Version)
        {
            return Result<JobChanged>.Failure(CollectionRules.Refused(CollectionRules.StateChanged));
        }

        log.Record(EventEntry.CollectionUndone(line, caller.UserId!.Value, time.GetUtcNow()));
        line.Undo();
        job.Touch();
        return await CollectionRules.SaveAsync(store, job, null, cancellationToken);
    }
}

internal sealed class CompleteJobHandler(IJobStore store, ICallerIdentity caller, TimeProvider time, IEventLog log)
    : IRequestHandler<CompleteJobCommand, JobChanged>
{
    public async Task<Result<JobChanged>> HandleAsync(CompleteJobCommand request, CancellationToken cancellationToken)
    {
        if (await CollectionRules.LockJobAsync(store, caller, request.JobId, cancellationToken) is not { } job)
        {
            return Result<JobChanged>.Failure(JobRules.NotFound("job"));
        }

        if (!job.CanComplete || request.Version != job.Version)
        {
            return Result<JobChanged>.Failure(CollectionRules.Refused(CollectionRules.StateChanged));
        }

        log.Record(EventEntry.JobCompleted(job, await store.LinesAsync(job.Id, cancellationToken), caller.UserId!.Value,
            time.GetUtcNow()));
        job.Complete();
        return await CollectionRules.SaveAsync(store, job, null, cancellationToken);
    }
}

internal sealed class CancelJobHandler(IJobStore store, ICallerIdentity caller, TimeProvider time, IEventLog log)
    : IRequestHandler<CancelJobCommand, JobChanged>
{
    public async Task<Result<JobChanged>> HandleAsync(CancelJobCommand request, CancellationToken cancellationToken)
    {
        if (await CollectionRules.LockJobAsync(store, caller, request.JobId, cancellationToken) is not { } job)
        {
            return Result<JobChanged>.Failure(JobRules.NotFound("job"));
        }

        if (!job.CanCancel || request.Version != job.Version)
        {
            return Result<JobChanged>.Failure(CollectionRules.Refused(CollectionRules.StateChanged));
        }

        var lines = await store.LockLinesAsync(job.Id, cancellationToken);
        log.Record(EventEntry.JobCancelled(job, lines, caller.UserId!.Value, time.GetUtcNow()));
        job.Cancel(lines);
        return await CollectionRules.SaveAsync(store, job, null, cancellationToken);
    }
}
