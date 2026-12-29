using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using SirketKarnesi.Api;
using SirketKarnesi.Application.Abstractions;
using SirketKarnesi.Domain.History;
using SirketKarnesi.Domain.Jobs;
using SirketKarnesi.Domain.QuotePipeline;
using SirketKarnesi.Infrastructure.Persistence;
using Xunit;
using static SirketKarnesi.Integration.Tests.PipelineWorld;

namespace SirketKarnesi.Integration.Tests;

/// <summary>
/// Spec 0012, AC-1…AC-5: every action of R1 leaves exactly one entry with its R2 values, a refused action
/// none, and an action whose entry cannot be written is not applied. Entries are read from the database.
/// </summary>
public sealed class EventLogTests(DatabaseFixture database)
{
    private const string Instant = "2026-12-27T09:00:00Z";

    [Fact]
    public async Task Each_job_action_leaves_one_entry_with_its_values()
    {
        await using var api = Api(database);
        var org = await CreateAsync(database, api, "Olay İş", "owner:Owner", "mert:Finance");
        var (owner, mert) = (org["owner"], org["mert"]);
        var (job, detail) = await CollectionTests.JobAsync(owner);
        var (october, november, december) = (detail.Lines[0], detail.Lines[1], detail.Lines[2]);

        var v = await mert.CollectAsync(job.Id, october.Id, detail.Version, "10000.00", "2026-12-20", "  Havale  ").ChangedAsync();
        v = await owner.CollectAsync(job.Id, december.Id, v, "33333.34", "2026-12-21").ChangedAsync();
        v = await owner.UndoAsync(job.Id, december.Id, v).ChangedAsync();
        v = await owner.CompleteAsync(job.Id, v).ChangedAsync();
        await owner.CancelJobAsync(job.Id, v).ChangedAsync();

        var entries = await database.EntriesAsync(job.Id);
        entries.Select(e => (e.Kind, e.Actor, e.Line)).ShouldBe([
            ("JobOpened", owner.UserId, null),
            ("LineCollected", mert.UserId, october.Id),
            ("LineCollected", owner.UserId, december.Id),
            ("CollectionUndone", owner.UserId, december.Id),
            ("JobCompleted", owner.UserId, null),
            ("JobCancelled", owner.UserId, null),
        ]);
        entries.Select(e => e.Values).ShouldBe([
            new EventValues
            {
                Amount = 100_000m, Template = AllocationKind.EqualInstallments, Installments = 3, StartYear = 2026, StartMonth = 10,
            },
            new EventValues
            {
                LineYear = 2026, LineMonth = 10, Amount = 33_333.33m, Collected = 10_000m, Rest = 23_333.33m,
                Date = new DateOnly(2026, 12, 20), Note = "Havale",
            },
            new EventValues
            {
                LineYear = 2026, LineMonth = 12, Amount = 33_333.34m, Collected = 33_333.34m, Rest = 0m,
                Date = new DateOnly(2026, 12, 21),
            },
            new EventValues { LineYear = 2026, LineMonth = 12, Collected = 33_333.34m, Date = new DateOnly(2026, 12, 21) },
            new EventValues { Count = 3, Amount = 90_000m },
            new EventValues { PreviousState = "Completed", Count = 3, Amount = 90_000m, StillCollected = 10_000m },
        ]);
        // The test clock runs on from its instant: the entries carry the request's time, to the minute here.
        (await database.AdminQueryAsync(
            "SELECT DISTINCT to_char(at AT TIME ZONE 'UTC', 'YYYY-MM-DD HH24:MI') FROM event_entries WHERE job_id = $1", job.Id))
            .ShouldBe(["2026-12-27 09:00"]);
    }

    [Fact]
    public async Task A_quote_job_and_a_monthly_job_keep_their_source_and_template()
    {
        await using var api = Api(database);
        var org = await CreateAsync(database, api, "Olay Kaynak", "owner:Owner");
        var owner = org["owner"];
        var customer = await owner.AddCustomerAsync("Vega");
        var quote = await owner.WonQuoteAsync(customer.Id);
        var fromQuote = await owner.OpenFromQuoteAsync(quote, JobActions.Equal(5)).CreatedAsync();
        var monthly = await owner.OpenDirectAsync(customer.Id, owner.UserId, 0m, JobActions.Monthly(10_000m, 2027, 2),
            startYear: 2026, startMonth: 9).CreatedAsync();
        var number = (await database.AdminQueryAsync("SELECT number FROM quotes WHERE id = $1", quote)).Single();

        (await database.EntriesAsync(fromQuote.Id)).Single().Values.ShouldBe(new EventValues
        {
            Amount = 1_100_000m,
            Template = AllocationKind.EqualInstallments,
            Installments = 5,
            StartYear = 2026,
            StartMonth = 12,
            QuoteNumber = number,
        });
        (await database.EntriesAsync(monthly.Id)).Single().Values.ShouldBe(new EventValues
        {
            Amount = 60_000m,
            Template = AllocationKind.MonthlyRecurring,
            MonthlyAmount = 10_000m,
            StartYear = 2026,
            StartMonth = 9,
            EndYear = 2027,
            EndMonth = 2,
        });
        (await database.EntriesAsync(quote)).Select(e => e.Kind).ShouldBe(["QuoteSent", "QuoteWon"]);
    }

