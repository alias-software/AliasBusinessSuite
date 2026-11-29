using Alias.Connect.Runtime.Persistence;
using Alias.Core.AspNetCore.Persistence;
using Alias.Core.AspNetCore.Persistence.Database;
using Alias.Crm.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Alias.Crm.Host.Database;

/// <summary>The CRM product database: its modules in migration order (Core, Connect, CRM — ADR-0002).</summary>
public static class CrmDatabase
{
    public static IReadOnlyList<MigrationModule> Modules { get; } =
    [
        new("core", cs => new CoreDbContext(CoreDbContext.Configure(new DbContextOptionsBuilder<CoreDbContext>(), cs).Options)),
        new("connect", cs => new ConnectDbContext(ConnectDbContext.Configure(new DbContextOptionsBuilder<ConnectDbContext>(), cs).Options)),
        new("crm", cs => new CrmDbContext(CrmDbContext.Configure(new DbContextOptionsBuilder<CrmDbContext>(), cs).Options)),
    ];
}
