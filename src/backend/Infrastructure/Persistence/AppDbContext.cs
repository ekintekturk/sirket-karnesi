using Microsoft.EntityFrameworkCore;
using SirketKarnesi.Application.Abstractions;
using SirketKarnesi.Domain.History;
using SirketKarnesi.Domain.Identity;
using SirketKarnesi.Domain.Jobs;
using SirketKarnesi.Domain.QuotePipeline;
using SirketKarnesi.Domain.Tenancy;

namespace SirketKarnesi.Infrastructure.Persistence;

internal sealed class AppDbContext(DbContextOptions<AppDbContext> options, ITenantContext tenant)
    : DbContext(options)
{
    public DbSet<Organization> Organizations => Set<Organization>();

    public DbSet<User> Users => Set<User>();

    public DbSet<SignInSession> SignInSessions => Set<SignInSession>();

    public DbSet<Customer> Customers => Set<Customer>();

    public DbSet<Quote> Quotes => Set<Quote>();

    public DbSet<QuoteRevision> QuoteRevisions => Set<QuoteRevision>();

    public DbSet<Job> Jobs => Set<Job>();

    public DbSet<RevenueLine> RevenueLines => Set<RevenueLine>();

    public DbSet<EventEntry> EventEntries => Set<EventEntry>();

    /// <summary>Null matches nothing; TenantGuardInterceptor throws before such a query is sent.</summary>
    private Guid? CurrentTenantId => tenant.TenantId;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Organization>(organization =>
        {
            organization.ToTable("organizations");
            organization.HasKey(o => o.Id).HasName(OrganizationKey);
            organization.Property(o => o.Id).ValueGeneratedNever();
            organization.Property(o => o.Name).HasMaxLength(Organization.NameMaxLength);
            organization.Property(o => o.TimeZone).HasMaxLength(Organization.TimeZoneMaxLength);
            organization.Property(o => o.EventLogSince).HasDefaultValueSql("now()").ValueGeneratedNever();
            organization.HasQueryFilter(o => o.Id == CurrentTenantId);
        });

        modelBuilder.Entity<User>(user =>
        {
            user.ToTable("users", table => table.HasCheckConstraint(
                "ck_users_role", "role IN ('Owner', 'Sales', 'Finance', 'Viewer')"));
            user.HasKey(u => u.Id);
            user.Property(u => u.Id).ValueGeneratedNever();
            user.Property(u => u.Name).HasMaxLength(User.NameMaxLength);
            user.Property(u => u.Email).HasMaxLength(User.EmailMaxLength);
            user.Property(u => u.NormalizedEmail).HasMaxLength(User.EmailMaxLength);
            user.Property(u => u.Role).HasConversion<string>().HasMaxLength(20);
            user.HasIndex(u => u.NormalizedEmail).IsUnique().HasDatabaseName(UniqueEmailIndex);
            user.HasIndex(u => u.TenantId);
            user.HasOne<Organization>().WithMany().HasForeignKey(u => u.TenantId)
                .OnDelete(DeleteBehavior.Restrict);
            user.Property(u => u.PasswordHash).HasMaxLength(PasswordHashMaxLength);
            user.HasQueryFilter(u => u.TenantId == CurrentTenantId);

            // A row of a tenant points at a user of the same tenant only (spec 0005, ADR on composite keys).
            user.HasAlternateKey(u => new { u.TenantId, u.Id }).HasName("ak_users_tenant_id_id");
        });

        modelBuilder.Entity<SignInSession>(session =>
        {
            session.ToTable("sign_in_sessions");
            session.HasKey(s => s.Id);
            session.Property(s => s.Id).ValueGeneratedNever();
            session.Property(s => s.CredentialHash).HasMaxLength(32);
            session.HasIndex(s => s.CredentialHash).IsUnique();
            session.HasIndex(s => s.FamilyId);
            session.HasIndex(s => s.TenantId);
            session.HasOne<User>().WithMany().HasForeignKey(s => s.UserId).OnDelete(DeleteBehavior.Restrict);
            session.HasOne<Organization>().WithMany().HasForeignKey(s => s.TenantId)
                .OnDelete(DeleteBehavior.Restrict);
            session.HasQueryFilter(s => s.TenantId == CurrentTenantId);
        });

        ConfigureQuotePipeline(modelBuilder);
        ConfigureEventLog(modelBuilder);
    }

    /// <summary>
    /// Spec 0012: the EventLog. Append-only — the application role may only read and insert (R4); every
    /// reference carries the tenant (ADR 0003); exactly one job or quote, a line only with its job.
    /// </summary>
    private void ConfigureEventLog(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<EventEntry>(entry =>
        {
            entry.ToTable("event_entries", table =>
            {
                table.HasCheckConstraint(EventKindCheck, "kind IN ("
                    + string.Join(", ", Enum.GetNames<EventKind>().Select(n => $"'{n}'")) + ")");
                table.HasCheckConstraint("ck_event_entries_subject",
                    "(job_id IS NULL) <> (quote_id IS NULL) AND (line_id IS NULL OR job_id IS NOT NULL)");
                table.HasCheckConstraint("ck_event_entries_values", "jsonb_typeof(\"values\") = 'object'");
            });
            entry.HasKey(e => e.Id);
            entry.Property(e => e.Id).ValueGeneratedNever();
            entry.Property(e => e.Kind).HasConversion<string>().HasMaxLength(30);
            entry.Property(e => e.Values).HasColumnType("jsonb").HasConversion(EventValuesJson.Converter, EventValuesJson.Comparer);
            entry.HasIndex(e => new { e.TenantId, e.JobId, e.Id }).IsDescending(false, false, true)
                .HasFilter("job_id IS NOT NULL").HasDatabaseName("ix_event_entries_tenant_id_job_id_id");
            entry.HasIndex(e => new { e.TenantId, e.QuoteId, e.Id }).IsDescending(false, false, true)
                .HasFilter("quote_id IS NOT NULL").HasDatabaseName("ix_event_entries_tenant_id_quote_id_id");
            entry.HasOne<Organization>().WithMany().HasForeignKey(e => e.TenantId).OnDelete(DeleteBehavior.Restrict);
            entry.HasOne<User>().WithMany()
                .HasForeignKey(e => new { e.TenantId, e.ActorUserId })
                .HasPrincipalKey(u => new { u.TenantId, u.Id })
                .HasConstraintName("fk_event_entries_users_actor")
                .OnDelete(DeleteBehavior.Restrict);
            entry.HasOne<Job>().WithMany()
                .HasForeignKey(e => new { e.TenantId, e.JobId })
                .HasPrincipalKey(j => new { j.TenantId, j.Id })
                .HasConstraintName("fk_event_entries_jobs")
                .OnDelete(DeleteBehavior.Restrict);
            entry.HasOne<Quote>().WithMany()
                .HasForeignKey(e => new { e.TenantId, e.QuoteId })
                .HasPrincipalKey(q => new { q.TenantId, q.Id })
                .HasConstraintName("fk_event_entries_quotes")
                .OnDelete(DeleteBehavior.Restrict);
            entry.HasOne<RevenueLine>().WithMany()
                .HasForeignKey(e => new { e.TenantId, e.LineId })
                .HasPrincipalKey(l => new { l.TenantId, l.Id })
                .HasConstraintName("fk_event_entries_revenue_lines")
                .OnDelete(DeleteBehavior.Restrict);
            entry.HasQueryFilter(e => e.TenantId == CurrentTenantId);
        });
    }

    /// <summary>
    /// Spec 0005. Row-level security does not apply to foreign key checks, so every reference between
    /// tenant rows goes through a (tenant_id, id) key: the database refuses a row that points at
    /// another tenant's row, whatever id it carries.
    /// </summary>
    private void ConfigureQuotePipeline(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Customer>(customer =>
        {
            customer.ToTable("customers");
            customer.HasKey(c => c.Id);
            customer.Property(c => c.Id).ValueGeneratedNever();
            customer.HasAlternateKey(c => new { c.TenantId, c.Id }).HasName("ak_customers_tenant_id_id");
            customer.Property(c => c.Name).HasMaxLength(Customer.NameMaxLength);
            customer.Property(c => c.NormalizedName).HasMaxLength(Customer.NameMaxLength);
            customer.Property(c => c.Contact).HasMaxLength(Customer.ContactMaxLength);
            customer.Property(c => c.Tags);
            customer.HasIndex(c => new { c.TenantId, c.NormalizedName }).IsUnique().HasDatabaseName(UniqueCustomerNameIndex);
            customer.HasOne<Organization>().WithMany().HasForeignKey(c => c.TenantId).OnDelete(DeleteBehavior.Restrict);
            customer.HasQueryFilter(c => c.TenantId == CurrentTenantId);
        });

        modelBuilder.Entity<Quote>(quote =>
        {
            quote.ToTable("quotes", table =>
            {
                table.HasCheckConstraint(
                    "ck_quotes_state", "state IN ('Draft', 'Sent', 'Revising', 'Won', 'Lost', 'Abandoned')");
                table.HasCheckConstraint(
                    "ck_quotes_loss_reason", "(state = 'Lost') = (loss_reason IS NOT NULL)");
                table.HasCheckConstraint(
                    "ck_quotes_closing", "(state IN ('Won', 'Lost', 'Abandoned')) = "
                        + "(closed_on IS NOT NULL AND closed_at IS NOT NULL AND closed_by_user_id IS NOT NULL) "
                        + "AND (state IN ('Won', 'Lost', 'Abandoned') OR (closed_on IS NULL AND closed_at IS NULL "
                        + "AND closed_by_user_id IS NULL AND outcome_note IS NULL))");
                table.HasCheckConstraint(
                    "ck_quotes_loss_reason_value", "loss_reason IN ('Price', 'Competitor', 'Timing', 'Other')");
            });
            quote.HasKey(q => q.Id);
            quote.Property(q => q.Id).ValueGeneratedNever();
            quote.HasAlternateKey(q => new { q.TenantId, q.Id }).HasName("ak_quotes_tenant_id_id");
            quote.Property(q => q.Number).HasMaxLength(20);
            quote.Property(q => q.Title).HasMaxLength(Quote.TitleMaxLength);
            quote.Property(q => q.State).HasConversion<string>().HasMaxLength(20);
            quote.Property(q => q.Amount).HasPrecision(18, 2);
            quote.Property(q => q.LossReason).HasConversion<string>().HasMaxLength(20);
            quote.Property(q => q.OutcomeNote).HasMaxLength(Quote.OutcomeNoteMaxLength);
            quote.HasIndex(q => new { q.TenantId, q.Number }).IsUnique().HasDatabaseName("ux_quotes_tenant_id_number");
            quote.HasIndex(q => new { q.TenantId, q.State, q.OpenedOn });
            quote.HasOne<Organization>().WithMany().HasForeignKey(q => q.TenantId).OnDelete(DeleteBehavior.Restrict);
            quote.HasOne<Customer>().WithMany()
                .HasForeignKey(q => new { q.TenantId, q.CustomerId })
                .HasPrincipalKey(c => new { c.TenantId, c.Id })
                .HasConstraintName(QuoteCustomerKey)
                .OnDelete(DeleteBehavior.Restrict);
            quote.HasOne<User>().WithMany()
                .HasForeignKey(q => new { q.TenantId, q.ResponsibleUserId })
                .HasPrincipalKey(u => new { u.TenantId, u.Id })
                .HasConstraintName(QuoteResponsibleKey)
                .OnDelete(DeleteBehavior.Restrict);
            quote.HasOne<User>().WithMany()
                .HasForeignKey(q => new { q.TenantId, q.CreatedByUserId })
                .HasPrincipalKey(u => new { u.TenantId, u.Id })
                .HasConstraintName("fk_quotes_users_created_by")
                .OnDelete(DeleteBehavior.Restrict);
            quote.HasOne<User>().WithMany()
                .HasForeignKey(q => new { q.TenantId, q.ClosedByUserId })
                .HasPrincipalKey(u => new { u.TenantId, u.Id })
                .HasConstraintName("fk_quotes_users_closed_by")
                .OnDelete(DeleteBehavior.Restrict);
            quote.HasIndex(q => new { q.TenantId, q.ClosedOn });
            quote.HasQueryFilter(q => q.TenantId == CurrentTenantId);
        });

        modelBuilder.Entity<QuoteRevision>(revision =>
        {
            revision.ToTable("quote_revisions");
            revision.HasKey(r => r.Id);
            revision.Property(r => r.Id).ValueGeneratedNever();
            revision.Property(r => r.Amount).HasPrecision(18, 2);
            revision.Property(r => r.ScopeNote).HasMaxLength(QuoteRevision.ScopeNoteMaxLength);
            revision.HasIndex(r => new { r.TenantId, r.QuoteId, r.RevisionNo }).IsUnique()
                .HasDatabaseName("ux_quote_revisions_tenant_id_quote_id_revision_no");
            revision.HasOne<Organization>().WithMany().HasForeignKey(r => r.TenantId).OnDelete(DeleteBehavior.Restrict);
            revision.HasOne<Quote>().WithMany()
                .HasForeignKey(r => new { r.TenantId, r.QuoteId })
                .HasPrincipalKey(q => new { q.TenantId, q.Id })
                .HasConstraintName("fk_quote_revisions_quotes")
                .OnDelete(DeleteBehavior.Restrict);
            revision.HasOne<User>().WithMany()
                .HasForeignKey(r => new { r.TenantId, r.CreatedByUserId })
                .HasPrincipalKey(u => new { u.TenantId, u.Id })
                .HasConstraintName("fk_quote_revisions_users_created_by")
                .OnDelete(DeleteBehavior.Restrict);
            revision.HasQueryFilter(r => r.TenantId == CurrentTenantId);
        });

        // Spec 0007: a job and its revenue lines; every reference carries the tenant (ADR 0003).
        modelBuilder.Entity<Job>(job =>
        {
            job.ToTable("jobs", table =>
            {
                table.HasCheckConstraint("ck_jobs_state", "state IN ('Active', 'Completed', 'Cancelled')");
                table.HasCheckConstraint("ck_jobs_version", "version >= 0");
                table.HasCheckConstraint("ck_jobs_template", "template IN ('OneOff', 'EqualInstallments', 'MonthlyRecurring')");
                table.HasCheckConstraint("ck_jobs_contract_amount", "contract_amount > 0 AND contract_amount <= 999999999999 "
                    + "AND contract_amount = trunc(contract_amount)");
                table.HasCheckConstraint("ck_jobs_start_month", "start_month BETWEEN 1 AND 12");
                table.HasCheckConstraint("ck_jobs_number", "number = 'JOB-' || lpad(sequence::text, greatest(4, length(sequence::text)), '0')");
                table.HasCheckConstraint("ck_jobs_template_fields",
                    "(template = 'EqualInstallments') = (installments IS NOT NULL) "
                    + "AND (template = 'MonthlyRecurring') = (monthly_amount IS NOT NULL AND end_year IS NOT NULL AND end_month IS NOT NULL) "
                    + "AND (template = 'MonthlyRecurring' OR (end_year IS NULL AND end_month IS NULL))");
            });
            job.HasKey(j => j.Id);
            job.Property(j => j.Id).ValueGeneratedNever();
            job.HasAlternateKey(j => new { j.TenantId, j.Id }).HasName("ak_jobs_tenant_id_id");
            job.Property(j => j.Number).HasMaxLength(20);
            job.Property(j => j.Title).HasMaxLength(Job.TitleMaxLength);
            job.Property(j => j.State).HasConversion<string>().HasMaxLength(20);
            job.Property(j => j.Template).HasConversion<string>().HasMaxLength(20);
            job.Property(j => j.ContractAmount).HasPrecision(18, 2);
            job.Property(j => j.MonthlyAmount).HasPrecision(18, 2);
            job.Ignore(j => j.Start);
            job.HasIndex(j => new { j.TenantId, j.Number }).IsUnique().HasDatabaseName("ux_jobs_tenant_id_number");
            job.HasIndex(j => new { j.TenantId, j.QuoteId }).IsUnique().HasFilter("quote_id IS NOT NULL")
                .HasDatabaseName(UniqueJobQuoteIndex);
            job.HasOne<Organization>().WithMany().HasForeignKey(j => j.TenantId).OnDelete(DeleteBehavior.Restrict);
            job.HasOne<Customer>().WithMany()
                .HasForeignKey(j => new { j.TenantId, j.CustomerId })
                .HasPrincipalKey(c => new { c.TenantId, c.Id })
                .HasConstraintName(JobCustomerKey)
                .OnDelete(DeleteBehavior.Restrict);
            job.HasOne<Quote>().WithMany()
                .HasForeignKey(j => new { j.TenantId, j.QuoteId })
                .HasPrincipalKey(q => new { q.TenantId, q.Id })
                .HasConstraintName(JobQuoteKey)
                .OnDelete(DeleteBehavior.Restrict);
            job.HasOne<User>().WithMany()
                .HasForeignKey(j => new { j.TenantId, j.ResponsibleUserId })
                .HasPrincipalKey(u => new { u.TenantId, u.Id })
                .HasConstraintName(JobResponsibleKey)
                .OnDelete(DeleteBehavior.Restrict);
            job.HasOne<User>().WithMany()
                .HasForeignKey(j => new { j.TenantId, j.CreatedByUserId })
                .HasPrincipalKey(u => new { u.TenantId, u.Id })
                .HasConstraintName("fk_jobs_users_created_by")
                .OnDelete(DeleteBehavior.Restrict);
            job.HasQueryFilter(j => j.TenantId == CurrentTenantId);
        });

        modelBuilder.Entity<RevenueLine>(line =>
        {
            line.ToTable("revenue_lines", table =>
            {
                table.HasCheckConstraint("ck_revenue_lines_state", "state IN ('Pending', 'Collected', 'Cancelled')");
                // Spec 0008: a date exactly when collected, a note only then (R1, R4).
                table.HasCheckConstraint("ck_revenue_lines_collection",
                    "(state = 'Collected') = (collected_on IS NOT NULL) AND (note IS NULL OR state = 'Collected')");
                table.HasCheckConstraint("ck_revenue_lines_amount", "amount > 0");
                table.HasCheckConstraint("ck_revenue_lines_month", "month_number BETWEEN 1 AND 12");
            });
            line.HasKey(l => l.Id);
            line.Property(l => l.Id).ValueGeneratedNever();
            line.HasAlternateKey(l => new { l.TenantId, l.Id }).HasName("ak_revenue_lines_tenant_id_id");
            line.Property(l => l.Amount).HasPrecision(18, 2);
            line.Property(l => l.State).HasConversion<string>().HasMaxLength(20);
            line.Property(l => l.Note).HasMaxLength(RevenueLine.NoteMaxLength);
            line.Ignore(l => l.Month);
            line.HasIndex(l => new { l.TenantId, l.JobId, l.Year, l.MonthNumber });
            line.HasOne<Organization>().WithMany().HasForeignKey(l => l.TenantId).OnDelete(DeleteBehavior.Restrict);
            line.HasOne<Job>().WithMany()
                .HasForeignKey(l => new { l.TenantId, l.JobId })
                .HasPrincipalKey(j => new { j.TenantId, j.Id })
                .HasConstraintName("fk_revenue_lines_jobs")
                .OnDelete(DeleteBehavior.Restrict);
            line.HasQueryFilter(l => l.TenantId == CurrentTenantId);
        });
    }

    internal const int PasswordHashMaxLength = 200;
    internal const string OrganizationKey = "pk_organizations";
    internal const string UniqueEmailIndex = "ux_users_normalized_email";
    internal const string UniqueCustomerNameIndex = "ux_customers_tenant_id_normalized_name";
    internal const string QuoteCustomerKey = "fk_quotes_customers";
    internal const string QuoteResponsibleKey = "fk_quotes_users_responsible";
    internal const string UniqueJobQuoteIndex = "ux_jobs_tenant_id_quote_id";
    internal const string JobCustomerKey = "fk_jobs_customers";
    internal const string JobQuoteKey = "fk_jobs_quotes";
    internal const string JobResponsibleKey = "fk_jobs_users_responsible";
    internal const string EventKindCheck = "ck_event_entries_kind";
}
