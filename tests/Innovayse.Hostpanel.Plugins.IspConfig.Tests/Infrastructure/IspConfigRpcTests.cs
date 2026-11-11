using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Innovayse.Hostpanel.Plugins.IspConfig.Domain.Enums;
using Innovayse.Hostpanel.Plugins.IspConfig.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.IspConfig.Infrastructure;
using Innovayse.Hostpanel.Plugins.IspConfig.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.IspConfig.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Tests.Infrastructure;

/// <summary>
/// The sender of calls: the shape of a request, what a failure reveals, and the bounded read of an answer, whether or not the
/// length of the answer is announced.
/// </summary>
public sealed class IspConfigRpcTests
{
    /// <summary>The password put into the arguments of a call, so a test can look for it in what is thrown and logged.</summary>
    private const string Secret = "argument-secret-5520";

    /// <summary>The start of an envelope whose <c>message</c> member is padded, so a test can reach an exact size.</summary>
    private const string EnvelopePrefix = "{\"code\":\"ok\",\"message\":\"";

    /// <summary>The end of an envelope whose <c>message</c> member is padded.</summary>
    private const string EnvelopeSuffix = "\",\"response\":\"value-1\"}";

    /// <summary>Gets the logger the sender writes to.</summary>
    private RecordingLogger<IspConfigRpc> Log { get; } = new();

