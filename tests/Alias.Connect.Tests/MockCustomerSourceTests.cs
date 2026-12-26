using Alias.Connect.Abstractions.Credentials;
using Alias.Connect.Abstractions.Profiles;
using Alias.Connect.Abstractions.Sources;
using Alias.Connect.Adapters.Mock;

namespace Alias.Connect.Tests;

/// <summary>The in-process mock ERP honours the <see cref="IErpCustomerSource"/> paging contract and its configured faults.</summary>
public sealed class MockCustomerSourceTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 1, 8, 0, 0, TimeSpan.Zero);

    [Fact(DisplayName = "AT-M1-19 mock source pages by change timestamp then external id")]
    public async Task MockSourcePagesByChangeTimestampThenExternalId()
    {
        var erp = new MockErp();
        erp.SetCustomer(Customer("C0003", T0));
        erp.SetCustomer(Customer("C0001", T0.AddMinutes(1)));
        erp.SetCustomer(Customer("C0002", T0));
        erp.SetCustomer(Customer("C0010", T0));
        var source = Source(erp);

        var first = await source.ReadChangesAsync(new ErpPageRequest(null, null, 2), TestContext.Current.CancellationToken);
        Assert.Equal(["C0002", "C0003"], first.Records.Select(r => r.ExternalId));
        Assert.True(first.HasMore);

        // Shared timestamp across the page boundary: the keyset cursor continues inside the same timestamp.
        var second = await source.ReadChangesAsync(
            new ErpPageRequest(null, first.Records[^1].Cursor, 2), TestContext.Current.CancellationToken);
        Assert.Equal(["C0010", "C0001"], second.Records.Select(r => r.ExternalId));
        Assert.False(second.HasMore);
    }

    [Fact(DisplayName = "AT-M1-19 mock source reads from the watermark inclusively")]
    public async Task MockSourceReadsFromTheWatermarkInclusively()
    {
        var erp = new MockErp();
        erp.SetCustomer(Customer("C0001", T0));
        erp.SetCustomer(Customer("C0002", T0.AddMinutes(1)));
        erp.SetCustomer(Customer("C0003", T0.AddMinutes(1)));

        var page = await Source(erp).ReadChangesAsync(
            new ErpPageRequest(T0.AddMinutes(1), null, 10), TestContext.Current.CancellationToken);

        Assert.Equal(["C0002", "C0003"], page.Records.Select(r => r.ExternalId));
    }

    [Fact(DisplayName = "AT-M1-11 synthetic fixture is clearly fictitious and maps every account field")]
    public void SyntheticFixtureIsClearlyFictitiousAndMapsEveryAccountField()
    {
        var erp = MockErp.SyntheticV1();
        var adapter = new MockErpAdapter(erp);

        Assert.True(erp.Customers.Count >= 10);
        Assert.All(erp.Customers, c => Assert.Contains("fictif", c.Fields[MockErp.Fields.Name], StringComparison.Ordinal));
        Assert.Equal(erp.Customers.Count, erp.Customers.Select(c => c.ExternalId).Distinct(StringComparer.Ordinal).Count());
        Assert.True(adapter.SupportsProfile(MockErpAdapter.ProfileV1));
        Assert.False(adapter.SupportsProfile("sage-x3-v12"));
        Assert.Equal(
            Enum.GetValues<AccountField>().Order(),
            adapter.DefaultCustomerMapping(MockErpAdapter.ProfileV1).Select(m => m.Target).Order());
    }

    [Fact(DisplayName = "AT-M1-11 mock source rejects a wrong credential with a non transient error")]
    public async Task MockSourceRejectsAWrongCredential()
    {
        var erp = new MockErp { ExpectedCredential = "expected-credential-value" };
        var source = new MockErpAdapter(erp).CreateCustomerSource(Profile(), new ErpCredential("wrong-credential-value"));

        var exception = await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            source.ReadChangesAsync(new ErpPageRequest(null, null, 10), TestContext.Current.CancellationToken));

        // A "leaky driver": the message echoes the credential, so the runtime must redact it.
        Assert.Contains("wrong-credential-value", exception.Message, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "AT-M1-11 mock faults simulate timeout and persistent unavailability")]
    public async Task MockFaultsSimulateTimeoutAndPersistentUnavailability()
    {
        var erp = new MockErp();
        erp.SetCustomer(Customer("C0001", T0));
        erp.Faults.TimeoutOnCalls.Add(1);
        erp.Faults.UnavailableFromCall = 3;
        var source = Source(erp);
        var request = new ErpPageRequest(null, null, 10);

        using (var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(50)))
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => source.ReadChangesAsync(request, cts.Token));
        }

        Assert.Single((await source.ReadChangesAsync(request, TestContext.Current.CancellationToken)).Records);
        await Assert.ThrowsAsync<ErpTransientException>(() => source.ReadChangesAsync(request, TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<ErpTransientException>(() => source.ReadChangesAsync(request, TestContext.Current.CancellationToken));
        Assert.Equal(4, erp.CallCount);
    }

    [Fact(DisplayName = "AT-M1-11 mock adapter public surface is its entry point only")]
    public void MockAdapterPublicSurfaceIsItsEntryPointOnly()
    {
        var exported = typeof(MockErpAdapter).Assembly.GetExportedTypes().Select(t => t.FullName).Order(StringComparer.Ordinal);

        Assert.Equal(["Alias.Connect.Adapters.Mock.AssemblyMarker", "Alias.Connect.Adapters.Mock.MockErpAdapter"], exported);
    }

    private static MockCustomer Customer(string externalId, DateTimeOffset changedAt) =>
        MockCustomer.Create(externalId, changedAt, "Client fictif " + externalId);

    private static IErpCustomerSource Source(MockErp erp) =>
        new MockErpAdapter(erp).CreateCustomerSource(Profile(), new ErpCredential("any-credential"));

    private static ErpConnectionProfile Profile() =>
        new(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            MockErpAdapter.Type,
            MockErpAdapter.ProfileV1,
            new Dictionary<string, string>(),
            "test:mock",
            new MockErpAdapter().DefaultCustomerMapping(MockErpAdapter.ProfileV1));
}
