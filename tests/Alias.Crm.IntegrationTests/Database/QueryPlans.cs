using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

namespace Alias.Crm.IntegrationTests.Database;

/// <summary>A query as EF sent it.</summary>
internal sealed record CapturedQuery(string Sql, IReadOnlyList<NpgsqlParameter> Parameters)
{
    public static CapturedQuery From(System.Data.Common.DbCommand command) =>
        new(command.CommandText, command.Parameters.Cast<NpgsqlParameter>().Select(p => p.Clone()).ToList());

    /// <summary>The plan with the captured values and default planner settings. The query is not run.</summary>
    public async Task<string> ExplainAsync(string connectionString)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "EXPLAIN " + Sql;
        foreach (var parameter in Parameters)
        {
            command.Parameters.Add(parameter);
        }

        var plan = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            plan.Add(reader.GetString(0));
        }

        return string.Join('\n', plan);
    }
}

/// <summary>
/// Keeps the EF queries sent to one database that contain a text, whatever context sent them: the ERP port builds its own
/// contexts, which take no interceptor from the host.
/// </summary>
internal sealed class DatabaseQueryCapture : IObserver<DiagnosticListener>, IObserver<KeyValuePair<string, object?>>, IDisposable
{
    private readonly string _database;

    private readonly string _text;

    private readonly ConcurrentQueue<CapturedQuery> _queries = new();

    private readonly ConcurrentBag<IDisposable> _subscriptions = new();

    public DatabaseQueryCapture(string database, string text)
    {
        _database = database;
        _text = text;
        _subscriptions.Add(DiagnosticListener.AllListeners.Subscribe(this));
    }

    /// <summary>The queries kept since the last call.</summary>
    public List<CapturedQuery> Take()
    {
        var taken = new List<CapturedQuery>();
        while (_queries.TryDequeue(out var query))
        {
            taken.Add(query);
        }

        return taken;
    }

    public void OnNext(DiagnosticListener value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value.Name == "Microsoft.EntityFrameworkCore")
        {
            _subscriptions.Add(value.Subscribe(this));
        }
    }

    public void OnNext(KeyValuePair<string, object?> value)
    {
        if (value.Key == RelationalEventId.CommandExecuting.Name
            && value.Value is CommandEventData data
            && data.Command.Connection?.Database == _database
            && data.Command.CommandText.Contains(_text, StringComparison.Ordinal))
        {
            _queries.Enqueue(CapturedQuery.From(data.Command));
        }
    }

    public void OnCompleted()
    {
    }

    public void OnError(Exception error)
    {
    }

    public void Dispose()
    {
        foreach (var subscription in _subscriptions)
        {
            subscription.Dispose();
        }
    }
}
