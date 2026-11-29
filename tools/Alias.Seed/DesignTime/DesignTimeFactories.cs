using Alias.Connect.Runtime.Persistence;
using Alias.Core.AspNetCore.Persistence;
using Alias.Crm.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Alias.Seed.DesignTime;

/// <summary>
/// Design-time factories for <c>dotnet ef migrations add</c> (no database connection is opened; the connection
/// string carries no credentials). Example:
/// <c>dotnet ef migrations add Name --project src/core/Alias.Core.AspNetCore --startup-project tools/Alias.Seed
/// --context CoreDbContext --output-dir Persistence/Migrations</c>.
/// </summary>
internal static class DesignTimeConnection
{
    public const string Value = "Host=localhost;Database=alias_design_time";
}

internal sealed class CoreDbContextDesignTimeFactory : IDesignTimeDbContextFactory<CoreDbContext>
{
    public CoreDbContext CreateDbContext(string[] args) =>
        new(CoreDbContext.Configure(new DbContextOptionsBuilder<CoreDbContext>(), DesignTimeConnection.Value).Options);
}

internal sealed class ConnectDbContextDesignTimeFactory : IDesignTimeDbContextFactory<ConnectDbContext>
{
    public ConnectDbContext CreateDbContext(string[] args) =>
        new(ConnectDbContext.Configure(new DbContextOptionsBuilder<ConnectDbContext>(), DesignTimeConnection.Value).Options);
}

internal sealed class CrmDbContextDesignTimeFactory : IDesignTimeDbContextFactory<CrmDbContext>
{
    public CrmDbContext CreateDbContext(string[] args) =>
        new(CrmDbContext.Configure(new DbContextOptionsBuilder<CrmDbContext>(), DesignTimeConnection.Value).Options);
}
