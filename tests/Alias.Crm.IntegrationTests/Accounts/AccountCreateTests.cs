using System.Net;
using System.Text.Json;
using Alias.Core.Audit;
using Alias.Crm.IntegrationTests.Audit;
using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Database;

namespace Alias.Crm.IntegrationTests.Accounts;

/// <summary>
/// AT-M1-03 (create → 201, Location, row metadata, Account shape) and the "create writes exactly one audit event" part of
/// AT-M1-08, against the real host and PostgreSQL 18 (T05 brief item 1). The OpenAPI schema part of AT-M1-03 is in
/// <see cref="OpenApiContractTests"/>.
/// </summary>
public sealed class AccountCreateTests
{
    private readonly PostgresFixture _db;

    public AccountCreateTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "AT-M1-03 a SalesRep in company A creates an account: 201 with Location and the Account body")]
    public async Task SalesRepCreatesAccount()
    {
        await using var s = await T05.SalesRepAsync(_db);
        var body = T05.Body("  Atlas Négoce SARL  ")
            .With("code", " CLI-0001 ")
            .With("ice", "001234567000089")
            .With("email", "contact@atlas-negoce.example")
            .With("phone", "+212 522 00 00 00")
            .With("city", "Casablanca")
            .With("countryCode", "MA");

        using var response = await T05.CreateAsync(s.Client, s.Company, body);

        var (json, id, _) = await T05.AssertCreatedAsync(response);
        using (json)
        {
            Assert.NotNull(response.Headers.Location);
            Assert.Equal(T05Contract.AccountLocation(id), response.Headers.Location!.OriginalString);
            var root = json.RootElement;
            T05.AssertExactProperties(root, T05Contract.AccountFields);
            Assert.Equal("Atlas Négoce SARL", root.GetProperty("name").GetString());
            Assert.Equal("CLI-0001", root.GetProperty("code").GetString());
            Assert.Equal("001234567000089", root.GetProperty("ice").GetString());
            Assert.Equal("contact@atlas-negoce.example", root.GetProperty("email").GetString());
            Assert.Equal("+212 522 00 00 00", root.GetProperty("phone").GetString());
            Assert.Equal("Casablanca", root.GetProperty("city").GetString());
            Assert.Equal("MA", root.GetProperty("countryCode").GetString());
            Assert.Equal("manual", root.GetProperty("source").GetString());
            var createdAt = T05.AssertUtcTime(root.GetProperty("createdAt"));
            Assert.Equal(createdAt, T05.AssertUtcTime(root.GetProperty("updatedAt")));
        }
    }

    [Fact(DisplayName = "AT-M1-03 the row has company_id A, created_by and updated_by the user, UTC created_at from the host clock, source manual")]
    public async Task RowHasServerManagedMetadata()
    {
        var clock = T05.ClockAtNow();
        await using var s = await T05.SalesRepAsync(_db, T05.UseClock(clock));

        using var response = await T05.CreateAsync(s.Client, s.Company, T05.Body());

        var (json, id, _) = await T05.AssertCreatedAsync(response);
        using (json)
        {
            var row = await T05.AccountAsync(_db.App(), id);
            Assert.NotNull(row);
            Assert.Equal(s.Company, row.CompanyId);
            Assert.Equal(s.User.Id, row.CreatedBy);
            Assert.Equal(s.User.Id, row.UpdatedBy);
            Assert.Equal("manual", row.Source);
            Assert.Equal(clock.GetUtcNow(), row.CreatedAt);
            Assert.Equal(row.CreatedAt, row.UpdatedAt);
            Assert.Equal(clock.GetUtcNow(), T05.AssertUtcTime(json.RootElement.GetProperty("createdAt")));
        }
    }

    [Fact(DisplayName = "AT-M1-03 absent optional fields are null in the response and the country defaults to MA")]
    public async Task AbsentOptionalsAreNullAndCountryDefaultsToMa()
    {
        await using var s = await T05.SalesRepAsync(_db);

        using var response = await T05.CreateAsync(s.Client, s.Company, T05.Body().With("city", "   "));

        var (json, id, _) = await T05.AssertCreatedAsync(response);
        using (json)
        {
            var root = json.RootElement;
            T05.AssertExactProperties(root, T05Contract.AccountFields);
            foreach (var optional in new[] { "code", "ice", "email", "phone", "city" })
            {
                Assert.Equal(JsonValueKind.Null, root.GetProperty(optional).ValueKind);
            }

            Assert.Equal(T05Contract.DefaultCountry, root.GetProperty("countryCode").GetString());
            var row = await T05.AccountAsync(_db.App(), id);
            Assert.NotNull(row);
            Assert.Null(row.City);
            Assert.Equal(T05Contract.DefaultCountry, row.CountryCode);
        }
    }

    [Fact(DisplayName = "AT-M1-03 the created account is returned by GET with the same body")]
    public async Task CreatedAccountIsReadBack()
    {
        await using var s = await T05.SalesRepAsync(_db);
        using var created = await T05.CreateAsync(s.Client, s.Company, T05.Body().With("code", "RB-1"));
        var (json, id, _) = await T05.AssertCreatedAsync(created);

        using var read = await T05.GetAsync(s.Client, s.Company, id);

        using (json)
        using (var readJson = await Api.AssertOkJsonAsync(read))
        {
            T05.AssertExactProperties(readJson.RootElement, T05Contract.AccountFields);
            foreach (var field in T05Contract.AccountFields.Where(f => f is not ("createdAt" or "updatedAt")))
            {
                Assert.Equal(json.RootElement.GetProperty(field).GetRawText(), readJson.RootElement.GetProperty(field).GetRawText());
            }

            Assert.Equal(
                T05.AssertUtcTime(json.RootElement.GetProperty("createdAt")),
                T05.AssertUtcTime(readJson.RootElement.GetProperty("createdAt")));
        }
    }

    [Fact(DisplayName = "AT-M1-03 an unknown JSON member is ignored, not rejected")]
    public async Task UnknownMemberIsIgnored()
    {
        await using var s = await T05.SalesRepAsync(_db);

        using var response = await T05.CreateAsync(s.Client, s.Company, T05.Body().With("createdBy", Guid.NewGuid()).With("extra", 7));

        var (json, id, _) = await T05.AssertCreatedAsync(response);
        using (json)
        {
            var row = await T05.AccountAsync(_db.App(), id);
            Assert.Equal(s.User.Id, row!.CreatedBy);
        }
    }

    [Fact(DisplayName = "AT-M1-03 a body that is not JSON returns a 415 problem and creates nothing")]
    public async Task NonJsonBodyIs415()
    {
        await using var s = await T05.SalesRepAsync(_db);

        using var response = await T05.CreateRawAsync(s.Client, s.Company, "name=Atlas", mediaType: "application/x-www-form-urlencoded");

        using var problem = await Api.AssertProblemAsync(response, HttpStatusCode.UnsupportedMediaType);
        Assert.Equal(T03Contract.ProblemTypePrefix + "unsupported-media-type", problem.RootElement.GetProperty("type").GetString());
        Assert.Equal(0, await T05.AccountCountAsync(_db.App(), s.Company));
    }

    [Fact(DisplayName = "AT-M1-08 a create writes exactly one crm.account.created success row with actor, company, object, UTC time and correlation id")]
    public async Task CreateWritesExactlyOneAuditEvent()
    {
        var clock = T05.ClockAtNow();
        await using var s = await T05.SalesRepAsync(_db, T05.UseClock(clock));
        var (traceParent, traceId) = T04Data.NewTraceParent();
        var headers = new[] { T05.Header("traceparent", traceParent) };

        using var response = await T05.CreateAsync(s.Client, s.Company, T05.Body("Oasis Distribution"), headers: headers);

        var (json, id, _) = await T05.AssertCreatedAsync(response);
        json.Dispose();
        var row = Assert.Single(await T05.CreatedRowsAsync(_db.Admin(), s.Company));
        Assert.Equal(AuditOutcomes.Success, row.Outcome);
        Assert.Equal(s.User.Id, row.ActorId);
        Assert.Equal(s.User.UserName, row.ActorDisplay);
        Assert.Equal(s.Company, row.CompanyId);
        Assert.Equal(T05Contract.AuditObjectType, row.ObjectType);
        Assert.Equal(id.ToString("D"), row.ObjectId);
        Assert.Equal(traceId, row.CorrelationId);
        Assert.Equal(clock.GetUtcNow(), row.OccurredAt);
        Assert.Equal(TimeSpan.Zero, row.OccurredAt.Offset);
    }

    [Fact(DisplayName = "AT-M1-08 the create audit row holds name in clear and email and phone only as changed, never their values")]
    public async Task CreateAuditChangesClassifyPersonalData()
    {
        await using var s = await T05.SalesRepAsync(_db);
        var email = "achats." + Guid.NewGuid().ToString("N")[..8] + "@atlas.example";
        var phone = "+212 6" + Guid.NewGuid().ToString("N")[..8];

        using var response = await T05.CreateAsync(s.Client, s.Company, T05.Body("Atlas Audit").With("email", email).With("phone", phone));

        var (json, id, _) = await T05.AssertCreatedAsync(response);
        json.Dispose();
        var row = Assert.Single(await T05.CreatedRowsAsync(_db.Admin(), s.Company, id.ToString("D")));
        var changes = T04Data.ParseObject(row.Changes);
        Assert.Equal("Atlas Audit", changes.GetProperty("name").GetProperty("after").GetString());
        Assert.True(changes.GetProperty("email").GetProperty("changed").GetBoolean());
        Assert.True(changes.GetProperty("phone").GetProperty("changed").GetBoolean());
        Assert.DoesNotContain(email, row.Changes!, StringComparison.Ordinal);
        Assert.DoesNotContain(phone, row.Changes!, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "AT-M1-08 a failed create (400 validation or 409 duplicate code) writes no success row")]
    public async Task FailedCreateWritesNoSuccessRow()
    {
        await using var s = await T05.SalesRepAsync(_db);
        using (var first = await T05.CreateAsync(s.Client, s.Company, T05.Body().With("code", "DUP-08")))
        {
            var (json, _, _) = await T05.AssertCreatedAsync(first);
            json.Dispose();
        }

        using (var invalid = await T05.CreateAsync(s.Client, s.Company, T05.Body("A")))
        {
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        }

        using (var duplicate = await T05.CreateAsync(s.Client, s.Company, T05.Body().With("code", "DUP-08")))
        {
            Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        }

        Assert.Single(await T05.CreatedRowsAsync(_db.Admin(), s.Company));
        Assert.Equal(1, await T05.AccountCountAsync(_db.App(), s.Company));
    }
}
