using Microsoft.EntityFrameworkCore;
using SirketKarnesi.Application.Abstractions;
using SirketKarnesi.Domain.Tenancy;

namespace SirketKarnesi.Infrastructure.Persistence;

internal sealed class AppDbContext(DbContextOptions<AppDbContext> options, ITenantContext tenant)
    : DbContext(options)
{
    public DbSet<Organization> Organizations => Set<Organization>();

    public DbSet<User> Users => Set<User>();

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
            user.HasQueryFilter(u => u.TenantId == CurrentTenantId);
        });
    }

    internal const string OrganizationKey = "pk_organizations";
    internal const string UniqueEmailIndex = "ux_users_normalized_email";
}
