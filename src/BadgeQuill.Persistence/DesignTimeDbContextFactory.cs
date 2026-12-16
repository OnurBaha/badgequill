using BadgeQuill.Core.Abstractions;
using BadgeQuill.Core.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace BadgeQuill.Persistence;

/// <summary>
/// Allows `dotnet ef migrations add` to construct ApplicationDbContext deterministically
/// without requiring live HTTP services or secrets at design time.
/// </summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<ApplicationDbContext>
{
    public ApplicationDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("BADGEQUILL_DESIGN_CONNECTION")
            ?? "Host=localhost;Port=5432;Database=badgequill_dev;Username=badgequill_admin;Password=ChangeMe_LocalDev_Pg16!";

        var optionsBuilder = new DbContextOptionsBuilder<ApplicationDbContext>();
        optionsBuilder.UseNpgsql(
            connectionString,
            npgsql => npgsql.MigrationsAssembly(typeof(ApplicationDbContext).Assembly.FullName));

        return new ApplicationDbContext(
            optionsBuilder.Options,
            new DesignTimeTenantContext(),
            new DesignTimeDateTimeProvider());
    }

    private sealed class DesignTimeTenantContext : ITenantContext
    {
        public Guid? OrganizationId => null;
        public Guid? UserId => null;
        public string? Role => "PlatformAdmin";
        public bool IsPlatformAdmin => true;
        public bool IsAuthenticated => false;
    }

    private sealed class DesignTimeDateTimeProvider : IDateTimeProvider
    {
        public DateTime UtcNow => DateTime.UtcNow;
        public DateTime UtcNowMicrosecondPrecision => DateTimePrecision.TruncateToMicroseconds(DateTime.UtcNow);
    }
}
