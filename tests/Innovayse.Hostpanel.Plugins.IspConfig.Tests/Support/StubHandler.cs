namespace Innovayse.Hostpanel.Plugins.IspConfig.Tests.Support;

/// <summary>
/// A handler that answers every request with what a function builds, for tests that need one exact answer. The answer
/// names the request it answers, unless the function already set another request on it or the handler was told to
/// leave the answer without one.
/// </summary>
internal sealed class StubHandler : HttpMessageHandler
{
    /// <summary>Builds the answer to a request.</summary>
    private readonly Func<HttpRequestMessage, HttpResponseMessage> _answer;

    /// <summary>Whether the answers are left without the request they answer.</summary>
    private readonly bool _omitRequest;

    /// <summary>Initializes the handler.</summary>
    /// <param name="answer">Builds the answer to a request.</param>
    /// <param name="omitRequest">Whether the answers carry no request, as a response built without one.</param>
    public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> answer, bool omitRequest = false)
    {
        _answer = answer;
        _omitRequest = omitRequest;
    }

    /// <summary>Gets how many requests the handler answered.</summary>
    public int Requests { get; private set; }

    /// <summary>Answers the request.</summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The answer the function builds.</returns>
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        Requests++;
        var response = _answer(request);
        if (!_omitRequest)
        {
            response.RequestMessage ??= request;
        }

        return Task.FromResult(response);
    }
}
