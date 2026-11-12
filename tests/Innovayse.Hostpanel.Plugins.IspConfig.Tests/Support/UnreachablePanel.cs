namespace Innovayse.Hostpanel.Plugins.IspConfig.Tests.Support;

/// <summary>
/// A panel that cannot be reached: every request fails the way a refused connection does, with a fault whose text and
/// inner fault name the address.
/// </summary>
internal sealed class UnreachablePanel : HttpMessageHandler
{
    /// <summary>Fails the request.</summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Never returns.</returns>
    /// <exception cref="HttpRequestException">Always.</exception>
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        throw new HttpRequestException(
            "connection refused by isp.example.test:8080",
            new IOException("socket closed for isp.example.test"));
    }
}
