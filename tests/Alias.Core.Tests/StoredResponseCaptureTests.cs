using Alias.Core.AspNetCore.Idempotency;
using Microsoft.AspNetCore.Http;

namespace Alias.Core.Tests;

/// <summary>
/// T05 code review M-1: the response of an idempotent write is captured whole or not at all, whatever the client does. The
/// framework writes JSON with <c>RequestAborted</c> and ignores its cancellation, which would leave a truncated body.
/// </summary>
public sealed class StoredResponseCaptureTests
{
    private sealed record Payload(string Text);

    private static readonly Payload Large = new(new string('x', 200_000));

    [Fact(DisplayName = "AT-M1-20 T05 M-1 the framework's JSON result writes a truncated body without an error once the client is gone")]
    public async Task FrameworkSwallowsTheCancellation()
    {
        using var aborted = new CancellationTokenSource();
        await aborted.CancelAsync();
        var context = NewContext(aborted.Token);
        using var body = new MemoryStream();
        context.Response.Body = body;

        await TypedResults.Ok(Large).ExecuteAsync(context);

        Assert.True(body.Length < Large.Text.Length, $"{body.Length} bytes were written");
    }

    [Fact(DisplayName = "AT-M1-20 T05 M-1 a response captured after the client is gone is complete, and RequestAborted is restored")]
    public async Task CaptureIgnoresTheClient()
    {
        using var aborted = new CancellationTokenSource();
        await aborted.CancelAsync();
        var context = NewContext(aborted.Token);

        var response = await StoredResponse.CaptureAsync(context, TypedResults.Ok(Large), TestContext.Current.CancellationToken);

        var record = NewRecord();
        response.CopyTo(record);
        Assert.Equal(200, record.ResponseStatusCode);
        Assert.Equal("{\"text\":\"" + Large.Text + "\"}", record.ResponseBody);
        Assert.Equal(aborted.Token, context.RequestAborted);
    }

    [Fact(DisplayName = "AT-M1-20 T05 M-1 a capture that runs out of time fails instead of returning a truncated response")]
    public async Task CaptureTimeoutThrows()
    {
        using var expired = new CancellationTokenSource();
        await expired.CancelAsync();
        var context = NewContext(CancellationToken.None);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => StoredResponse.CaptureAsync(context, TypedResults.Ok(Large), expired.Token));

        Assert.Equal(CancellationToken.None, context.RequestAborted);
    }

    private static DefaultHttpContext NewContext(CancellationToken requestAborted) =>
        new() { RequestServices = new EmptyServices(), RequestAborted = requestAborted };

    private static IdempotencyRecord NewRecord() =>
        new()
        {
            CompanyId = Guid.NewGuid(),
            PrincipalId = Guid.NewGuid(),
            Operation = "test",
            Key = "key",
            RequestFingerprint = new byte[32]
        };

    /// <summary>Results only look up optional services here.</summary>
    private sealed class EmptyServices : IServiceProvider
    {
        public object? GetService(Type serviceType) =>
            serviceType == typeof(Microsoft.Extensions.Logging.ILoggerFactory)
                ? Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance
                : null;
    }
}
