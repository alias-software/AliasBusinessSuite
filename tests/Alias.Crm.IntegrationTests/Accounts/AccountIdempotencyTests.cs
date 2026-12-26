using System.Net;
using Alias.Crm.IntegrationTests.Auth;
using Alias.Crm.IntegrationTests.Database;
using Npgsql;

namespace Alias.Crm.IntegrationTests.Accounts;

/// <summary>
/// AT-M1-10 (replay, duplicate code), AT-M1-20 (idempotency scoping, fingerprint, concurrency, expiry) and T08 S5 (nothing
/// stored for requests refused before the endpoint) on <c>POST /api/v1/crm/accounts</c> (T05 brief item 5, ADR-0008).
/// Real host, PostgreSQL 18; time through a manual <see cref="TimeProvider"/>.
/// </summary>
public sealed class AccountIdempotencyTests
{
    private readonly PostgresFixture _db;

    public AccountIdempotencyTests(PostgresFixture db)
    {
        _db = db;
    }

    [Fact(DisplayName = "AT-M1-10 the same Idempotency-Key replayed returns the same status, Location and body, and one row")]
    public async Task ReplayReturnsTheSameResponse()
    {
        await using var s = await T05.SalesRepAsync(_db);
        var key = T05.NewKey();
        var body = T05.Body("Atlas Rejeu").With("code", "RPL-1").With("email", "rejeu@atlas.example");

        using var first = await T05.CreateAsync(s.Client, s.Company, body, key);
        using var second = await T05.CreateAsync(s.Client, s.Company, body, key);

        var (firstJson, id, firstText) = await T05.AssertCreatedAsync(first);
        var (secondJson, secondId, secondText) = await T05.AssertCreatedAsync(second);
        firstJson.Dispose();
        secondJson.Dispose();
        Assert.Equal(id, secondId);
        Assert.Equal(firstText, secondText);
        Assert.Equal(first.Headers.Location, second.Headers.Location);
        Assert.Equal(1, await T05.AccountCountAsync(_db.App(), s.Company));
        Assert.Single(await T05.CreatedRowsAsync(_db.Admin(), s.Company));
    }

    [Fact(DisplayName = "AT-M1-10 the stored record holds the scope, a 32-byte fingerprint, status 201, Location, body and a 24 h expiry")]
    public async Task StoredRecordHasScopeAndResponse()
    {
        var clock = T05.ClockAtNow();
        await using var s = await T05.SalesRepAsync(_db, T05.UseClock(clock));
        var key = T05.NewKey();

        using var response = await T05.CreateAsync(s.Client, s.Company, T05.Body(), key);

        var (json, id, _) = await T05.AssertCreatedAsync(response);
        json.Dispose();
        var record = Assert.Single(await T05.IdempotencyRowsAsync(_db.Admin(), key));
        Assert.Equal(s.Company, record.CompanyId);
        Assert.Equal(s.User.Id, record.PrincipalId);
        Assert.Equal(T05Contract.CreateOperation, record.Operation);
        Assert.Equal(32, record.FingerprintLength);
        Assert.Equal(201, record.Status);
        Assert.Contains(T05Contract.AccountLocation(id), record.Headers, StringComparison.Ordinal);
        Assert.Contains(id.ToString("D"), record.Body, StringComparison.Ordinal);
        Assert.Equal(clock.GetUtcNow() + T05Contract.IdempotencyTtl, record.ExpiresAt);
    }

    [Fact(DisplayName = "AT-M1-10 a create without Idempotency-Key stores no record and a repeat creates a second account")]
    public async Task NoKeyMeansNoRecord()
    {
        await using var s = await T05.SalesRepAsync(_db);
        var body = T05.Body("Sans clé");

        using var first = await T05.CreateAsync(s.Client, s.Company, body);
        using var second = await T05.CreateAsync(s.Client, s.Company, body);

        (await T05.AssertCreatedAsync(first)).Body.Dispose();
        (await T05.AssertCreatedAsync(second)).Body.Dispose();
        Assert.Equal(2, await T05.AccountCountAsync(_db.App(), s.Company));
        Assert.Equal(0, await Sql.ScalarAsync<long>(
            _db.Admin(),
            "SELECT count(*) FROM core.idempotency_records WHERE company_id = @c",
            ("c", s.Company)));
    }

