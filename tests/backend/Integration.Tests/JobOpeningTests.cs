using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using SirketKarnesi.Api;
using Xunit;

namespace SirketKarnesi.Integration.Tests;

/// <summary>Spec 0007, AC-1, AC-3, AC-4, AC-6.</summary>
public sealed class JobOpeningTests(DatabaseFixture database)
{
    [Fact]
    public async Task Owner_opens_a_job_from_a_won_quote()
    {
        await using var api = new TestApi(database, s => s.AddSingleton<TimeProvider>(QuoteTests.Clock("2026-12-27T09:00:00Z")));
        var org = await PipelineWorld.CreateAsync(database, api, "İş Aç", "owner:Owner", "asli:Sales");
        var customer = await org["asli"].AddCustomerAsync("Vega Liman İşletmesi");
        var (quote, version) = await org["asli"].SentQuoteAsync(customer.Id, 1_200_000m);
        version = await org["asli"].ReviseAsync(quote, 1_100_000m, "R1", version).OkAsync();
        await org["asli"].CloseAsync(quote, "Won", null, null, version).OkAsync();

        var opened = await org["owner"].OpenFromQuoteAsync(quote, QuoteJobs.Equal5, "Liman Otomasyon Projesi", 2026, 9).CreatedAsync();

        opened.Number.ShouldBe("İŞ-0001");
        var job = await org["owner"].JobAsync(opened.Id);
        job.Job.ShouldSatisfyAllConditions(
            j => j.ContractAmount.ShouldBe(1_100_000m),
            j => j.CustomerId.ShouldBe(customer.Id),
            j => j.ResponsibleUserId.ShouldBe(org["asli"].UserId),
            j => j.Title.ShouldBe("Liman Otomasyon Projesi"),
            j => j.State.ShouldBe("Active"));
        job.Source.ShouldBe(new JobSourceResponse(quote, (await org["owner"].DetailAsync(quote)).Quote.Number, 1, 1_100_000m));
        job.Lines.Select(l => (l.Month, l.Amount)).ShouldBe([(9, 220_000m), (10, 220_000m), (11, 220_000m), (12, 220_000m), (1, 220_000m)]);
        var row = (await org["owner"].DetailAsync(quote)).Quote;
        (row.JobId, row.JobNumber).ShouldBe((opened.Id, "İŞ-0001"));
        (await org["owner"].ListAsync("?state=Won")).Rows.Single().JobNumber.ShouldBe("İŞ-0001");
    }

    [Fact]
    public async Task A_quote_gets_one_job_even_at_once()
    {
        await using var api = new TestApi(database);
        var org = await PipelineWorld.CreateAsync(database, api, "Tek İş", "owner:Owner");
        var customer = await org["owner"].AddCustomerAsync("Vega Lojistik");
        var quote = await org["owner"].WonQuoteAsync(customer.Id);

        var answers = await Task.WhenAll(Enumerable.Range(0, 2).Select(async _ =>
        {
            using var response = await org["owner"].OpenFromQuoteAsync(quote, JobActions.OneOff);
            return response.StatusCode;
        }));
        answers.Order().ShouldBe([HttpStatusCode.Created, HttpStatusCode.Conflict]);

        var before = await database.JobSnapshotAsync(org.Id);
        (await org["owner"].OpenFromQuoteAsync(quote, JobActions.OneOff).StatusAsync()).ShouldBe(HttpStatusCode.Conflict);
        (await database.JobSnapshotAsync(org.Id)).ShouldBe(before);
        (await org["owner"].JobsAsync()).TotalRows.ShouldBe(1);
    }

    [Fact]
    public async Task Only_a_won_quote_opens_a_job()
    {
        await using var api = new TestApi(database);
        var org = await PipelineWorld.CreateAsync(database, api, "Durum", "owner:Owner");
        var customer = await org["owner"].AddCustomerAsync("Vega Lojistik");
        var draft = (await org["owner"].OpenQuoteAsync(customer.Id)).Id;
        var (sent, _) = await org["owner"].SentQuoteAsync(customer.Id);
        var (revising, v) = await org["owner"].SentQuoteAsync(customer.Id);
        await org["owner"].ReviseAsync(revising, 1_000m, null, v).OkAsync();
        var (lost, lv) = await org["owner"].SentQuoteAsync(customer.Id);
        await org["owner"].CloseAsync(lost, "Lost", "Price", null, lv).OkAsync();
        var (abandoned, av) = await org["owner"].SentQuoteAsync(customer.Id);
        await org["owner"].CloseAsync(abandoned, "Abandoned", null, null, av).OkAsync();
        var before = await database.JobSnapshotAsync(org.Id);

        foreach (var quote in new[] { draft, sent, revising, lost, abandoned })
        {
            (await org["owner"].OpenFromQuoteAsync(quote, JobActions.OneOff).StatusAsync()).ShouldBe(HttpStatusCode.BadRequest);
        }

        (await database.JobSnapshotAsync(org.Id)).ShouldBe(before);
    }