    [Fact]
    public async Task Each_quote_action_leaves_one_entry_and_a_revision_or_the_same_responsible_none()
    {
        await using var api = Api(database);
        var org = await CreateAsync(database, api, "Olay Teklif", "owner:Owner", "asli:Sales", "kerem:Sales");
        var (owner, asli, kerem) = (org["owner"], org["asli"], org["kerem"]);
        var customer = await owner.AddCustomerAsync("Vega");

        var lost = await asli.OpenQuoteAsync(customer.Id, 395_000m);
        var v = await asli.SendAsync(lost.Id, 0).OkAsync();
        v = await asli.ReviseAsync(lost.Id, 380_000m, null, v).OkAsync();
        await asli.SendAsync(lost.Id, v).OkAsync();
        await HandOverAsync(owner, lost.Id, kerem.UserId);
        await HandOverAsync(owner, lost.Id, kerem.UserId);
        await kerem.CloseAsync(lost.Id, "Lost", "Competitor", "fiyat", (await kerem.DetailAsync(lost.Id)).Version).OkAsync();

        var entries = await database.EntriesAsync(lost.Id);
        entries.Select(e => (e.Kind, e.Actor)).ShouldBe([
            ("QuoteSent", asli.UserId), ("QuoteSent", asli.UserId), ("QuoteHandedOver", owner.UserId), ("QuoteLost", kerem.UserId),
        ]);
        entries.Select(e => e.Values).ShouldBe([
            new EventValues { Revision = 0, Amount = 395_000m },
            new EventValues { Revision = 1, Amount = 380_000m },
            new EventValues { FromUserId = asli.UserId, ToUserId = kerem.UserId },
            new EventValues { Revision = 1, Amount = 380_000m, Reason = LossReason.Competitor },
        ]);

        var abandoned = await owner.SentQuoteAsync(customer.Id, 120_000m);
        await owner.CloseAsync(abandoned.Id, "Abandoned", null, null, abandoned.Version).OkAsync();
        (await database.EntriesAsync(abandoned.Id)).Select(e => (e.Kind, e.Values)).ShouldBe([
            ("QuoteSent", new EventValues { Revision = 0, Amount = 120_000m }),
            ("QuoteAbandoned", new EventValues { Revision = 0, Amount = 120_000m }),
        ]);
    }

    [Fact]
    public async Task A_refused_action_leaves_no_entry()
    {
        await using var api = Api(database);
        var org = await CreateAsync(database, api, "Olay Ret", "owner:Owner", "asli:Sales", "deniz:Viewer");
        var owner = org["owner"];
        var (job, detail) = await CollectionTests.JobAsync(owner);
        var line = detail.Lines[0];
        var v = await owner.CollectAsync(job.Id, line.Id, detail.Version, "33333.33").ChangedAsync();
        var before = await database.EntriesAsync(job.Id);

        (await owner.CollectAsync(job.Id, detail.Lines[1].Id, v, "0").RefusalAsync()).Status.ShouldBe(HttpStatusCode.BadRequest);
        (await owner.CollectAsync(job.Id, line.Id, v, "1.00").RefusalAsync()).Code.ShouldBe("line_collected");
        (await owner.CompleteAsync(job.Id, v - 1).RefusalAsync()).Code.ShouldBe("state_changed");
        (await org["asli"].CollectAsync(job.Id, detail.Lines[1].Id, v, "1.00").RefusalAsync()).Status.ShouldBe(HttpStatusCode.Forbidden);
        (await org["deniz"].CancelJobAsync(job.Id, v).RefusalAsync()).Status.ShouldBe(HttpStatusCode.Forbidden);
        v = await owner.CancelJobAsync(job.Id, v).ChangedAsync();
        (await owner.CollectAsync(job.Id, detail.Lines[1].Id, v, "1.00").RefusalAsync()).Code.ShouldBe("job_cancelled");

        (await database.EntriesAsync(job.Id)).Count.ShouldBe(before.Count + 1);

        var customer = await owner.AddCustomerAsync("Vega");
        var quote = await org["asli"].OpenQuoteAsync(customer.Id);
        (await org["asli"].SendAsync(quote.Id, 5).StatusAsync()).ShouldBe(HttpStatusCode.Conflict);
        (await org["asli"].CloseAsync(quote.Id, "Lost", null, null, 0).StatusAsync()).ShouldBe(HttpStatusCode.BadRequest);
        using (var toViewer = await owner.Client.PutAsJsonAsync($"/api/quotes/{quote.Id}/responsible",
            new HandOverRequest(org["deniz"].UserId), Token))
        {
            toViewer.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        }

        (await database.EntriesAsync(quote.Id)).ShouldBeEmpty();
    }

