using Microsoft.EntityFrameworkCore;
using SirketKarnesi.Application.Abstractions;
using SirketKarnesi.Domain.Identity;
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
    }

    internal const int PasswordHashMaxLength = 200;
    internal const string OrganizationKey = "pk_organizations";
    internal const string UniqueEmailIndex = "ux_users_normalized_email";
    internal const string UniqueCustomerNameIndex = "ux_customers_tenant_id_normalized_name";
    internal const string QuoteCustomerKey = "fk_quotes_customers";
    internal const string QuoteResponsibleKey = "fk_quotes_users_responsible";
}
