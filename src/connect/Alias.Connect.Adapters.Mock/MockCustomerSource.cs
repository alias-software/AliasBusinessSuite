using Alias.Connect.Abstractions.Credentials;
using Alias.Connect.Abstractions.Sources;

namespace Alias.Connect.Adapters.Mock;

/// <summary>Read-only customer source over a <see cref="MockErp"/>, honouring the paging contract of <see cref="IErpCustomerSource"/>.</summary>
internal sealed class MockCustomerSource : IErpCustomerSource
{
    private readonly MockErp _erp;
    private readonly ErpCredential _credential;

    public MockCustomerSource(MockErp erp, ErpCredential credential)
    {
        _erp = erp;
        _credential = credential;
    }

    public async Task<ErpPage<ErpCustomerRecord>> ReadChangesAsync(ErpPageRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentOutOfRangeException.ThrowIfLessThan(request.PageSize, 1);
        var call = _erp.NextCall();
        var faults = _erp.Faults;

        if (faults.HoldCalls.TryGetValue(call, out var hold))
        {
            await hold.WaitAsync(cancellationToken).ConfigureAwait(false);
        }

        if (faults.TimeoutOnCalls.Contains(call))
        {
            await Task.Delay(Timeout.Infinite, faults.IgnoreCancellation ? CancellationToken.None : cancellationToken).ConfigureAwait(false);
        }

        // The simulated driver errors below deliberately echo the credential ("leaky driver"): the runtime must redact it.
        if (_erp.ExpectedCredential is { } expected && !string.Equals(expected, _credential.Reveal(), StringComparison.Ordinal))
        {
            throw new UnauthorizedAccessException($"Mock ERP rejected login 'demo' with password '{_credential.Reveal()}'.");
        }

        if (faults.UnavailableFromCall is { } from && call >= from)
        {
            throw new ErpTransientException(
                $"Mock ERP unavailable: connection refused for mock://erp.invalid/?user=demo&password={Uri.EscapeDataString(_credential.Reveal())}");
        }

        var matching = _erp.Customers
            .Where(c => request.ChangedSince is not { } since || c.ChangedAt >= since)
            .Select(ToRecord)
            .Where(r => request.After is not { } after || r.Cursor > after)
            .OrderBy(r => r.Cursor)
            .ToList();

        var page = matching.Take(request.PageSize).ToList();
        return new ErpPage<ErpCustomerRecord>(page, matching.Count > page.Count);
    }

    private ErpCustomerRecord ToRecord(MockCustomer customer)
    {
        if (!_erp.Faults.LeakCredentialInto.Contains(customer.ExternalId))
        {
            return new ErpCustomerRecord(customer.ExternalId, customer.ChangedAt, customer.Fields);
        }

        var fields = new Dictionary<string, string?>(customer.Fields, StringComparer.Ordinal)
        {
            [MockErp.Fields.Name] = "Client fictif password=" + _credential.Reveal(),
        };
        return new ErpCustomerRecord(customer.ExternalId, customer.ChangedAt, fields);
    }
}