    [Fact(DisplayName = "AT-M1-10 the same code in another company is allowed (201)")]
    public async Task SameCodeInAnotherCompanyIsAllowed()
    {
        await using var s = await T05.SalesRepAsync(_db);
        var companyB = await TestData.CompanyAsync(_db.App());
        await T05.SeedAccountAsync(_db.App(), companyB, "Compte de B", "CODE-PARTAGE");

        using var response = await T05.CreateAsync(s.Client, s.Company, T05.Body().With("code", "CODE-PARTAGE"));

        (await T05.AssertCreatedAsync(response)).Body.Dispose();
    }

    [Fact(Timeout = 120_000, DisplayName = "AT-M1-10 concurrent creates with the same code and different keys give one 201 and 409 duplicate-code for the others, never a 500")]
    public async Task ConcurrentDuplicateCodesGiveOne201()
    {
        TestContext.Current.CancellationToken.ThrowIfCancellationRequested();
        await using var s = await T05.SalesRepAsync(_db);
        const int N = 8;

        var clients = SessionCopies(s, N);
        var tasks = clients
            .Select((c, i) => T05.CreateAsync(c, s.Company, T05.Body("Course " + i.ToString(System.Globalization.CultureInfo.InvariantCulture)).With("code", "RACE-1"), T05.NewKey()))
            .ToList();
        var responses = await Task.WhenAll(tasks);

        try
        {
            Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
            foreach (var conflict in responses.Where(r => r.StatusCode != HttpStatusCode.Created))
            {
                using var problem = await Api.AssertProblemAsync(conflict, T05Contract.Problems.DuplicateCode);
            }

            Assert.Equal(1, await T05.AccountCountAsync(_db.App(), s.Company));
            Assert.Single(await T05.CreatedRowsAsync(_db.Admin(), s.Company));
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }

            foreach (var client in clients)
            {
                client.Dispose();
            }
        }
    }

    [Fact(DisplayName = "AT-M1-20 the same key with a different body returns 422 idempotency-key-reused and writes nothing")]
    public async Task SameKeyDifferentBodyIs422()
    {
        await using var s = await T05.SalesRepAsync(_db);
        var key = T05.NewKey();
        using (var first = await T05.CreateAsync(s.Client, s.Company, T05.Body("Premier corps"), key))
        {
            (await T05.AssertCreatedAsync(first)).Body.Dispose();
        }

        var recordBefore = Assert.Single(await T05.IdempotencyRowsAsync(_db.Admin(), key));

        using var second = await T05.CreateAsync(s.Client, s.Company, T05.Body("Second corps"), key);

        using var problem = await Api.AssertProblemAsync(second, T05Contract.Problems.IdempotencyKeyReused);
        Assert.Equal(1, await T05.AccountCountAsync(_db.App(), s.Company));
        Assert.Single(await T05.CreatedRowsAsync(_db.Admin(), s.Company));
        Assert.Equal(recordBefore, Assert.Single(await T05.IdempotencyRowsAsync(_db.Admin(), key)));
    }

    [Fact(DisplayName = "AT-M1-20 the fingerprint uses canonical JSON: key order, whitespace and string escapes do not matter")]
    public async Task CanonicalJsonIsTheSameRequest()
    {
        await using var s = await T05.SalesRepAsync(_db);
        var key = T05.NewKey();

        using var first = await T05.CreateRawAsync(s.Client, s.Company, "{\"name\":\"Acme Canon\",\"city\":\"Rabat\"}", key);
        using var second = await T05.CreateRawAsync(s.Client, s.Company, "{\n  \"city\" : \"Rabat\",\n  \"name\" : \"\\u0041cme Canon\"\n}", key);

        var (firstJson, id, firstText) = await T05.AssertCreatedAsync(first);
        var (secondJson, secondId, secondText) = await T05.AssertCreatedAsync(second);
        firstJson.Dispose();
        secondJson.Dispose();
        Assert.Equal(id, secondId);
        Assert.Equal(firstText, secondText);
        Assert.Equal(1, await T05.AccountCountAsync(_db.App(), s.Company));
    }

    [Fact(DisplayName = "AT-M1-20 the fingerprint keeps number text: 1.0 and 1 in the body are different requests (422)")]
    public async Task NumberTextIsKept()
    {
        await using var s = await T05.SalesRepAsync(_db);
        var key = T05.NewKey();

        using var first = await T05.CreateRawAsync(s.Client, s.Company, "{\"name\":\"Acme Nombre\",\"extra\":1.0}", key);
        using var second = await T05.CreateRawAsync(s.Client, s.Company, "{\"name\":\"Acme Nombre\",\"extra\":1}", key);

        (await T05.AssertCreatedAsync(first)).Body.Dispose();
        using var problem = await Api.AssertProblemAsync(second, T05Contract.Problems.IdempotencyKeyReused);
        Assert.Equal(1, await T05.AccountCountAsync(_db.App(), s.Company));
    }

    [Fact(DisplayName = "AT-M1-20 the same key used by another user of the same company is independent")]
    public async Task SameKeyOtherUserIsIndependent()
    {
        await using var s = await T05.SalesRepAsync(_db);
        var role = await T05.SalesRepRoleAsync(_db.App());
        var other = await AuthData.UserAsync(_db.App(), (s.Company, role));
        using var otherClient = s.Host.NewClient();
        await otherClient.StartSessionAsync(other);
        var key = T05.NewKey();
        var body = T05.Body("Même clé");

        using var mine = await T05.CreateAsync(s.Client, s.Company, body, key);
        using var theirs = await T05.CreateAsync(otherClient, s.Company, body, key);

        var (mineJson, mineId, _) = await T05.AssertCreatedAsync(mine);
        var (theirsJson, theirsId, _) = await T05.AssertCreatedAsync(theirs);
        mineJson.Dispose();
        theirsJson.Dispose();
        Assert.NotEqual(mineId, theirsId);
        Assert.Equal(2, await T05.AccountCountAsync(_db.App(), s.Company));
        Assert.Equal(s.User.Id, (await T05.AccountAsync(_db.App(), mineId))!.CreatedBy);
        Assert.Equal(other.Id, (await T05.AccountAsync(_db.App(), theirsId))!.CreatedBy);
        Assert.Equal(2, (await T05.IdempotencyRowsAsync(_db.Admin(), key)).Count);
    }

    [Fact(DisplayName = "AT-M1-20 the same key used by the same user in another company is independent")]
    public async Task SameKeyOtherCompanyIsIndependent()
    {
        var companyA = await TestData.CompanyAsync(_db.App());
        var companyB = await TestData.CompanyAsync(_db.App());
        var role = await T05.SalesRepRoleAsync(_db.App());
        var user = await AuthData.UserAsync(_db.App(), (companyA, role), (companyB, role));
        await using var host = new CrmHost(_db.App());
        using var client = host.NewClient();
        await client.StartSessionAsync(user);
        var key = T05.NewKey();
        var body = T05.Body("Même clé deux sociétés");

        using var inA = await T05.CreateAsync(client, companyA, body, key);
        using var inB = await T05.CreateAsync(client, companyB, body, key);

        var (aJson, aId, _) = await T05.AssertCreatedAsync(inA);
        var (bJson, bId, _) = await T05.AssertCreatedAsync(inB);
        aJson.Dispose();
        bJson.Dispose();
        Assert.NotEqual(aId, bId);
        Assert.Equal(companyA, (await T05.AccountAsync(_db.App(), aId))!.CompanyId);
        Assert.Equal(companyB, (await T05.AccountAsync(_db.App(), bId))!.CompanyId);
    }

    [Fact(DisplayName = "AT-M1-20 a stored record of another operation with the same key is independent (no foreign replay)")]
    public async Task SameKeyOtherOperationIsIndependent()
    {
        await using var s = await T05.SalesRepAsync(_db);
        var key = T05.NewKey();
        var foreignId = Guid.CreateVersion7();
        await Sql.ExecAsync(
            _db.App(),
            """
            INSERT INTO core.idempotency_records (id, company_id, principal_id, operation, key, request_fingerprint,
                response_status_code, response_headers, response_body, created_at, expires_at)
            VALUES (@id, @company, @principal, 'connect.sync-runs.start', @key, @fingerprint, 201, '{}'::jsonb, @body, now(),
                now() + interval '1 day')
            """,
            ("id", Guid.CreateVersion7()),
            ("company", s.Company),
            ("principal", s.User.Id),
            ("key", key),
            ("fingerprint", new byte[32]),
            ("body", "{\"id\":\"" + foreignId.ToString("D") + "\"}"));

        using var response = await T05.CreateAsync(s.Client, s.Company, T05.Body("Autre opération"), key);

        var (json, id, text) = await T05.AssertCreatedAsync(response);
        json.Dispose();
        Assert.NotEqual(foreignId, id);
        Assert.DoesNotContain(foreignId.ToString("D"), text, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, await T05.AccountCountAsync(_db.App(), s.Company));
        Assert.Equal(2, (await T05.IdempotencyRowsAsync(_db.Admin(), key)).Count);
    }

    [Fact(Timeout = 120_000, DisplayName = "AT-M1-20 eight concurrent duplicates give exactly one account; the others replay the 201 or answer 409 in flight with Retry-After")]
    public async Task ConcurrentDuplicatesGiveExactlyOneWrite()
    {
        await using var s = await T05.SalesRepAsync(_db);
        const int N = 8;
        var key = T05.NewKey();
        var body = T05.Body("Concurrence").With("code", "CONC-1");

        var clients = SessionCopies(s, N);
        var tasks = clients.Select(c => T05.CreateAsync(c, s.Company, body, key)).ToList();
        var responses = await Task.WhenAll(tasks);

        try
        {
            var created = responses.Where(r => r.StatusCode == HttpStatusCode.Created).ToList();
            Assert.NotEmpty(created);
            var bodies = new List<string>();
            foreach (var response in created)
            {
                bodies.Add(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
            }

            Assert.Single(bodies.Distinct(StringComparer.Ordinal));
            Assert.Single(created.Select(r => r.Headers.Location?.OriginalString).Distinct(StringComparer.Ordinal));
            foreach (var other in responses.Where(r => r.StatusCode != HttpStatusCode.Created))
            {
                using var problem = await Api.AssertProblemAsync(other, T05Contract.Problems.IdempotencyInFlight);
                Assert.Equal(T05Contract.RetryAfterSeconds, RetryAfter(other));
            }

            Assert.Equal(1, await T05.AccountCountAsync(_db.App(), s.Company));
            Assert.Single(await T05.CreatedRowsAsync(_db.Admin(), s.Company));
            Assert.Single(await T05.IdempotencyRowsAsync(_db.Admin(), key));
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }

            foreach (var client in clients)
            {
                client.Dispose();
            }
        }
    }

    [Fact(Timeout = 120_000, DisplayName = "AT-M1-20 a duplicate held in flight by another transaction answers 409 idempotency-request-in-flight with Retry-After 1")]
    public async Task InFlightDuplicateIs409WithRetryAfter()
    {
        var settings = new Dictionary<string, string>(StringComparer.Ordinal);
        settings[T05Contract.Settings.IdempotencyLockTimeout] = "00:00:01";
        await using var s = await T05.SalesRepAsync(_db, settings: settings);
        var key = T05.NewKey();

        // Another transaction holds the same scope's unique-index entry, uncommitted (a request still in flight).
        await using (var holder = new NpgsqlConnection(_db.App()))
        {
            await holder.OpenAsync(TestContext.Current.CancellationToken);
            await using var transaction = await holder.BeginTransactionAsync(TestContext.Current.CancellationToken);
            await using (var insert = new NpgsqlCommand(
                """
                INSERT INTO core.idempotency_records (id, company_id, principal_id, operation, key, request_fingerprint, created_at,
                    expires_at)
                VALUES (@id, @company, @principal, @operation, @key, @fingerprint, now(), now() + interval '1 day')
                """,
                holder,
                transaction))
            {
                insert.Parameters.AddWithValue("id", Guid.CreateVersion7());
                insert.Parameters.AddWithValue("company", s.Company);
                insert.Parameters.AddWithValue("principal", s.User.Id);
                insert.Parameters.AddWithValue("operation", T05Contract.CreateOperation);
                insert.Parameters.AddWithValue("key", key);
                insert.Parameters.AddWithValue("fingerprint", new byte[32]);
                await insert.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
            }

            using var response = await T05.CreateAsync(s.Client, s.Company, T05.Body("En vol"), key);

            using var problem = await Api.AssertProblemAsync(response, T05Contract.Problems.IdempotencyInFlight);
            Assert.Equal(T05Contract.RetryAfterSeconds, RetryAfter(response));
            Assert.Equal(0, await T05.AccountCountAsync(_db.App(), s.Company));
            await transaction.RollbackAsync(TestContext.Current.CancellationToken);
        }

        // Released: the same key now succeeds.
        using var retry = await T05.CreateAsync(s.Client, s.Company, T05.Body("En vol"), key);
        (await T05.AssertCreatedAsync(retry)).Body.Dispose();
    }

    [Fact(DisplayName = "AT-M1-20 an expired record (clock advanced past 24 h) is treated as new")]
    public async Task ExpiredRecordIsTreatedAsNew()
    {
        var clock = T05.ClockAtNow();
        await using var s = await T05.SalesRepAsync(_db, T05.UseClock(clock));
        var key = T05.NewKey();
        using (var first = await T05.CreateAsync(s.Client, s.Company, T05.Body("Avant expiration"), key))
        {
            (await T05.AssertCreatedAsync(first)).Body.Dispose();
        }

        clock.Advance(T05Contract.IdempotencyTtl + TimeSpan.FromMinutes(1));
        await s.Client.StartSessionAsync(s.User); // the session's absolute lifetime (12 h) has passed too

        using var second = await T05.CreateAsync(s.Client, s.Company, T05.Body("Après expiration"), key);

        var (json, _, _) = await T05.AssertCreatedAsync(second);
        using (json)
        {
            Assert.Equal("Après expiration", json.RootElement.GetProperty("name").GetString());
        }

        Assert.Equal(2, await T05.AccountCountAsync(_db.App(), s.Company));
        var record = Assert.Single(await T05.IdempotencyRowsAsync(_db.Admin(), key));
        Assert.Equal(clock.GetUtcNow() + T05Contract.IdempotencyTtl, record.ExpiresAt);
    }

    [Fact(DisplayName = "AT-M1-20 a record not yet expired (23 h) is still replayed")]
    public async Task RecordBeforeExpiryIsReplayed()
    {
        var clock = T05.ClockAtNow();
        await using var s = await T05.SalesRepAsync(_db, T05.UseClock(clock));
        var key = T05.NewKey();
        var body = T05.Body("Toujours valide");
        Guid id;
        using (var first = await T05.CreateAsync(s.Client, s.Company, body, key))
        {
            var created = await T05.AssertCreatedAsync(first);
            created.Body.Dispose();
            id = created.Id;
        }

        clock.Advance(TimeSpan.FromHours(23));
        await s.Client.StartSessionAsync(s.User);

        using var second = await T05.CreateAsync(s.Client, s.Company, body, key);

        var (json, secondId, _) = await T05.AssertCreatedAsync(second);
        json.Dispose();
        Assert.Equal(id, secondId);
        Assert.Equal(1, await T05.AccountCountAsync(_db.App(), s.Company));
    }

    [Fact(DisplayName = "AT-M1-20 a validation 400 releases the key: the same key with a valid body then gives 201")]
    public async Task ValidationFailureReleasesTheKey()
    {
        await using var s = await T05.SalesRepAsync(_db);
        var key = T05.NewKey();

        using (var invalid = await T05.CreateAsync(s.Client, s.Company, T05.Body("A"), key))
        {
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        }

        Assert.Empty(await T05.IdempotencyRowsAsync(_db.Admin(), key));
        using var valid = await T05.CreateAsync(s.Client, s.Company, T05.Body("Atlas Valide"), key);
        (await T05.AssertCreatedAsync(valid)).Body.Dispose();
    }

    [Fact(DisplayName = "AT-M1-20 a duplicate-code 409 releases the key: the same key with another code then gives 201")]
    public async Task DuplicateCodeReleasesTheKey()
    {
        await using var s = await T05.SalesRepAsync(_db);
        await T05.SeedAccountAsync(_db.App(), s.Company, "Existant", "PRIS-1");
        var key = T05.NewKey();

        using (var duplicate = await T05.CreateAsync(s.Client, s.Company, T05.Body().With("code", "PRIS-1"), key))
        {
            using var problem = await Api.AssertProblemAsync(duplicate, T05Contract.Problems.DuplicateCode);
        }

        Assert.Empty(await T05.IdempotencyRowsAsync(_db.Admin(), key));
        using var valid = await T05.CreateAsync(s.Client, s.Company, T05.Body().With("code", "LIBRE-1"), key);
        (await T05.AssertCreatedAsync(valid)).Body.Dispose();
    }

    [Fact(Timeout = 120_000, DisplayName = "AT-M1-20 concurrent requests with one key and two different bodies give one account; the other body gets 422 or 409 in flight")]
    public async Task ConcurrentConflictingBodiesGiveOneWrite()
    {
        TestContext.Current.CancellationToken.ThrowIfCancellationRequested();
        await using var s = await T05.SalesRepAsync(_db);
        const int N = 8;
        var key = T05.NewKey();
        var bodies = new[] { T05.Body("Corps pair"), T05.Body("Corps impair") };

        var clients = SessionCopies(s, N);
        var responses = await Task.WhenAll(clients.Select((c, i) => T05.CreateAsync(c, s.Company, bodies[i % 2], key)));

        try
        {
            var ids = new HashSet<Guid>();
            foreach (var response in responses)
            {
                if (response.StatusCode == HttpStatusCode.Created)
                {
                    var (json, id, _) = await T05.AssertCreatedAsync(response);
                    json.Dispose();
                    ids.Add(id);
                    continue;
                }

                using var problem = await Api.AssertProblemAsync(
                    response,
                    response.StatusCode == HttpStatusCode.Conflict
                        ? T05Contract.Problems.IdempotencyInFlight
                        : T05Contract.Problems.IdempotencyKeyReused);
            }

            Assert.Single(ids);
            Assert.True(responses.Count(r => r.StatusCode == HttpStatusCode.Created) <= N / 2, "both bodies were answered 201");
            Assert.Equal(1, await T05.AccountCountAsync(_db.App(), s.Company));
            Assert.Single(await T05.CreatedRowsAsync(_db.Admin(), s.Company));
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }

            foreach (var client in clients)
            {
                client.Dispose();
            }
        }
    }

    [Fact(DisplayName = "AT-M1-20 a replay needs the permission: after the role is removed the same key gets 403 and no stored response")]
    public async Task ReplayAfterPermissionRemovedIs403()
    {
        var company = await TestData.CompanyAsync(_db.App());
        var salesRep = await T05.SalesRepRoleAsync(_db.App());
        var readOnly = await T05.ReadOnlyRoleAsync(_db.App());
        var user = await AuthData.UserAsync(_db.App(), (company, salesRep), (company, readOnly));
        await using var host = new CrmHost(_db.App());
        using var client = host.NewClient();
        await client.StartSessionAsync(user);
        var key = T05.NewKey();
        var body = T05.Body("Droit retiré");
        using (var first = await T05.CreateAsync(client, company, body, key))
        {
            (await T05.AssertCreatedAsync(first)).Body.Dispose();
        }

        await AuthData.RemoveRoleAsync(_db.App(), user.Id, company, salesRep);
        using var replay = await T05.CreateAsync(client, company, body, key);

        using var problem = await Api.AssertProblemAsync(replay, T03Contract.Problems.Forbidden);
        Assert.DoesNotContain("Droit retir", problem.RootElement.GetRawText(), StringComparison.Ordinal);
        Assert.False(replay.Headers.Contains("Location"));
        Assert.Equal(1, await T05.AccountCountAsync(_db.App(), company));
    }

    [Fact(DisplayName = "S5 a create rejected by antiforgery stores no idempotency record; the same key then succeeds")]
    public async Task AntiforgeryRejectionStoresNothing()
    {
        await using var s = await T05.SalesRepAsync(_db);
        var key = T05.NewKey();

        using (var rejected = await T05.CreateAsync(s.Client, s.Company, T05.Body("Sans jeton"), key, antiforgery: false))
        {
            using var problem = await Api.AssertProblemAsync(rejected, T03Contract.Problems.AntiforgeryInvalid);
        }

        Assert.Empty(await T05.IdempotencyRowsAsync(_db.Admin(), key));
        using var valid = await T05.CreateAsync(s.Client, s.Company, T05.Body("Sans jeton"), key);
        (await T05.AssertCreatedAsync(valid)).Body.Dispose();
    }

    [Fact(DisplayName = "S5 an unauthenticated create stores no idempotency record; the same key then succeeds after sign-in")]
    public async Task UnauthenticatedRequestStoresNothing()
    {
        var company = await TestData.CompanyAsync(_db.App());
        var role = await T05.SalesRepRoleAsync(_db.App());
        var user = await AuthData.UserAsync(_db.App(), (company, role));
        await using var host = new CrmHost(_db.App());
        using var client = host.NewClient();
        var key = T05.NewKey();

        using (var anonymous = await T05.CreateAsync(client, company, T05.Body("Anonyme"), key, antiforgery: false))
        {
            using var problem = await Api.AssertProblemAsync(anonymous, T03Contract.Problems.Unauthenticated);
        }

        Assert.Empty(await T05.IdempotencyRowsAsync(_db.Admin(), key));
        await client.StartSessionAsync(user);
        using var valid = await T05.CreateAsync(client, company, T05.Body("Anonyme"), key);
        (await T05.AssertCreatedAsync(valid)).Body.Dispose();
    }

    [Fact(DisplayName = "S5 a create refused for a missing permission stores no idempotency record; after the grant the same key succeeds")]
    public async Task ForbiddenRequestStoresNothing()
    {
        var company = await TestData.CompanyAsync(_db.App());
        var readOnly = await T05.ReadOnlyRoleAsync(_db.App());
        var user = await AuthData.UserAsync(_db.App(), (company, readOnly));
        await using var host = new CrmHost(_db.App());
        using var client = host.NewClient();
        await client.StartSessionAsync(user);
        var key = T05.NewKey();

        using (var forbidden = await T05.CreateAsync(client, company, T05.Body("Interdit"), key))
        {
            using var problem = await Api.AssertProblemAsync(forbidden, T03Contract.Problems.Forbidden);
        }

        Assert.Empty(await T05.IdempotencyRowsAsync(_db.Admin(), key));
        await AuthData.GrantAsync(_db.App(), user.Id, company, await T05.SalesRepRoleAsync(_db.App()));
        using var valid = await T05.CreateAsync(client, company, T05.Body("Interdit"), key);
        (await T05.AssertCreatedAsync(valid)).Body.Dispose();
    }

    [Fact(DisplayName = "S5 a create naming a non-member company stores no idempotency record")]
    public async Task CompanyDenialStoresNothing()
    {
        await using var s = await T05.SalesRepAsync(_db);
        var companyB = await TestData.CompanyAsync(_db.App());
        var key = T05.NewKey();

        using (var denied = await T05.CreateAsync(s.Client, companyB, T05.Body("Hors société"), key))
        {
            using var problem = await Api.AssertProblemAsync(denied, T03Contract.Problems.CompanyDenied);
        }

        using (var malformed = await T05.CreateAsync(s.Client, null, T05.Body("Hors société"), key, headers: new[] { T05.Header(T03Contract.CompanyHeader, "pas-un-guid") }))
        {
            using var problem = await Api.AssertProblemAsync(malformed, T03Contract.Problems.CompanyHeaderInvalid);
        }

        Assert.Empty(await T05.IdempotencyRowsAsync(_db.Admin(), key));
        using var valid = await T05.CreateAsync(s.Client, s.Company, T05.Body("Hors société"), key);
        (await T05.AssertCreatedAsync(valid)).Body.Dispose();
    }

    /// <summary>Independent clients carrying the same browser session (own cookie jars, so concurrent responses never share one).</summary>
    private static List<ApiClient> SessionCopies(T05Session s, int count)
    {
        var clients = new List<ApiClient>();
        for (var i = 0; i < count; i++)
        {
            var client = s.Host.NewClient();
            client.ImportSession(s.Client);
            clients.Add(client);
        }

        return clients;
    }

    private static string? RetryAfter(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Retry-After", out var values) ? string.Join(",", values) : null;
}
