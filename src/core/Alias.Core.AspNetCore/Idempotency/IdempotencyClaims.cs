using Alias.Core.AspNetCore.Persistence;
using Alias.Core.AspNetCore.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Alias.Core.AspNetCore.Idempotency;

/// <summary>Who uses a key, where and for what (ADR-0008): the same key in another scope is another record.</summary>
internal sealed record IdempotencyScope(Guid CompanyId, Guid PrincipalId, string Operation, string Key);

/// <summary>Either the caller owns the key (<see cref="Record"/>), or the request is already answered (<see cref="Answer"/>).</summary>
internal sealed record IdempotencyClaim(IdempotencyRecord? Record, IResult? Answer);

/// <summary>
/// Claims idempotency keys in the open unit of work. The unique index on (company, principal, operation, key) decides
/// between concurrent duplicates: the first INSERT wins, and the others wait for its transaction, at most
/// <see cref="IdempotencyOptions.LockTimeout"/>.
/// </summary>
internal sealed class IdempotencyClaims
{
    /// <summary>Life of a stored response (ADR-0008).</summary>
    public static readonly TimeSpan TimeToLive = TimeSpan.FromHours(24);

    /// <summary>Seconds a duplicate in flight is told to wait.</summary>
    private const string RetryAfterSeconds = "1";

    /// <summary>
    /// Each retry means another request changed the record between our read and our write, so a second pass normally sees
    /// its committed result.
    /// </summary>
    private const int MaxAttempts = 3;

    private readonly RequestUnitOfWork _unitOfWork;
    private readonly CoreDbContext _db;
    private readonly TimeProvider _time;
    private readonly IdempotencyOptions _options;

    public IdempotencyClaims(RequestUnitOfWork unitOfWork, CoreDbContext db, TimeProvider time, IOptions<IdempotencyOptions> options)
    {
        _unitOfWork = unitOfWork;
        _db = db;
        _time = time;
        _options = options.Value;
    }

    /// <summary>
    /// Claims the key, or answers from the committed record: same fingerprint → its response, another one → 422. An expired
    /// record is deleted and the key claimed anew. The key is still held by another transaction → 409 with
    /// <c>Retry-After</c>.
    /// </summary>
    public async Task<IdempotencyClaim> ClaimAsync(HttpContext http, IdempotencyScope scope, byte[] fingerprint)
    {
        var cancellationToken = http.RequestAborted;
        await SetLockTimeoutAsync(_options.LockTimeout, cancellationToken).ConfigureAwait(false);
        for (var attempt = 0; attempt < MaxAttempts; attempt++)
        {
            var now = _time.GetUtcNow();
            var existing = await _db.Set<IdempotencyRecord>()
                .SingleOrDefaultAsync(
                    r => r.CompanyId == scope.CompanyId
                        && r.PrincipalId == scope.PrincipalId
                        && r.Operation == scope.Operation
                        && r.Key == scope.Key,
                    cancellationToken)
                .ConfigureAwait(false);
            if (existing is not null && existing.ExpiresAt > now)
            {
                if (!existing.RequestFingerprint.AsSpan().SequenceEqual(fingerprint))
                {
                    return Answered(Problems.IdempotencyKeyReused());
                }

                return existing.ResponseStatusCode is { } status
                    ? Answered(StoredResponse.FromRecord(existing, status))
                    : InFlight(http);
            }

            if (existing is not null)
            {
                _db.Remove(existing);
                var deleted = await TrySaveAsync(existing, cancellationToken).ConfigureAwait(false);
                if (deleted == SaveOutcome.TimedOut)
                {
                    return InFlight(http);
                }

                if (deleted == SaveOutcome.Raced)
                {
                    continue;
                }
            }

            var record = new IdempotencyRecord
            {
                CompanyId = scope.CompanyId,
                PrincipalId = scope.PrincipalId,
                Operation = scope.Operation,
                Key = scope.Key,
                RequestFingerprint = fingerprint,
                CreatedAt = now,
                ExpiresAt = now + TimeToLive
            };
            _db.Add(record);
            switch (await TrySaveAsync(record, cancellationToken).ConfigureAwait(false))
            {
                case SaveOutcome.Saved:
                    // The timeout is for the claim only: the handler's own statements wait as usual.
                    await SetLockTimeoutAsync(null, cancellationToken).ConfigureAwait(false);
                    return new IdempotencyClaim(record, null);
                case SaveOutcome.TimedOut:
                    return InFlight(http);
                default:
                    continue;
            }
        }

        return InFlight(http);
    }

    /// <summary>Stores the response with the claimed record, in the transaction of the write it describes.</summary>
    public async Task CompleteAsync(IdempotencyRecord record, StoredResponse response, CancellationToken cancellationToken)
    {
        response.CopyTo(record);
        await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private enum SaveOutcome
    {
        Saved,

        /// <summary>Another request committed a change to the same record first.</summary>
        Raced,

        /// <summary>Another transaction still holds the record.</summary>
        TimedOut,
    }

    /// <summary>
    /// Saves one record. A <see cref="DbUpdateConcurrencyException"/> here only means that a concurrent duplicate deleted the
    /// same expired record first: it must not reach <see cref="CompanyScopeViolationHandler"/>, which would answer 404 and
    /// audit a scope violation. EF rolls back to its savepoint, so the transaction stays usable after a failure.
    /// </summary>
    private async Task<SaveOutcome> TrySaveAsync(IdempotencyRecord record, CancellationToken cancellationToken)
    {
        SaveOutcome outcome;
        try
        {
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return SaveOutcome.Saved;
        }
        catch (DbUpdateConcurrencyException)
        {
            outcome = SaveOutcome.Raced;
        }
        catch (Exception exception) when (SqlStateOf(exception) == PostgresErrorCodes.UniqueViolation)
        {
            outcome = SaveOutcome.Raced;
        }
        catch (Exception exception) when (SqlStateOf(exception) == PostgresErrorCodes.LockNotAvailable)
        {
            outcome = SaveOutcome.TimedOut;
        }

        _db.Entry(record).State = EntityState.Detached;
        return outcome;
    }

    /// <summary>The provider wraps transient errors (a lock timeout is one) in an extra exception.</summary>
    private static string? SqlStateOf(Exception? exception)
    {
        while (exception is not null and not PostgresException)
        {
            exception = exception.InnerException;
        }

        return (exception as PostgresException)?.SqlState;
    }

    /// <summary>Transaction-local <c>lock_timeout</c> (literal SQL, the value is a parameter); null = the session's own.</summary>
    private async Task SetLockTimeoutAsync(TimeSpan? timeout, CancellationToken cancellationToken)
    {
        await using var command = _unitOfWork.Connection.CreateCommand();
        command.Transaction = _unitOfWork.Transaction;
        if (timeout is { } value)
        {
            command.CommandText = "SELECT set_config('lock_timeout', @timeout, true)";
            command.Parameters.Add(new NpgsqlParameter<string>(
                "timeout",
                ((long)Math.Ceiling(value.TotalMilliseconds)).ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }
        else
        {
            command.CommandText = "SET LOCAL lock_timeout TO DEFAULT";
        }

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static IdempotencyClaim Answered(IResult answer) => new(null, answer);

    private static IdempotencyClaim InFlight(HttpContext http)
    {
        http.Response.Headers.RetryAfter = RetryAfterSeconds;
        return Answered(Problems.IdempotencyInFlight());
    }
}
