using System.Net;
using ReleasesFileGenerator.Launchpad;

namespace ReleasesFileGenerator.Types.UnitTests;

public class RetryHandlerTests
{
    private const string Url = "http://localhost/resource";

    [Fact]
    public async Task SendAsync_WhenTransientStatusThenSuccess_ShouldRetryAndReturnSuccess()
    {
        // Arrange
        var stub = new StubHandler(HttpStatusCode.ServiceUnavailable, HttpStatusCode.OK);
        using var client = CreateClient(stub);

        // Act
        var response = await client.GetAsync(Url);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(2, stub.Calls);
    }

    [Fact]
    public async Task SendAsync_WhenAlwaysTransientStatus_ShouldReturnLastResponseAfterMaxAttempts()
    {
        // Arrange
        var stub = new StubHandler(
            HttpStatusCode.ServiceUnavailable, HttpStatusCode.ServiceUnavailable,
            HttpStatusCode.ServiceUnavailable, HttpStatusCode.ServiceUnavailable);
        using var client = CreateClient(stub);

        // Act
        var response = await client.GetAsync(Url);

        // Assert
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal(4, stub.Calls);
    }

    [Fact]
    public async Task SendAsync_WhenNonTransientStatus_ShouldNotRetry()
    {
        // Arrange
        var stub = new StubHandler(HttpStatusCode.NotFound);
        using var client = CreateClient(stub);

        // Act
        var response = await client.GetAsync(Url);

        // Assert
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(1, stub.Calls);
    }

    [Fact]
    public async Task SendAsync_WhenHttpRequestExceptionThenSuccess_ShouldRetryAndReturnSuccess()
    {
        // Arrange
        var stub = new StubHandler(new HttpRequestException("connection reset"), HttpStatusCode.OK);
        using var client = CreateClient(stub);

        // Act
        var response = await client.GetAsync(Url);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(2, stub.Calls);
    }

    [Fact]
    public async Task SendAsync_WhenAttemptTimesOutThenSuccess_ShouldRetryAndReturnSuccess()
    {
        // Arrange
        var stub = new StubHandler(StubHandler.Hang, HttpStatusCode.OK);
        using var client = CreateClient(stub);

        // Act
        var response = await client.GetAsync(Url);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(2, stub.Calls);
    }

    [Fact]
    public async Task SendAsync_WhenCallerCancelled_ShouldThrowWithoutRetrying()
    {
        // Arrange
        var stub = new StubHandler(HttpStatusCode.ServiceUnavailable, HttpStatusCode.OK);
        using var client = CreateClient(stub);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        // Act & Assert
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.GetAsync(Url, cts.Token));
        Assert.True(stub.Calls <= 1);
    }

    private static HttpClient CreateClient(StubHandler stub) =>
        new(new RetryHandler(stub, maxAttempts: 4, attemptTimeout: TimeSpan.FromMilliseconds(200),
            backoff: _ => TimeSpan.Zero));

    /// <summary>
    /// Returns, throws or hangs according to a queue of results, counting the calls it receives.
    /// </summary>
    private sealed class StubHandler(params object[] results) : HttpMessageHandler
    {
        public static readonly object Hang = new();

        private readonly Queue<object> _results = new(results);

        public int Calls { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            var result = _results.Dequeue();

            if (result == Hang)
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }

            return result switch
            {
                Exception e => throw e,
                HttpStatusCode code => new HttpResponseMessage(code),
                _ => throw new InvalidOperationException("Unexpected stub result.")
            };
        }
    }
}
