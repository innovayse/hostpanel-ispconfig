using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Http;
using Innovayse.Hostpanel.Plugins.IspConfig.Domain.Enums;
using Innovayse.Hostpanel.Plugins.IspConfig.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.IspConfig.Infrastructure;
using Innovayse.Hostpanel.Plugins.IspConfig.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.IspConfig.Tests.Support;
using Microsoft.Extensions.Time.Testing;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Tests.Infrastructure;

/// <summary>
/// The sender of calls: the shape of a request, what a failure reveals, the bounded and timed read of an answer
/// whether or not the length of the answer is announced, and the refusal of an answer from another host.
/// </summary>
public sealed class IspConfigRpcTests
{
    /// <summary>
    /// The password put into the arguments of a call, so a test can look for it in what is thrown and logged.
    /// </summary>
    private const string Secret = "argument-secret-5520";

    /// <summary>
    /// The start of an envelope whose <c>message</c> member is padded, so a test can reach an exact size.
    /// </summary>
    private const string EnvelopePrefix = "{\"code\":\"ok\",\"message\":\"";

    /// <summary>The end of an envelope whose <c>message</c> member is padded.</summary>
    private const string EnvelopeSuffix = "\",\"response\":\"value-1\"}";

    /// <summary>The clock the sender's body deadline runs on; a test moves it to make the deadline pass.</summary>
    private readonly FakeTimeProvider _clock = new();

    /// <summary>Gets the logger the sender writes to.</summary>
    private RecordingLogger<IspConfigRpc> Log { get; } = new();

    /// <summary>Builds the arguments of a call, with a secret in them.</summary>
    /// <returns>The arguments.</returns>
    private static JsonObject Arguments()
    {
        return new JsonObject { ["session_id"] = "s", ["password"] = Secret };
    }

    /// <summary>Builds a valid envelope of exactly a number of bytes.</summary>
    /// <param name="size">The size in bytes.</param>
    /// <returns>The body.</returns>
    private static byte[] EnvelopeOfSize(long size)
    {
        var padding = (int)(size - EnvelopePrefix.Length - EnvelopeSuffix.Length);
        return Encoding.UTF8.GetBytes(EnvelopePrefix + new string('x', padding) + EnvelopeSuffix);
    }

