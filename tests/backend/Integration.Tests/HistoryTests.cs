using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using SirketKarnesi.Api;
using Xunit;
using static SirketKarnesi.Integration.Tests.PipelineWorld;

namespace SirketKarnesi.Integration.Tests;

/// <summary>Spec 0012, AC-1, AC-6, AC-9: the history as read — newest first, 50 at a time, times and names.</summary>
public sealed class HistoryTests(DatabaseFixture database)
{
    [Fact]
    public async Task The_history_lists_newest_first_with_the_values_and_names()
    {
        await using var api = Api("2026-12-27T09:00:00Z");
        var org = await CreateAsync(database, api, "Geçmiş Okuma", "owner:Owner", "mert:Finance");
        var (job, detail) = await CollectionTests.JobAsync(org["owner"]);
        await org["mert"].CollectAsync(job.Id, detail.Lines[0].Id, detail.Version, "10000.50", "2026-12-20", "Havale")
            .ChangedAsync();

        var history = await org["owner"].JobHistoryAsync(job.Id).HistoryAsync();

        history.HasMore.ShouldBeFalse();
        history.Entries.Select(e => (e.Kind, e.ActorName, e.At)).ShouldBe([
            ("LineCollected", "mert", "2026-12-27T12:00"), ("JobOpened", "owner", "2026-12-27T12:00"),
        ]);
        history.Entries[0].Values.ShouldSatisfyAllConditions(
            v => (v.LineYear, v.LineMonth, v.Amount, v.Collected, v.Rest).ShouldBe((2026, 10, 33_333.33m, 10_000.50m, 23_332.83m)),
            v => (v.Date, v.Note).ShouldBe(("2026-12-20", "Havale")));
        history.Entries[1].Values.ShouldSatisfyAllConditions(
            v => (v.Amount, v.Template, v.Installments, v.StartYear, v.StartMonth).ShouldBe((100_000m, "EqualInstallments", 3, 2026, 10)));
    }

    [Fact]
    public async Task Fifty_entries_fit_one_page_and_the_fifty_first_comes_on_the_next()
    {
        await using var api = Api("2026-12-27T09:00:00Z");
        var org = await CreateAsync(database, api, "Geçmiş Sayfa", "owner:Owner");
        var owner = org["owner"];
        var (job, detail) = await CollectionTests.JobAsync(owner);
        var line = detail.Lines[0].Id;
        var version = detail.Version;
        for (var entries = 1; entries < 50; entries++)
        {
            version = entries % 2 == 1
                ? await owner.CollectAsync(job.Id, line, version, "33333.33").ChangedAsync()
                : await owner.UndoAsync(job.Id, line, version).ChangedAsync();
        }

        var fifty = await owner.JobHistoryAsync(job.Id).HistoryAsync();
        (fifty.Entries.Count, fifty.HasMore).ShouldBe((50, false));

        await owner.UndoAsync(job.Id, line, version).ChangedAsync();
        var first = await owner.JobHistoryAsync(job.Id).HistoryAsync();
        (first.Entries.Count, first.HasMore).ShouldBe((50, true));
        first.Entries[0].Kind.ShouldBe("CollectionUndone");
        var next = await owner.JobHistoryAsync(job.Id, first.Entries[^1].Id).HistoryAsync();
        next.Entries.Select(e => e.Kind).ShouldBe(["JobOpened"]);
        next.HasMore.ShouldBeFalse();
        first.Entries.Select(e => e.Id).Concat(next.Entries.Select(e => e.Id)).Distinct().Count().ShouldBe(51);
    }

    [Fact]
    public async Task Times_show_in_the_organizations_zone()
    {
        // AC-9: 23:30 UTC on 31 January is 1 February 02:30 in Europe/Istanbul.
        await using var api = Api("2027-01-31T23:30:00Z");
        var org = await CreateAsync(database, api, "Geçmiş Saat", "owner:Owner");
        var customer = await org["owner"].AddCustomerAsync("Vega");
        var quote = await org["owner"].OpenQuoteAsync(customer.Id);
        await org["owner"].SendAsync(quote.Id, 0).OkAsync();

        (await org["owner"].QuoteHistoryAsync(quote.Id).HistoryAsync()).Entries.Single().At.ShouldBe("2027-02-01T02:30");
    }

    [Fact]
    public async Task The_kept_since_day_is_the_organizations_start_in_its_zone()
    {
        await using var api = Api("2026-12-27T09:00:00Z");
        var before = TimeProvider.System.GetUtcNow().AddSeconds(-1);
        var org = await CreateAsync(database, api, "Geçmiş Başlangıç", "owner:Owner");
        var after = TimeProvider.System.GetUtcNow().AddSeconds(1);
        var since = DateTimeOffset.Parse((await database.AdminQueryAsync(
            "SELECT to_char(event_log_since AT TIME ZONE 'UTC', 'YYYY-MM-DD\"T\"HH24:MI:SS.US\"Z\"') FROM organizations WHERE id = $1",
            org.Id)).Single(), System.Globalization.CultureInfo.InvariantCulture);
        since.ShouldBeInRange(before, after);

        await database.AdminQueryAsync("UPDATE organizations SET event_log_since = '2026-12-31T22:30:00Z' WHERE id = $1", org.Id);
        var customer = await org["owner"].AddCustomerAsync("Vega");
        var quote = await org["owner"].OpenQuoteAsync(customer.Id);
        var empty = await org["owner"].QuoteHistoryAsync(quote.Id).HistoryAsync();
        (empty.Since, empty.Entries.Count, empty.HasMore).ShouldBe(("2027-01-01", 0, false));

        // Organizations older than the EventLog start at the migration's time (G3).
        (await database.AdminQueryAsync(
            "SELECT column_default FROM information_schema.columns WHERE table_name = 'organizations' AND column_name = 'event_log_since'"))
            .ShouldBe(["now()"]);
    }

    [Fact]
    public async Task A_renamed_user_shows_with_the_new_name()
    {
        await using var api = Api("2026-12-27T09:00:00Z");
        var org = await CreateAsync(database, api, "Geçmiş Ad", "owner:Owner", "asli:Sales", "kerem:Sales");
        var customer = await org["owner"].AddCustomerAsync("Vega");
        var quote = await org["asli"].OpenQuoteAsync(customer.Id);
        using (var handed = await org["owner"].Client.PutAsJsonAsync($"/api/quotes/{quote.Id}/responsible",
            new HandOverRequest(org["kerem"].UserId), Token))
        {
            handed.EnsureSuccessStatusCode();
        }

        await database.AdminQueryAsync("UPDATE users SET name = 'Aslı Yılmaz' WHERE id = $1", org["asli"].UserId);
        await database.AdminQueryAsync("UPDATE users SET name = 'Ekin T.' WHERE id = $1", org["owner"].UserId);

        var entry = (await org["owner"].QuoteHistoryAsync(quote.Id).HistoryAsync()).Entries.Single();
        (entry.Kind, entry.ActorName, entry.Values.FromName, entry.Values.ToName)
            .ShouldBe(("QuoteHandedOver", "Ekin T.", "Aslı Yılmaz", "kerem"));
    }

    private TestApi Api(string instant) => new(database, s => s.AddSingleton<TimeProvider>(QuoteTests.Clock(instant)));
}