    /// <summary>Builds a sender over a handler.</summary>
    /// <param name="handler">The handler every request goes to.</param>
    /// <returns>The sender.</returns>
    private IspConfigRpc Build(HttpMessageHandler handler)
    {
        var endpoint = IspConfigEndpoint.TryCreate(ProviderHarness.Server()) ?? throw new InvalidOperationException("The sample server is usable.");
        return new IspConfigRpc(new HttpClient(handler, disposeHandler: false), endpoint, Log);
    }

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
        return new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) });
    }

    /// <summary>Builds a handler that answers with a body whose length is not announced.</summary>
    /// <param name="body">The body.</param>
    /// <returns>The handler.</returns>
    private static StubHandler Unannounced(byte[] body)
    {
        return new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new UnannouncedContent(body) });
    }

    /// <summary>A call is one POST of a JSON body to the JSON server, with the function as the whole query and no argument in the address.</summary>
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

    /// <summary>The code of the envelope becomes the fault and the value is passed on.</summary>
    [Fact]
    public async Task Call_ReadsTheCodeAndTheValue()
    {
        using var rpc = Build(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{\"code\":\"no_client_found\",\"message\":\"nobody\",\"response\":false}"),
        }));

        var envelope = await rpc.CallAsync(IspConfigMethods.ClientGet, Arguments(), CancellationToken.None);

        Assert.Equal(IspConfigFault.NotFound, envelope.Fault);
    }

    /// <summary>HTTP 401 and 403 are a refusal of access, which is a wrong server setting.</summary>
    /// <param name="status">The status.</param>
    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task Call_AccessStatus_ThrowsAccessRejected(HttpStatusCode status)
    {
        using var rpc = Build(new StubHandler(_ => new HttpResponseMessage(status) { Content = new StringContent("denied " + Secret) }));

        var failure = await Assert.ThrowsAsync<IspConfigAccessRejectedException>(() => rpc.CallAsync(IspConfigMethods.ClientGet, Arguments(), CancellationToken.None));

        Assert.DoesNotContain(Secret, failure.Message, StringComparison.Ordinal);
        Assert.Contains(((int)status).ToString(), failure.Message, StringComparison.Ordinal);
    }

    /// <summary>A server error, a gateway error and a not found status leave the outcome unknown, and the exception names the status and nothing of the body.</summary>
    /// <param name="status">The status.</param>
    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.NotFound)]
    public async Task Call_ErrorStatus_ThrowsWithTheStatusOnly(HttpStatusCode status)
    {
        using var rpc = Build(new StubHandler(_ => new HttpResponseMessage(status) { Content = new StringContent("trace with " + Secret + " and acme01") }));

        var failure = await Assert.ThrowsAsync<IspConfigApiException>(() => rpc.CallAsync(IspConfigMethods.ClientGet, Arguments(), CancellationToken.None));

        Assert.Equal(IspConfigFailure.HttpStatus, failure.Failure);
        Assert.Equal(status, failure.Status);
        Assert.DoesNotContain(Secret, failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("acme01", failure.Message, StringComparison.Ordinal);
        Assert.All(Log.Lines, line => Assert.DoesNotContain(Secret, line, StringComparison.Ordinal));
    }

    /// <summary>A page that is not JSON, JSON without a code, a JSON null and a code that is not text are not the remote API.</summary>
    /// <param name="body">The body.</param>
    [Theory]
    [InlineData("<html>login page</html>")]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("null")]
    [InlineData("[1,2]")]
    [InlineData("{\"code\":7,\"response\":1}")]
    public async Task Call_NotAnEnvelope_Throws(string body)
    {
        using var rpc = Build(Announced(Encoding.UTF8.GetBytes(body)));

        var failure = await Assert.ThrowsAsync<IspConfigApiException>(() => rpc.CallAsync(IspConfigMethods.ClientGet, Arguments(), CancellationToken.None));

        Assert.Equal(IspConfigFailure.NotAnApiReply, failure.Failure);
    }

    /// <summary>A connection that cannot be made is the plugin's own exception, whose text holds nothing of the address or the arguments.</summary>
    [Fact]
    public async Task Call_ConnectionFailure_ThrowsTheTransportException()
    {
        using var rpc = Build(new UnreachablePanel());

        var failure = await Assert.ThrowsAsync<IspConfigApiException>(() => rpc.CallAsync(IspConfigMethods.ClientGet, Arguments(), CancellationToken.None));

        Assert.Equal(IspConfigFailure.Transport, failure.Failure);
        Assert.Null(failure.Status);
        Assert.DoesNotContain("isp.example.test", failure.Message, StringComparison.Ordinal);
        Assert.All(Log.Lines, line => Assert.DoesNotContain("isp.example.test", line, StringComparison.Ordinal));
    }

    /// <summary>A cancelled call is a cancellation, not a transport failure.</summary>
    [Fact]
    public async Task Call_Cancelled_PropagatesTheCancellation()
    {
        using var source = new CancellationTokenSource();
        await source.CancelAsync();
        using var rpc = Build(new UnreachablePanel());

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => rpc.CallAsync(IspConfigMethods.ClientGet, Arguments(), source.Token));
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

    /// <summary>An answer of exactly the cap, with no length announced, is read: the counting branch has the same boundary.</summary>
    [Fact]
    public async Task Answer_OfExactlyTheCap_IsRead_WhenItsLengthIsNotAnnounced()
    {
        using var rpc = Build(Unannounced(EnvelopeOfSize(IspConfigRpc.MaxResponseBytes)));

        var envelope = await rpc.CallAsync(IspConfigMethods.ClientGet, Arguments(), CancellationToken.None);

        Assert.Equal(IspConfigFault.None, envelope.Fault);
    }

    /// <summary>A valid answer one byte over the cap, with its length announced, is refused for its size and nothing else.</summary>
    [Fact]
    public async Task Answer_OneByteOverTheCap_IsRefused_WhenItsLengthIsAnnounced()
    {
        using var rpc = Build(Announced(EnvelopeOfSize(IspConfigRpc.MaxResponseBytes + 1)));

        var failure = await Assert.ThrowsAsync<IspConfigApiException>(() => rpc.CallAsync(IspConfigMethods.ClientGet, Arguments(), CancellationToken.None));

        Assert.Equal(IspConfigFailure.ReplyTooLarge, failure.Failure);
    }

    /// <summary>A valid answer one byte over the cap, with no length announced, is stopped while it is read.</summary>
    [Fact]
    public async Task Answer_OneByteOverTheCap_IsRefused_WhenItsLengthIsNotAnnounced()
    {
        using var rpc = Build(Unannounced(EnvelopeOfSize(IspConfigRpc.MaxResponseBytes + 1)));

        var failure = await Assert.ThrowsAsync<IspConfigApiException>(() => rpc.CallAsync(IspConfigMethods.ClientGet, Arguments(), CancellationToken.None));

        Assert.Equal(IspConfigFailure.ReplyTooLarge, failure.Failure);
    }
}
