using Npgsql;

namespace Alias.Crm.IntegrationTests.Database;

/// <summary>Raw SQL helpers for schema tests. SQL text is always a literal; values are parameters.</summary>
internal static class Sql
{
    /// <summary>SQLSTATE raised by <c>core.reject_company_id_change()</c>.</summary>
    public const string CompanyIdImmutable = "AL001";

    /// <summary>SQLSTATE raised by <c>core.reject_audit_modification()</c>.</summary>
    public const string AuditAppendOnly = "AL002";

    public const string InsufficientPrivilege = "42501";

    public const string ForeignKeyViolation = "23503";

    public const string UniqueViolation = "23505";

    public const string CheckViolation = "23514";

    public static async Task<int> ExecAsync(string connectionString, string sql, params (string Name, object? Value)[] parameters)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        return await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    public static async Task<T?> ScalarAsync<T>(string connectionString, string sql, params (string Name, object? Value)[] parameters)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        var result = await command.ExecuteScalarAsync(TestContext.Current.CancellationToken);
        return result is null or DBNull ? default : (T)result;
    }

    /// <summary>First column of the <b>last</b> result set, as text (earlier statements may set session settings).</summary>
    public static async Task<List<string>> ColumnAsync(string connectionString, string sql, params (string Name, object? Value)[] parameters)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        var values = new List<string>();
        do
        {
            values.Clear();
            while (await reader.ReadAsync(TestContext.Current.CancellationToken))
            {
                values.Add(reader.GetString(0));
            }
        }
        while (await reader.NextResultAsync(TestContext.Current.CancellationToken));

        return values;
    }

    /// <summary>Asserts that the action fails with the given PostgreSQL SQLSTATE.</summary>
    public static async Task<PostgresException> FailsWithAsync(string sqlState, Func<Task> action)
    {
        var exception = await Assert.ThrowsAsync<PostgresException>(action);
        Assert.Equal(sqlState, exception.SqlState);
        return exception;
    }
}

/// <summary>Synthetic rows for schema tests (fresh UUIDv7 ids per test, so tests never collide).</summary>
internal static class TestData
{
    public static async Task<Guid> CompanyAsync(string connectionString)
    {
        var id = Guid.CreateVersion7();
        await Sql.ExecAsync(
            connectionString,
            "INSERT INTO core.companies (id, name, created_at) VALUES (@id, @name, now())",
            ("id", id),
            ("name", "Société test " + id.ToString("N")[..8]));
        return id;
    }

    public static async Task<Guid> ConnectionAsync(string connectionString, Guid companyId)
    {
        var id = Guid.CreateVersion7();
        await Sql.ExecAsync(
            connectionString,
            """
            INSERT INTO connect.connections
                (id, company_id, adapter_type, adapter_profile, display_name, is_enabled, created_at, updated_at)
            VALUES (@id, @company, 'mock', 'mock-v1', 'Mock ERP (test)', true, now(), now())
            """,
            ("id", id),
            ("company", companyId));
        return id;
    }

    public static async Task<Guid> AccountAsync(string connectionString, Guid companyId, string? code = null)
    {
        var id = Guid.CreateVersion7();
        await Sql.ExecAsync(
            connectionString,
            """
            INSERT INTO crm.accounts (id, company_id, name, code, source, created_at, updated_at)
            VALUES (@id, @company, 'Client test', @code, 'manual', now(), now())
            """,
            ("id", id),
            ("company", companyId),
            ("code", code));
        return id;
    }

    public static async Task<Guid> UserAsync(string connectionString)
    {
        var id = Guid.CreateVersion7();
        await Sql.ExecAsync(
            connectionString,
            """
            INSERT INTO core.users (id, display_name, is_disabled, created_at, user_name, normalized_user_name,
                email_confirmed, phone_number_confirmed, two_factor_enabled, lockout_enabled, access_failed_count)
            VALUES (@id, 'Utilisateur test', false, now(), @name, upper(@name), false, false, false, true, 0)
            """,
            ("id", id),
            ("name", "user-" + id.ToString("N")));
        return id;
    }

    public static async Task<Guid> MembershipAsync(string connectionString, Guid companyId, Guid userId)
    {
        var id = Guid.CreateVersion7();
        await Sql.ExecAsync(
            connectionString,
            "INSERT INTO core.memberships (id, company_id, user_id, created_at) VALUES (@id, @company, @user, now())",
            ("id", id),
            ("company", companyId),
            ("user", userId));
        return id;
    }

    public static async Task<Guid> AuditEventAsync(string connectionString, Guid? companyId)
    {
        var id = Guid.CreateVersion7();
        await Sql.ExecAsync(
            connectionString,
            """
            INSERT INTO core.audit_events (id, occurred_at, actor_display, company_id, action, outcome)
            VALUES (@id, now(), 'system:test', @company, 'test.event', 'success')
            """,
            ("id", id),
            ("company", companyId));
        return id;
    }
}