    /// <summary>AC-4: the database refuses the entry, so the action is not applied — for every action of R1.</summary>
    [Fact]
    public async Task An_action_whose_entry_cannot_be_written_is_not_applied()
    {
        var log = new LogSwitch();
        await using var api = new TestApi(database, s =>
        {
            s.AddSingleton<TimeProvider>(QuoteTests.Clock(Instant));
            s.AddSingleton(log);
            s.AddScoped<IEventLog>(p => new SwitchedLog(p.GetRequiredService<AppDbContext>(), log));
        });
        var org = await CreateAsync(database, api, "Olay Bütün", "owner:Owner", "asli:Sales");
        var owner = org["owner"];
        var customer = await owner.AddCustomerAsync("Vega");
        var won = await owner.WonQuoteAsync(customer.Id);
        var (job, detail) = await CollectionTests.JobAsync(owner);
        var collected = detail.Lines[2];
        var v = await owner.CollectAsync(job.Id, collected.Id, detail.Version, "33333.34", "2026-12-21").ChangedAsync();
        var (open, openVersion) = await owner.SentQuoteAsync(customer.Id);
        var draft = await owner.OpenQuoteAsync(customer.Id);

        var actions = new (string Name, Func<Task<HttpResponseMessage>> Send)[]
        {
            ("open direct", () => owner.OpenDirectAsync(customer.Id, owner.UserId)),
            ("open from quote", () => owner.OpenFromQuoteAsync(won)),
            ("collect", () => owner.CollectAsync(job.Id, detail.Lines[0].Id, v, "100.00")),
            ("undo", () => owner.UndoAsync(job.Id, collected.Id, v)),
            ("complete", () => owner.CompleteAsync(job.Id, v)),
            ("cancel", () => owner.CancelJobAsync(job.Id, v)),
            ("send", () => owner.SendAsync(draft.Id, 0)),
            ("hand over", () => owner.Client.PutAsJsonAsync($"/api/quotes/{open}/responsible",
                new HandOverRequest(org["asli"].UserId), Token)),
            ("close", () => owner.CloseAsync(open, "Abandoned", null, null, openVersion)),
        };

        log.Broken = true;
        foreach (var (name, send) in actions)
        {
            var before = await database.JobSnapshotAsync(org.Id);
            using var response = await send();
            response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError, name);
            (await database.JobSnapshotAsync(org.Id)).ShouldBe(before, name);
            (await database.AdminQueryAsync("SELECT count(*)::text FROM event_entries WHERE tenant_id = $1 AND kind NOT IN "
                + "('JobOpened', 'LineCollected', 'QuoteSent', 'QuoteWon')", org.Id)).ShouldBe(["0"], name);
        }

        log.Broken = false;
        (await owner.CompleteAsync(job.Id, v).RefusalAsync()).Status.ShouldBe(HttpStatusCode.OK);
    }

    private static TestApi Api(DatabaseFixture database) =>
        new(database, s => s.AddSingleton<TimeProvider>(QuoteTests.Clock(Instant)));

    private static async Task HandOverAsync(PipelineMember owner, Guid quote, Guid to)
    {
        using var handed = await owner.Client.PutAsJsonAsync($"/api/quotes/{quote}/responsible", new HandOverRequest(to), Token);
        handed.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    private sealed class LogSwitch
    {
        public bool Broken { get; set; }
    }

    /// <summary>When broken, stages the entry with a kind the database's check refuses, in the action's own save.</summary>
    private sealed class SwitchedLog(AppDbContext db, LogSwitch state) : IEventLog
    {
        public void Record(EventEntry entry)
        {
            if (state.Broken)
            {
                typeof(EventEntry).GetProperty(nameof(EventEntry.Kind))!.SetValue(entry, (EventKind)999);
            }

            db.EventEntries.Add(entry);
        }
    }
}

/// <summary>Spec 0012: the entries of a job or quote, oldest first, read past every isolation layer.</summary>
internal static class EventLogRows
{
    public static async Task<List<(string Kind, Guid Actor, Guid? Line, EventValues Values)>> EntriesAsync(
        this DatabaseFixture database, Guid subject) =>
        [.. (await database.AdminQueryAsync(
            """
            SELECT kind || '|' || actor_user_id::text || '|' || coalesce(line_id::text, '') || '|' || "values"::text
            FROM event_entries WHERE job_id = $1 OR quote_id = $1 ORDER BY id
            """, subject))
            .Select(row => row.Split('|', 4))
            .Select(p => (p[0], Guid.Parse(p[1]), p[2].Length == 0 ? (Guid?)null : Guid.Parse(p[2]),
                JsonSerializer.Deserialize<EventValues>(p[3], EventValuesJson.Options)!))];
}
