namespace Alias.Core.Domain;

/// <summary>
/// Request unit of work (T04 brief item 2): begin, commit or roll back one transaction on the request's shared database
/// connection, so that the Core, CRM and Connect contexts and the audit writer of one request write atomically.
/// T04 interface added test-first by QA (no behaviour, not registered yet); the backend implements and registers it and
/// may move it (a contract change agreed with QA, see the integration tests' <c>AuditContract</c>).
/// </summary>
public interface IUnitOfWork
{
    Task BeginAsync(CancellationToken cancellationToken);

    Task CommitAsync(CancellationToken cancellationToken);

    Task RollbackAsync(CancellationToken cancellationToken);
}
