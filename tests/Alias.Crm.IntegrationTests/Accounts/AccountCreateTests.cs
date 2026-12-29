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
        await using var s = await AccountsApi.SalesRepAsync(_db);
        var body = AccountsApi.Body("  Atlas Négoce SARL  ")
            .With("code", " CLI-0001 ")
            .With("ice", "001234567000089")
            .With("email", "contact@atlas-negoce.example")
            .With("phone", "+212 522 00 00 00")
            .With("city", "Casablanca")
            .With("countryCode", "MA");

        using var response = await AccountsApi.CreateAsync(s.Client, s.Company, body);

        var (json, id, _) = await AccountsApi.AssertCreatedAsync(response);
        using (json)
        {
            Assert.NotNull(response.Headers.Location);
            Assert.Equal(AccountsContract.AccountLocation(id), response.Headers.Location!.OriginalString);
            var root = json.RootElement;
            AccountsApi.AssertExactProperties(root, AccountsContract.AccountFields);
            Assert.Equal("Atlas Négoce SARL", root.GetProperty("name").GetString());
            Assert.Equal("CLI-0001", root.GetProperty("code").GetString());
            Assert.Equal("001234567000089", root.GetProperty("ice").GetString());
            Assert.Equal("contact@atlas-negoce.example", root.GetProperty("email").GetString());
            Assert.Equal("+212 522 00 00 00", root.GetProperty("phone").GetString());
            Assert.Equal("Casablanca", root.GetProperty("city").GetString());
            Assert.Equal("MA", root.GetProperty("countryCode").GetString());
            Assert.Equal("manual", root.GetProperty("source").GetString());
            var createdAt = AccountsApi.AssertUtcTime(root.GetProperty("createdAt"));
            Assert.Equal(createdAt, AccountsApi.AssertUtcTime(root.GetProperty("updatedAt")));
        }
    }

    [Fact(DisplayName = "AT-M1-03 the row has company_id A, created_by and updated_by the user, UTC created_at from the host clock, source manual")]
    public async Task RowHasServerManagedMetadata()
    {
        var clock = AccountsApi.ClockAtNow();
        await using var s = await AccountsApi.SalesRepAsync(_db, AccountsApi.UseClock(clock));

        using var response = await AccountsApi.CreateAsync(s.Client, s.Company, AccountsApi.Body());

        var (json, id, _) = await AccountsApi.AssertCreatedAsync(response);
        using (json)
        {
            var row = await AccountsApi.AccountAsync(_db.App(), id);
            Assert.NotNull(row);
            Assert.Equal(s.Company, row.CompanyId);
            Assert.Equal(s.User.Id, row.CreatedBy);
            Assert.Equal(s.User.Id, row.UpdatedBy);
            Assert.Equal("manual", row.Source);
            Assert.Equal(clock.GetUtcNow(), row.CreatedAt);
            Assert.Equal(row.CreatedAt, row.UpdatedAt);
            Assert.Equal(clock.GetUtcNow(), AccountsApi.AssertUtcTime(json.RootElement.GetProperty("createdAt")));
        }
    }

    [Fact(DisplayName = "AT-M1-03 absent optional fields are null in the response and the country defaults to MA")]
    public async Task AbsentOptionalsAreNullAndCountryDefaultsToMa()
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);

        using var response = await AccountsApi.CreateAsync(s.Client, s.Company, AccountsApi.Body().With("city", "   "));

        var (json, id, _) = await AccountsApi.AssertCreatedAsync(response);
        using (json)
        {
            var root = json.RootElement;
            AccountsApi.AssertExactProperties(root, AccountsContract.AccountFields);
            foreach (var optional in new[] { "code", "ice", "email", "phone", "city" })
            {
                Assert.Equal(JsonValueKind.Null, root.GetProperty(optional).ValueKind);
            }

            Assert.Equal(AccountsContract.DefaultCountry, root.GetProperty("countryCode").GetString());
            var row = await AccountsApi.AccountAsync(_db.App(), id);
            Assert.NotNull(row);
            Assert.Null(row.City);
            Assert.Equal(AccountsContract.DefaultCountry, row.CountryCode);
        }
    }

    [Fact(DisplayName = "AT-M1-03 the created account is returned by GET with the same body")]
    public async Task CreatedAccountIsReadBack()
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);
        using var created = await AccountsApi.CreateAsync(s.Client, s.Company, AccountsApi.Body().With("code", "RB-1"));
        var (json, id, _) = await AccountsApi.AssertCreatedAsync(created);

        using var read = await AccountsApi.GetAsync(s.Client, s.Company, id);

        using (json)
        using (var readJson = await Api.AssertOkJsonAsync(read))
        {
            AccountsApi.AssertExactProperties(readJson.RootElement, AccountsContract.AccountFields);
            foreach (var field in AccountsContract.AccountFields.Where(f => f is not ("createdAt" or "updatedAt")))
            {
                Assert.Equal(json.RootElement.GetProperty(field).GetRawText(), readJson.RootElement.GetProperty(field).GetRawText());
            }

            Assert.Equal(
                AccountsApi.AssertUtcTime(json.RootElement.GetProperty("createdAt")),
                AccountsApi.AssertUtcTime(readJson.RootElement.GetProperty("createdAt")));
        }
    }

    [Fact(DisplayName = "AT-M1-03 an unknown JSON member is ignored, not rejected")]
    public async Task UnknownMemberIsIgnored()
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);

        using var response = await AccountsApi.CreateAsync(s.Client, s.Company, AccountsApi.Body().With("createdBy", Guid.NewGuid()).With("extra", 7));

        var (json, id, _) = await AccountsApi.AssertCreatedAsync(response);
        using (json)
        {
            var row = await AccountsApi.AccountAsync(_db.App(), id);
            Assert.Equal(s.User.Id, row!.CreatedBy);
        }
    }

    [Fact(DisplayName = "AT-M1-03 a body that is not JSON returns a 415 problem and creates nothing")]
    public async Task NonJsonBodyIs415()
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);

        using var response = await AccountsApi.CreateRawAsync(s.Client, s.Company, "name=Atlas", mediaType: "application/x-www-form-urlencoded");

        using var problem = await Api.AssertProblemAsync(response, HttpStatusCode.UnsupportedMediaType);
        Assert.Equal(AuthContract.ProblemTypePrefix + "unsupported-media-type", problem.RootElement.GetProperty("type").GetString());
        Assert.Equal(0, await AccountsApi.AccountCountAsync(_db.App(), s.Company));
    }

    [Fact(DisplayName = "AT-M1-08 a create writes exactly one crm.account.created success row with actor, company, object, UTC time and correlation id")]
    public async Task CreateWritesExactlyOneAuditEvent()
    {
        var clock = AccountsApi.ClockAtNow();
        await using var s = await AccountsApi.SalesRepAsync(_db, AccountsApi.UseClock(clock));
        var (traceParent, traceId) = AuditData.NewTraceParent();
        var headers = new[] { AccountsApi.Header("traceparent", traceParent) };

        using var response = await AccountsApi.CreateAsync(s.Client, s.Company, AccountsApi.Body("Oasis Distribution"), headers: headers);

        var (json, id, _) = await AccountsApi.AssertCreatedAsync(response);
        json.Dispose();
        var row = Assert.Single(await AccountsApi.CreatedRowsAsync(_db.Admin(), s.Company));
        Assert.Equal(AuditOutcomes.Success, row.Outcome);
        Assert.Equal(s.User.Id, row.ActorId);
        Assert.Equal(s.User.UserName, row.ActorDisplay);
        Assert.Equal(s.Company, row.CompanyId);
        Assert.Equal(AccountsContract.AuditObjectType, row.ObjectType);
        Assert.Equal(id.ToString("D"), row.ObjectId);
        Assert.Equal(traceId, row.CorrelationId);
        Assert.Equal(clock.GetUtcNow(), row.OccurredAt);
        Assert.Equal(TimeSpan.Zero, row.OccurredAt.Offset);
    }

    [Fact(DisplayName = "AT-M1-08 the create audit row holds name in clear and email and phone only as changed, never their values")]
    public async Task CreateAuditChangesClassifyPersonalData()
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);
        var email = "achats." + Guid.NewGuid().ToString("N")[..8] + "@atlas.example";
        var phone = "+212 6" + Guid.NewGuid().ToString("N")[..8];

        using var response = await AccountsApi.CreateAsync(s.Client, s.Company, AccountsApi.Body("Atlas Audit").With("email", email).With("phone", phone));

        var (json, id, _) = await AccountsApi.AssertCreatedAsync(response);
        json.Dispose();
        var row = Assert.Single(await AccountsApi.CreatedRowsAsync(_db.Admin(), s.Company, id.ToString("D")));
        var changes = AuditData.ParseObject(row.Changes);
        Assert.Equal("Atlas Audit", changes.GetProperty("name").GetProperty("after").GetString());
        Assert.True(changes.GetProperty("email").GetProperty("changed").GetBoolean());
        Assert.True(changes.GetProperty("phone").GetProperty("changed").GetBoolean());
        Assert.DoesNotContain(email, row.Changes!, StringComparison.Ordinal);
        Assert.DoesNotContain(phone, row.Changes!, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "AT-M1-08 a failed create (400 validation or 409 duplicate code) writes no success row")]
    public async Task FailedCreateWritesNoSuccessRow()
    {
        await using var s = await AccountsApi.SalesRepAsync(_db);
        using (var first = await AccountsApi.CreateAsync(s.Client, s.Company, AccountsApi.Body().With("code", "DUP-08")))
        {
            var (json, _, _) = await AccountsApi.AssertCreatedAsync(first);
            json.Dispose();
        }

        using (var invalid = await AccountsApi.CreateAsync(s.Client, s.Company, AccountsApi.Body("A")))
        {
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        }

        using (var duplicate = await AccountsApi.CreateAsync(s.Client, s.Company, AccountsApi.Body().With("code", "DUP-08")))
        {
            Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        }

        Assert.Single(await AccountsApi.CreatedRowsAsync(_db.Admin(), s.Company));
        Assert.Equal(1, await AccountsApi.AccountCountAsync(_db.App(), s.Company));
    }
}