    [Fact]
    public async Task A_job_without_a_quote_checks_its_fields()
    {
        await using var api = new TestApi(database);
        var org = await PipelineWorld.CreateAsync(database, api, "Teklifsiz", "owner:Owner", "asli:Sales", "murat:Finance");
        var customer = await org["owner"].AddCustomerAsync("Kuzey Enerji");
        var owner = org["owner"];
        var before = await database.JobSnapshotAsync(org.Id);

        foreach (var amount in new[] { 0m, 0.5m, 1_000_000_000_000m })
        {
            (await owner.OpenDirectAsync(customer.Id, owner.UserId, amount).StatusAsync()).ShouldBe(HttpStatusCode.BadRequest, $"{amount}");
        }

        (await owner.OpenDirectAsync(customer.Id, owner.UserId, title: "").StatusAsync()).ShouldBe(HttpStatusCode.BadRequest);
        (await owner.OpenDirectAsync(customer.Id, owner.UserId, title: new string('a', 201)).StatusAsync()).ShouldBe(HttpStatusCode.BadRequest);
        (await owner.OpenDirectAsync(customer.Id, org["murat"].UserId).StatusAsync()).ShouldBe(HttpStatusCode.BadRequest, "Finance as responsible");
        (await owner.OpenDirectAsync(Guid.CreateVersion7(), owner.UserId).StatusAsync()).ShouldBe(HttpStatusCode.NotFound);
        (await database.JobSnapshotAsync(org.Id)).ShouldBe(before);

        await owner.OpenDirectAsync(customer.Id, owner.UserId, 1m).CreatedAsync();
        await owner.OpenDirectAsync(customer.Id, org["asli"].UserId, 999_999_999_999m, title: new string('a', 200)).CreatedAsync();
        (await owner.JobsAsync()).Rows.Select(r => r.ResponsibleName).ShouldContain(n => n.Length > 0);
    }

    [Fact]
    public async Task The_start_month_window_follows_the_organization_time_zone()
    {
        // 21:30 UTC on 31 December 2026 is already January 2027 in Istanbul, still December in New York.
        await using var api = new TestApi(database, s => s.AddSingleton<TimeProvider>(QuoteTests.Clock("2026-12-31T21:30:00Z")));
        var istanbul = await PipelineWorld.CreateInZoneAsync(database, api, "Pencere İstanbul", "Europe/Istanbul", "owner:Owner");
        var newYork = await PipelineWorld.CreateInZoneAsync(database, api, "Pencere New York", "America/New_York", "owner:Owner");

        async Task<HttpStatusCode> StartDecember2025(PipelineOrg org)
        {
            var customer = await org["owner"].AddCustomerAsync("Kuzey Enerji");
            return await org["owner"].OpenDirectAsync(customer.Id, org["owner"].UserId, 100_000m, JobActions.OneOff,
                startYear: 2025, startMonth: 12).StatusAsync();
        }

        (await StartDecember2025(istanbul)).ShouldBe(HttpStatusCode.BadRequest, "13 months back from January 2027");
        (await StartDecember2025(newYork)).ShouldBe(HttpStatusCode.Created, "12 months back from December 2026");
    }

    [Fact]
    public async Task Templates_make_the_lines_they_promise()
    {
        await using var api = new TestApi(database, s => s.AddSingleton<TimeProvider>(QuoteTests.Clock("2026-12-27T09:00:00Z")));
        var org = await PipelineWorld.CreateAsync(database, api, "Şablon", "owner:Owner");
        var customer = await org["owner"].AddCustomerAsync("Kuzey Enerji");
        var owner = org["owner"];

        var equal = await owner.JobAsync((await owner.OpenDirectAsync(customer.Id, owner.UserId, 100_000m, JobActions.Equal(3), startYear: 2027, startMonth: 1).CreatedAsync()).Id);
        equal.Lines.Select(l => l.Amount).ShouldBe([33_333.33m, 33_333.33m, 33_333.34m]);
        equal.Lines.Sum(l => l.Amount).ShouldBe(equal.Job.ContractAmount);

        var monthly = await owner.JobAsync((await owner.OpenDirectAsync(customer.Id, owner.UserId, 0m, JobActions.Monthly(25_000m, 2027, 6), startYear: 2027, startMonth: 1).CreatedAsync()).Id);
        (monthly.Job.ContractAmount, monthly.Lines.Count, monthly.Template, monthly.EndMonth).ShouldBe((150_000m, 6, "MonthlyRecurring", (int?)6));

        var oneOff = await owner.JobAsync((await owner.OpenDirectAsync(customer.Id, owner.UserId, 250_000m, JobActions.OneOff).CreatedAsync()).Id);
        oneOff.Lines.Single().Amount.ShouldBe(250_000m);

        foreach (var (template, year, month) in new[]
        {
            (JobActions.Equal(1), 2027, 1), (JobActions.Equal(61), 2027, 1), (JobActions.Monthly(25_000m, 2026, 12), 2027, 1),
            (JobActions.Monthly(25_000m, 2032, 1), 2027, 1), (JobActions.OneOff, 2025, 11), (JobActions.OneOff, 2029, 1),
            (new TemplateRequest("Weekly", null, null, null, null), 2027, 1), (new TemplateRequest("1", null, null, null, null), 2027, 1),
        })
        {
            (await owner.OpenDirectAsync(customer.Id, owner.UserId, 100_000m, template, startYear: year, startMonth: month).StatusAsync())
                .ShouldBe(HttpStatusCode.BadRequest, $"{template} {year}-{month}");
        }

        await owner.OpenDirectAsync(customer.Id, owner.UserId, 100_000m, JobActions.OneOff, startYear: 2025, startMonth: 12).CreatedAsync();
        await owner.OpenDirectAsync(customer.Id, owner.UserId, 100_000m, JobActions.OneOff, startYear: 2028, startMonth: 12).CreatedAsync();

        var quote = await owner.WonQuoteAsync(customer.Id);
        (await owner.OpenFromQuoteAsync(quote, JobActions.Monthly(25_000m, 2027, 6)).StatusAsync()).ShouldBe(HttpStatusCode.BadRequest,
            "monthly recurring is for jobs without a quote");
    }
}

internal static class QuoteJobs
{
    public static readonly TemplateRequest Equal5 = JobActions.Equal(5);
}
