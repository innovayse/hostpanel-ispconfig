using System.Net;
using System.Text;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Tests.Support;

/// <summary>
/// A handler that keeps the method, the address and the body text of the last request and answers with a fixed
/// envelope, as a response that names the request it answers.
/// </summary>
internal sealed class CapturingHandler : HttpMessageHandler
{
    /// <summary>The body every request is answered with.</summary>
    private const string Answer = "{\"code\":\"ok\",\"message\":\"\",\"response\":true}";

    /// <summary>Gets how many requests the handler saw.</summary>
    public int Requests { get; private set; }

    /// <summary>Gets the HTTP method of the last request.</summary>
    public HttpMethod? Method { get; private set; }

    /// <summary>Gets the address of the last request.</summary>
    public Uri? Uri { get; private set; }

    /// <summary>Gets the body text of the last request.</summary>
    public string Body { get; private set; } = string.Empty;

    /// <summary>Records the request and answers it.</summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The fixed answer.</returns>
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        Requests++;
        Method = request.Method;
        Uri = request.RequestUri;
        Body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(Answer, Encoding.UTF8, "application/json"),
            RequestMessage = request,
        };
    }
}