    /// <summary>Builds a handler that answers with a body whose length is announced.</summary>
    /// <param name="body">The body.</param>
    /// <returns>The handler.</returns>
    private static StubHandler Announced(byte[] body)
    {
        return new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(body),
        });
    }

    /// <summary>Builds a handler that answers with a body whose length is not announced.</summary>
    /// <param name="body">The body.</param>
    /// <returns>The handler.</returns>
    private static StubHandler Unannounced(byte[] body)
    {
        return new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new UnannouncedContent(body),
        });
    }

    /// <summary>Builds a handler that answers with a scripted body, as a response that names its own request.</summary>
    /// <param name="body">The scripted body.</param>
    /// <param name="answeredFrom">
    /// The address the answer claims to come from, or <see langword="null"/> for the address it was sent to.
    /// </param>
    /// <returns>The handler.</returns>
    private static StubHandler Scripted(ScriptedBodyStream body, Uri? answeredFrom = null)
    {
        return new StubHandler(request => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamContent(body),
            RequestMessage = answeredFrom is null ? request : new HttpRequestMessage(HttpMethod.Post, answeredFrom),
        });
    }

    /// <summary>Builds a sender over a handler.</summary>
    /// <param name="handler">The handler every request goes to.</param>
    /// <returns>The sender.</returns>
    private IspConfigRpc Build(HttpMessageHandler handler)
    {
        var endpoint = IspConfigEndpoint.TryCreate(ProviderHarness.Server())
            ?? throw new InvalidOperationException("The sample server is usable.");
        var http = new HttpClient(handler, disposeHandler: false);
        return new IspConfigRpc(http, endpoint, new PluginHttp(_clock), Log);
    }

    /// <summary>
    /// A call is one POST of a JSON body to the JSON server, with the function as the whole query and no argument in
    /// the address.
    /// </summary>
    [Fact]
    public async Task Call_SendsOnePostWithTheArgumentsInTheBody()
    {
        var handler = new CapturingHandler();
        using var rpc = Build(handler);

        var envelope = await rpc.CallAsync("client_get", Arguments(), CancellationToken.None);

        Assert.Equal(IspConfigFault.None, envelope.Fault);
        Assert.Equal(HttpMethod.Post, handler.Method);
        Assert.Equal("https://isp.example.test:8080/remote/json.php?client_get", handler.Uri?.ToString());
        Assert.DoesNotContain(Secret, handler.Uri?.ToString() ?? string.Empty, StringComparison.Ordinal);
        Assert.Equal("{\"session_id\":\"s\",\"password\":\"" + Secret + "\"}", handler.Body);
        Assert.Equal(1, handler.Requests);
    }

    /// <summary>
    /// A fault is answered with the code <c>remote_fault</c> and its text, and the text places it, as the panel's JSON
    /// server gives no other sign of which fault it was.
    /// </summary>
    [Fact]
    public async Task Call_RemoteFault_IsPlacedByTheMessage()
    {
        using var rpc = Build(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(
                "{\"code\":\"remote_fault\",\"message\":\"There is no user account for this user name.\","
                + "\"response\":false}"),
        }));

        var envelope = await rpc.CallAsync(IspConfigMethods.ClientGetByUsername, Arguments(), CancellationToken.None);

        Assert.Equal(IspConfigFault.NotFound, envelope.Fault);
    }

    /// <summary>
    /// A fault's own code in the place of <c>remote_fault</c> is not what the panel sends, so it is not acted on, even
    /// when the message is a known one.
    /// </summary>
    [Fact]
    public async Task Call_FaultOwnCodeInTheCode_IsUnrecognised()
    {
        using var rpc = Build(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(
                "{\"code\":\"no_client_found\",\"message\":\"There is no user account for this user name.\","
                + "\"response\":false}"),
        }));

        var envelope = await rpc.CallAsync(IspConfigMethods.ClientGetByUsername, Arguments(), CancellationToken.None);

        Assert.Equal(IspConfigFault.Unrecognised, envelope.Fault);
    }

    /// <summary>The text of a fault is compared and never kept: nothing of it is in the envelope or the log.</summary>
    [Fact]
    public async Task Call_FaultMessage_IsNotKeptOrLogged()
    {
        using var rpc = Build(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(
                "{\"code\":\"remote_fault\",\"message\":\"Failed for " + Secret + " on acme01<br />\","
                + "\"response\":false}"),
        }));

        var envelope = await rpc.CallAsync(IspConfigMethods.ClientAdd, Arguments(), CancellationToken.None);

        Assert.Equal(IspConfigFault.Invalid, envelope.Fault);
        Assert.DoesNotContain(Secret, envelope.ToString(), StringComparison.Ordinal);
        Assert.All(Log.Lines, line => Assert.DoesNotContain(Secret, line, StringComparison.Ordinal));
    }

    /// <summary>HTTP 401 and 403 are a refusal of access, which is a wrong server setting.</summary>
    /// <param name="status">The status.</param>
    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task Call_AccessStatus_ThrowsAccessRejected(HttpStatusCode status)
    {
        using var rpc = Build(new StubHandler(_ => new HttpResponseMessage(status)
        {
            Content = new StringContent("denied " + Secret),
        }));

        var failure = await Assert.ThrowsAsync<IspConfigAccessRejectedException>(
            () => rpc.CallAsync(IspConfigMethods.ClientGet, Arguments(), CancellationToken.None));

        Assert.DoesNotContain(Secret, failure.Message, StringComparison.Ordinal);
        Assert.Contains(((int)status).ToString(), failure.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// A server error, a gateway error and a not found status leave the outcome unknown, and the exception names the
    /// status and nothing of the body.
    /// </summary>
    /// <param name="status">The status.</param>
    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.NotFound)]
    public async Task Call_ErrorStatus_ThrowsWithTheStatusOnly(HttpStatusCode status)
    {
        using var rpc = Build(new StubHandler(_ => new HttpResponseMessage(status)
        {
            Content = new StringContent("trace with " + Secret + " and acme01"),
        }));

        var failure = await Assert.ThrowsAsync<IspConfigApiException>(
            () => rpc.CallAsync(IspConfigMethods.ClientGet, Arguments(), CancellationToken.None));

        Assert.Equal(IspConfigFailure.HttpStatus, failure.Failure);
        Assert.Equal(status, failure.Status);
        Assert.DoesNotContain(Secret, failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("acme01", failure.Message, StringComparison.Ordinal);
        Assert.All(Log.Lines, line => Assert.DoesNotContain(Secret, line, StringComparison.Ordinal));
    }

    /// <summary>
    /// A page that is not JSON, JSON without a code, a JSON null, and a code or a message that is not text are not the
    /// remote API.
    /// </summary>
    /// <param name="body">The body.</param>
    [Theory]
    [InlineData("<html>login page</html>")]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("null")]
    [InlineData("[1,2]")]
    [InlineData("{\"code\":7,\"response\":1}")]
    [InlineData("{\"code\":\"ok\",\"message\":7,\"response\":1}")]
    public async Task Call_NotAnEnvelope_Throws(string body)
    {
        using var rpc = Build(Announced(Encoding.UTF8.GetBytes(body)));

        var failure = await Assert.ThrowsAsync<IspConfigApiException>(
            () => rpc.CallAsync(IspConfigMethods.ClientGet, Arguments(), CancellationToken.None));

        Assert.Equal(IspConfigFailure.NotAnApiReply, failure.Failure);
    }

    /// <summary>
    /// A connection that cannot be made is the plugin's own exception with no inner exception, whose text and printed
    /// form hold nothing of the address or the arguments; only the function and the kind of fault are logged.
    /// </summary>
    [Fact]
    public async Task Call_ConnectionFailure_ThrowsTheTransportExceptionWithoutTheFault()
    {
        using var rpc = Build(new UnreachablePanel());

        var failure = await Assert.ThrowsAsync<IspConfigApiException>(
            () => rpc.CallAsync(IspConfigMethods.ClientGet, Arguments(), CancellationToken.None));

        Assert.Equal(IspConfigFailure.Transport, failure.Failure);
        Assert.Null(failure.Status);
        Assert.Null(failure.InnerException);
        Assert.DoesNotContain("isp.example.test", failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("isp.example.test", failure.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, failure.ToString(), StringComparison.Ordinal);
        var line = Assert.Single(Log.Lines);
        Assert.Contains(nameof(PluginHttpFault.Transport), line, StringComparison.Ordinal);
        Assert.DoesNotContain("isp.example.test", line, StringComparison.Ordinal);
    }

    /// <summary>
    /// A connection that breaks in the middle of the body is a transport failure too, not a raw
    /// <see cref="IOException"/>, and the printed form of the failure holds nothing of the address.
    /// </summary>
    [Fact]
    public async Task Call_ConnectionBreaksInTheMiddleOfTheBody_ThrowsTheTransportException()
    {
        using var rpc = Build(Scripted(new ScriptedBodyStream(10, stallAtEnd: false, breakAtEnd: true)));

        var failure = await Assert.ThrowsAsync<IspConfigApiException>(
            () => rpc.CallAsync(IspConfigMethods.ClientGet, Arguments(), CancellationToken.None));

        Assert.Equal(IspConfigFailure.Transport, failure.Failure);
        Assert.Null(failure.InnerException);
        Assert.DoesNotContain("isp.example.test", failure.ToString(), StringComparison.Ordinal);
        var line = Assert.Single(Log.Lines);
        Assert.Contains(nameof(PluginHttpFault.Transport), line, StringComparison.Ordinal);
        Assert.DoesNotContain("reset by the peer", line, StringComparison.Ordinal);
    }

    /// <summary>
    /// Headers that never arrive, when the caller has not cancelled, are a timed out failure with no status and no
    /// inner exception, not a bare cancellation and not a transport failure.
    /// </summary>
    [Fact]
    public async Task Call_HeadersThatNeverArrive_ThrowsTimedOutWithoutTheFault()
    {
        using var rpc = Build(new TimedOutPanel());

        var failure = await Assert.ThrowsAsync<IspConfigApiException>(
            () => rpc.CallAsync(IspConfigMethods.ClientGet, Arguments(), CancellationToken.None));

        Assert.Equal(IspConfigFailure.TimedOut, failure.Failure);
        Assert.Null(failure.Status);
        Assert.Null(failure.InnerException);
        Assert.DoesNotContain("isp.example.test", failure.ToString(), StringComparison.Ordinal);
        var line = Assert.Single(Log.Lines);
        Assert.Contains(nameof(PluginHttpFault.TimedOut), line, StringComparison.Ordinal);
        Assert.DoesNotContain("isp.example.test", line, StringComparison.Ordinal);
    }

    /// <summary>A cancelled call is a cancellation, not a transport failure and not a timeout.</summary>
    [Fact]
    public async Task Call_Cancelled_PropagatesTheCancellation()
    {
        using var source = new CancellationTokenSource();
        await source.CancelAsync();
        using var rpc = Build(new UnreachablePanel());

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => rpc.CallAsync(IspConfigMethods.ClientGet, Arguments(), source.Token));
    }

    /// <summary>
    /// A body that stops arriving is cut off when the body deadline passes on the injected clock, and the failure is
    /// the timed out kind, not a bare cancellation. No real time passes.
    /// </summary>
    [Fact]
    public async Task Call_BodyThatStopsArriving_ThrowsTimedOutWhenTheDeadlinePasses()
    {
        var body = new ScriptedBodyStream(0, stallAtEnd: true);
        using var rpc = Build(Scripted(body));
        var call = rpc.CallAsync(IspConfigMethods.ClientGet, Arguments(), CancellationToken.None);
        await body.Stalled;

        _clock.Advance(IspConfigRpc.BodyTimeout + TimeSpan.FromSeconds(1));

        var failure = await Assert.ThrowsAsync<IspConfigApiException>(() => call);
        Assert.Equal(IspConfigFailure.TimedOut, failure.Failure);
        Assert.Null(failure.InnerException);
    }

    /// <summary>
    /// The body deadline does not fire early: a body that is still missing just before it is not cut off, so the
    /// call is still waiting.
    /// </summary>
    [Fact]
    public async Task Call_BodyBeforeTheDeadline_KeepsWaiting()
    {
        var body = new ScriptedBodyStream(0, stallAtEnd: true);
        using var rpc = Build(Scripted(body));
        var call = rpc.CallAsync(IspConfigMethods.ClientGet, Arguments(), CancellationToken.None);
        await body.Stalled;

        _clock.Advance(IspConfigRpc.BodyTimeout - TimeSpan.FromSeconds(1));

        Assert.False(call.IsCompleted);
        _clock.Advance(TimeSpan.FromSeconds(2));
        var failure = await Assert.ThrowsAsync<IspConfigApiException>(() => call);
        Assert.Equal(IspConfigFailure.TimedOut, failure.Failure);
    }

    /// <summary>
    /// A caller that cancels while the body is stalled gets the cancellation back, not a timed out failure: the
    /// deadline is only blamed when it is the deadline that fired.
    /// </summary>
    [Fact]
    public async Task Call_CallerCancelsWhileTheBodyStalls_PropagatesTheCancellation()
    {
        using var cancel = new CancellationTokenSource();
        var body = new ScriptedBodyStream(0, stallAtEnd: true);
        using var rpc = Build(Scripted(body));
        var call = rpc.CallAsync(IspConfigMethods.ClientGet, Arguments(), cancel.Token);
        await body.Stalled;

        await cancel.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);
    }

    /// <summary>
    /// An answer that comes from another scheme, host or port, as after a redirect, is refused before its body is
    /// read, whatever status it carries.
    /// </summary>
    /// <param name="address">The address the answer claims to come from.</param>
    [Theory]
    [InlineData("https://other.example.test:8080/remote/json.php")]
    [InlineData("https://isp.example.test:8081/remote/json.php")]
    [InlineData("http://isp.example.test:8080/remote/json.php")]
    public async Task Call_AnswerFromAnotherAddress_ThrowsUnexpectedHostWithoutReadingTheBody(string address)
    {
        var body = new ScriptedBodyStream(0, stallAtEnd: true);
        using var rpc = Build(Scripted(body, new Uri(address)));

        var failure = await Assert.ThrowsAsync<IspConfigApiException>(
            () => rpc.CallAsync(IspConfigMethods.ClientGet, Arguments(), CancellationToken.None));

        Assert.Equal(IspConfigFailure.UnexpectedHost, failure.Failure);
        Assert.False(body.Stalled.IsCompleted);
        Assert.DoesNotContain("other.example.test", failure.ToString(), StringComparison.Ordinal);
    }

    /// <summary>
    /// An answer from another host is refused before its status is looked at, so a credential status cannot pass.
    /// </summary>
    [Fact]
    public async Task Call_UnauthorizedAnswerFromAnotherHost_ThrowsUnexpectedHost()
    {
        using var rpc = Build(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.Unauthorized)
        {
            RequestMessage = new HttpRequestMessage(HttpMethod.Post, "https://other.example.test:8080/login"),
        }));

        var failure = await Assert.ThrowsAsync<IspConfigApiException>(
            () => rpc.CallAsync(IspConfigMethods.ClientGet, Arguments(), CancellationToken.None));

        Assert.Equal(IspConfigFailure.UnexpectedHost, failure.Failure);
    }

    /// <summary>An answer that names no request cannot be tied to the server, so it is refused.</summary>
    [Fact]
    public async Task Call_AnswerWithNoRequest_ThrowsUnexpectedHost()
    {
        using var rpc = Build(new StubHandler(
            _ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(EnvelopePrefix + EnvelopeSuffix),
            },
            omitRequest: true));

        var failure = await Assert.ThrowsAsync<IspConfigApiException>(
            () => rpc.CallAsync(IspConfigMethods.ClientGet, Arguments(), CancellationToken.None));

        Assert.Equal(IspConfigFailure.UnexpectedHost, failure.Failure);
    }

    /// <summary>The same host written in another case, on another path, is the same address.</summary>
    [Fact]
    public async Task Call_AnswerFromTheSameAddressInAnotherCase_IsRead()
    {
        using var rpc = Build(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(EnvelopeOfSize(100)),
            RequestMessage = new HttpRequestMessage(HttpMethod.Post, "https://ISP.EXAMPLE.TEST:8080/other/path"),
        }));

        var envelope = await rpc.CallAsync(IspConfigMethods.ClientGet, Arguments(), CancellationToken.None);

        Assert.Equal(IspConfigFault.None, envelope.Fault);
    }

    /// <summary>An answer of exactly the cap, with its length announced, is read.</summary>
    [Fact]
    public async Task Answer_OfExactlyTheCap_IsRead_WhenItsLengthIsAnnounced()
    {
        using var rpc = Build(Announced(EnvelopeOfSize(IspConfigRpc.MaxResponseBytes)));

        var envelope = await rpc.CallAsync(IspConfigMethods.ClientGet, Arguments(), CancellationToken.None);

        Assert.Equal(IspConfigFault.None, envelope.Fault);
        Assert.Equal("value-1", envelope.Response.GetString());
    }

    /// <summary>
    /// An answer of exactly the cap, with no length announced, is read: the counting branch has the same boundary.
    /// </summary>
    [Fact]
    public async Task Answer_OfExactlyTheCap_IsRead_WhenItsLengthIsNotAnnounced()
    {
        using var rpc = Build(Unannounced(EnvelopeOfSize(IspConfigRpc.MaxResponseBytes)));

        var envelope = await rpc.CallAsync(IspConfigMethods.ClientGet, Arguments(), CancellationToken.None);

        Assert.Equal(IspConfigFault.None, envelope.Fault);
    }

    /// <summary>
    /// A valid answer one byte over the cap, with its length announced, is refused for its size and nothing else.
    /// </summary>
    [Fact]
    public async Task Answer_OneByteOverTheCap_IsRefused_WhenItsLengthIsAnnounced()
    {
        using var rpc = Build(Announced(EnvelopeOfSize(IspConfigRpc.MaxResponseBytes + 1)));

        var failure = await Assert.ThrowsAsync<IspConfigApiException>(
            () => rpc.CallAsync(IspConfigMethods.ClientGet, Arguments(), CancellationToken.None));

        Assert.Equal(IspConfigFailure.ReplyTooLarge, failure.Failure);
    }

    /// <summary>
    /// A valid answer one byte over the cap, with no length announced, is stopped while it is read.
    /// </summary>
    [Fact]
    public async Task Answer_OneByteOverTheCap_IsRefused_WhenItsLengthIsNotAnnounced()
    {
        using var rpc = Build(Unannounced(EnvelopeOfSize(IspConfigRpc.MaxResponseBytes + 1)));

        var failure = await Assert.ThrowsAsync<IspConfigApiException>(
            () => rpc.CallAsync(IspConfigMethods.ClientGet, Arguments(), CancellationToken.None));

        Assert.Equal(IspConfigFailure.ReplyTooLarge, failure.Failure);
    }
}
