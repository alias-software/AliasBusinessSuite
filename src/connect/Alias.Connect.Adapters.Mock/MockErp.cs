using System.Globalization;

namespace Alias.Connect.Adapters.Mock;

/// <summary>
/// The simulated ERP system behind the mock adapter: in-process, no network, synthetic data only. Holds the customer
/// fixture (mutable, so tests can "change a record in the ERP"), the credential it expects, configurable faults and a
/// call counter. Thread-safe: concurrent runs may share one instance.
/// </summary>
internal sealed class MockErp
{
    private readonly object _lock = new();
    private readonly Dictionary<string, MockCustomer> _customers = new(StringComparer.Ordinal);
    private int _callCount;

    /// <summary>Base change timestamp of the synthetic fixture.</summary>
    public static readonly DateTimeOffset FixtureBase = new(2026, 11, 2, 8, 0, 0, TimeSpan.Zero);

    /// <summary>When set, any other credential is rejected (non-transient); when null, any non-empty credential is accepted.</summary>
    public string? ExpectedCredential { get; set; }

    public MockFaults Faults { get; } = new();

    /// <summary>Number of <c>ReadChangesAsync</c> calls received so far (including failed attempts).</summary>
    public int CallCount => Volatile.Read(ref _callCount);

    public IReadOnlyList<MockCustomer> Customers
    {
        get
        {
            lock (_lock)
            {
                return _customers.Values.OrderBy(c => c.ChangedAt).ThenBy(c => c.ExternalId, StringComparer.Ordinal).ToList();
            }
        }
    }

    /// <summary>
    /// The synthetic fixture <c>synthetic-customers-v1</c>: 12 clearly fictitious customers. C0005–C0007 share one change
    /// timestamp so that page boundaries inside a timestamp are exercised.
    /// </summary>
    public static MockErp SyntheticV1()
    {
        var erp = new MockErp();
        string[] cities = ["Casablanca", "Rabat", "Fès", "Tanger", "Agadir", "Marrakech"];
        for (var i = 1; i <= 12; i++)
        {
            var id = "C" + i.ToString("0000", CultureInfo.InvariantCulture);
            var minutes = i is >= 5 and <= 7 ? 5 : i;
            erp.SetCustomer(MockCustomer.Create(
                id,
                FixtureBase.AddMinutes(minutes),
                $"Client fictif {i:00} (synthétique)",
                code: "MOCK-" + i.ToString("0000", CultureInfo.InvariantCulture),
                ice: "9990000000" + i.ToString("00000", CultureInfo.InvariantCulture),
                email: $"client{i:00}@mock-erp.example",
                phone: "+212 5 00 00 00 " + i.ToString("00", CultureInfo.InvariantCulture),
                city: cities[(i - 1) % cities.Length],
                country: "MA"));
        }

        return erp;
    }

    public void SetCustomer(MockCustomer customer)
    {
        ArgumentNullException.ThrowIfNull(customer);
        lock (_lock)
        {
            _customers[customer.ExternalId] = customer;
        }
    }

    public MockCustomer GetCustomer(string externalId)
    {
        lock (_lock)
        {
            return _customers[externalId];
        }
    }

    /// <summary>Simulates an ERP edit: sets one source field and moves the record's change timestamp.</summary>
    public void Change(string externalId, string sourceField, string? value, DateTimeOffset changedAt)
    {
        lock (_lock)
        {
            var current = _customers[externalId];
            var fields = new Dictionary<string, string?>(current.Fields, StringComparer.Ordinal);
            fields[sourceField] = value;
            _customers[externalId] = current with { ChangedAt = changedAt, Fields = fields };
        }
    }

    internal int NextCall() => Interlocked.Increment(ref _callCount);

    /// <summary>Source field names of the synthetic schema. Defined by the fixture, not by any real ERP.</summary>
    public static class Fields
    {
        public const string Name = "name";
        public const string Code = "code";
        public const string Ice = "ice";
        public const string Email = "email";
        public const string Phone = "phone";
        public const string City = "city";
        public const string Country = "country";
    }
}

/// <summary>One synthetic ERP customer.</summary>
internal sealed record MockCustomer(string ExternalId, DateTimeOffset ChangedAt, IReadOnlyDictionary<string, string?> Fields)
{
    public static MockCustomer Create(
        string externalId,
        DateTimeOffset changedAt,
        string name,
        string? code = null,
        string? ice = null,
        string? email = null,
        string? phone = null,
        string? city = null,
        string? country = "MA") =>
        new(
            externalId,
            changedAt,
            new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                [MockErp.Fields.Name] = name,
                [MockErp.Fields.Code] = code,
                [MockErp.Fields.Ice] = ice,
                [MockErp.Fields.Email] = email,
                [MockErp.Fields.Phone] = phone,
                [MockErp.Fields.City] = city,
                [MockErp.Fields.Country] = country,
            });
}

/// <summary>
/// Faults for tests, keyed by the 1-based call number of the shared <see cref="MockErp"/>. Mutate before or between
/// runs (not concurrently with a call).
/// </summary>
internal sealed class MockFaults
{
    /// <summary>Calls that hang until cancelled (an ERP timeout as seen by the runtime's call timeout).</summary>
    public HashSet<int> TimeoutOnCalls { get; } = [];

    /// <summary>When true, a hanging call also ignores cancellation (non-cooperative adapter).</summary>
    public bool IgnoreCancellation { get; set; }

    /// <summary>From this call on, every call fails with a transient "unavailable" error that echoes the credential.</summary>
    public int? UnavailableFromCall { get; set; }

    /// <summary>Calls that wait for the given task before answering (to stall a run while a test acts).</summary>
    public Dictionary<int, Task> HoldCalls { get; } = [];

    /// <summary>External ids returned with the credential inside a field (corrupted data echoing the connection string).</summary>
    public HashSet<string> LeakCredentialInto { get; } = new(StringComparer.Ordinal);
}
