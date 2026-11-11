namespace Innovayse.Hostpanel.Plugins.IspConfig.Tests.Support;

/// <summary>A handler that answers every request with what a function builds, for tests that need one exact answer.</summary>
internal sealed class StubHandler : HttpMessageHandler
{
    /// <summary>Builds the answer to a request.</summary>
    private readonly Func<HttpRequestMessage, HttpResponseMessage> _answer;

    /// <summary>Initializes the handler.</summary>
    /// <param name="answer">Builds the answer to a request.</param>
    public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> answer)
    {
        _answer = answer;
    }

    /// <summary>Gets how many requests the handler answered.</summary>
    public int Requests { get; private set; }

    /// <summary>Answers the request.</summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The answer the function builds.</returns>
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests++;
        return Task.FromResult(_answer(request));
    }
}
