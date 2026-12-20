using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using SirketKarnesi.Application.Abstractions;

namespace SirketKarnesi.Infrastructure.Persistence;

/// <summary>Applies migrations as the table owner. Used by the Cli and the tests, never by a web host.</summary>
public static class Migrator
{
    public static async Task MigrateAsync(string connectionString, CancellationToken cancellationToken)
    {
        await using var db = CreateContext(connectionString);
        await db.Database.MigrateAsync(cancellationToken);
    }

    private static AppDbContext CreateContext(string connectionString) =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(connectionString)
            .UseSnakeCaseNamingConvention()
            .Options,
            new TenantContext());

    /// <summary>For `dotnet ef migrations add`; it never connects.</summary>
    internal sealed class DesignTimeFactory : IDesignTimeDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext(string[] args) => CreateContext("Host=design-time");
    }
}
