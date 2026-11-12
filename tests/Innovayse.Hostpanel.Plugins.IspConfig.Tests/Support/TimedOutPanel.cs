namespace Innovayse.Hostpanel.Plugins.IspConfig.Tests.Support;

/// <summary>
/// A panel that never sends its headers: every request ends the way the host transport's own timeout ends it, with a
/// cancellation the caller did not ask for.
/// </summary>
internal sealed class TimedOutPanel : HttpMessageHandler
{
    /// <summary>Fails the request with a timeout.</summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Never returns.</returns>
    /// <exception cref="TaskCanceledException">Always.</exception>
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        throw new TaskCanceledException("The request timed out waiting for isp.example.test:8080.");
    }
}
