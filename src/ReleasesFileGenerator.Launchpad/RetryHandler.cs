using System.Net;

namespace ReleasesFileGenerator.Launchpad;

/// <summary>
/// An HTTP message handler that retries requests failing with transient errors (HTTP 408, 429, 5xx gateway
/// errors, connection errors and per-attempt timeouts) using a backoff delay between attempts. The response
/// body is buffered inside each attempt so that stalled body reads are also covered by the per-attempt timeout.
/// </summary>
// shortcut: re-sends the same HttpRequestMessage, which is only safe for requests without content (GETs);
// upgrade to cloning the request if POST/PUT requests are ever added.
public sealed class RetryHandler : DelegatingHandler
{
    private static readonly HashSet<HttpStatusCode> TransientStatusCodes =
    [
        HttpStatusCode.RequestTimeout,
        HttpStatusCode.TooManyRequests,
        HttpStatusCode.InternalServerError,
        HttpStatusCode.BadGateway,
        HttpStatusCode.ServiceUnavailable,
        HttpStatusCode.GatewayTimeout
    ];

    private readonly int _maxAttempts;
    private readonly TimeSpan _attemptTimeout;
    private readonly Func<int, TimeSpan> _backoff;

    /// <summary>
    /// Creates a handler with 4 attempts, a 60 s per-attempt timeout and an exponential backoff of 2 s, 4 s, 8 s.
    /// </summary>
    public RetryHandler() : this(new SocketsHttpHandler(), 4, TimeSpan.FromSeconds(60),
        attempt => TimeSpan.FromSeconds(Math.Pow(2, attempt)))
    {
    }

    /// <summary>
    /// Creates a handler with a custom retry policy.
    /// </summary>
    /// <param name="innerHandler">The handler that sends the actual requests.</param>
    /// <param name="maxAttempts">The maximum number of attempts, including the first one.</param>
    /// <param name="attemptTimeout">The timeout of each attempt, including reading the response body.</param>
    /// <param name="backoff">The delay to wait after the given (1-based) failed attempt.</param>
    public RetryHandler(HttpMessageHandler innerHandler, int maxAttempts, TimeSpan attemptTimeout,
        Func<int, TimeSpan> backoff) : base(innerHandler)
    {
        _maxAttempts = maxAttempts;
        _attemptTimeout = attemptTimeout;
        _backoff = backoff;
    }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(_attemptTimeout);

            try
            {
                var response = await base.SendAsync(request, cts.Token);

                if (TransientStatusCodes.Contains(response.StatusCode) && attempt < _maxAttempts)
                {
                    response.Dispose();
                }
                else
                {
                    try
                    {
                        await response.Content.LoadIntoBufferAsync(cts.Token);
                    }
                    catch
                    {
                        response.Dispose();
                        throw;
                    }

                    return response;
                }
            }
            catch (HttpRequestException) when (attempt < _maxAttempts)
            {
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested
                                                     && attempt < _maxAttempts)
            {
            }

            await Task.Delay(_backoff(attempt), cancellationToken);
        }
    }
}
