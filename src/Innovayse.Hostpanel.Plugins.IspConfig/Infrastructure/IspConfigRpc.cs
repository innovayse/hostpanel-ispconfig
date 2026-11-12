using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Http;
using Innovayse.Hostpanel.Plugins.IspConfig.Domain;
using Innovayse.Hostpanel.Plugins.IspConfig.Domain.Enums;
using Innovayse.Hostpanel.Plugins.IspConfig.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.IspConfig.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.IspConfig.Infrastructure.Dtos;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Infrastructure;

/// <summary>
/// Sends the calls of the ISPConfig remote API over the client the host's transport created, one POST per call, and
/// reads the answer. Every request is sent once: the transport never repeats a request and neither does this class. The
/// function name is the whole query string of the address, so no argument, password or session id is ever in an
/// address. An answer that does not come from the server's own scheme, host and port is not read. It logs the function
/// and the kind of failure and nothing the panel said, and every failure it raises carries no inner exception, because
/// the fault behind it can name the address or an argument.
/// </summary>
internal sealed class IspConfigRpc : IDisposable
{
    /// <summary>
    /// The most bytes of one answer the plugin reads. An answer is a few kilobytes and a listing of every client a few
    /// megabytes; anything past this is a misbehaving or hostile endpoint, and it is refused instead of being held in
    /// memory.
    /// </summary>
    public const int MaxResponseBytes = 8 * 1024 * 1024;

    /// <summary>
    /// How long reading an answer's body may take, counted from the moment the headers arrived. Nothing else bounds a
    /// body that stops arriving.
    /// </summary>
    public static readonly TimeSpan BodyTimeout = TimeSpan.FromSeconds(60);

    /// <summary>How long the wait for the headers of an answer may take.</summary>
    public static readonly TimeSpan HeadersTimeout = TimeSpan.FromSeconds(60);

    /// <summary>The media type the requests are written in.</summary>
    private const string JsonMediaType = "application/json";

    /// <summary>The client from the host's transport; the host owns its connection pool.</summary>
    private readonly HttpClient _http;

    /// <summary>Where the server answers.</summary>
    private readonly IspConfigEndpoint _endpoint;

    /// <summary>Sends the requests and reads the bodies, with the deadlines running on the injected clock.</summary>
    private readonly PluginHttp _pluginHttp;

    /// <summary>
    /// Structured logger; it never receives a credential, a session id, a name or a panel sentence.
    /// </summary>
    private readonly ILogger _logger;

    /// <summary>Initializes the sender.</summary>
    /// <param name="http">The client created by the host's transport for this operation.</param>
    /// <param name="endpoint">Where the server answers.</param>
    /// <param name="pluginHttp">Sends the requests and reads the bodies.</param>
    /// <param name="logger">Structured logger.</param>
    public IspConfigRpc(HttpClient http, IspConfigEndpoint endpoint, PluginHttp pluginHttp, ILogger logger)
    {
        _http = http;
        _endpoint = endpoint;
        _pluginHttp = pluginHttp;
        _logger = logger;
    }

    /// <summary>Sends one call and reads the answer.</summary>
    /// <param name="method">The remote function, one of <see cref="IspConfigMethods"/>.</param>
    /// <param name="arguments">The arguments in the order of the function's signature, secrets included.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>What the answer's code and message say and the value it returned.</returns>
    /// <exception cref="IspConfigAccessRejectedException">The server answered HTTP 401 or 403.</exception>
    /// <exception cref="IspConfigApiException">
    /// The request could not be sent, the headers or the body did not arrive in time, the answer came from another
    /// host, the server answered another HTTP error, or the answer is too long or is not the remote API's envelope.
    /// </exception>
    public async Task<IspConfigEnvelope> CallAsync(string method, JsonObject arguments, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, _endpoint.MethodUri(method))
        {
            Content = new StringContent(arguments.ToJsonString(), Encoding.UTF8, JsonMediaType),
        };

        try
        {
            using var response = await _pluginHttp.SendAsync(_http, request, HeadersTimeout, ct);

            // A redirect to another host must not be followed: its answer is not the panel's, and the body is not read.
            PluginHttp.EnsureFinalHost(response, _endpoint.BaseAddress);

            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                _logger.LogWarning("ISPConfig {Method} was refused with HTTP {Status}.", method, response.StatusCode);
                throw new IspConfigAccessRejectedException(response.StatusCode);
            }

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("ISPConfig {Method} was answered with HTTP {Status}.", method, response.StatusCode);
                throw new IspConfigApiException(IspConfigFailure.HttpStatus, response.StatusCode);
            }

            var body = await _pluginHttp.ReadBoundedAsync(response, MaxResponseBytes, BodyTimeout, ct);
            return Read(method, body);
        }
        catch (PluginHttpException fault)
        {
            throw Failed(method, fault);
        }
    }

    /// <summary>Releases the client; the connection pool behind it stays with the host.</summary>
    public void Dispose()
    {
        _http.Dispose();
    }

    /// <summary>
    /// Logs a failure of the HTTP exchange and builds the plugin's own failure for it. The fault is dropped: its text
    /// can name the address or an argument, so only the function and the kind of fault are recorded.
    /// </summary>
    /// <param name="method">The remote function.</param>
    /// <param name="fault">The failure the HTTP helper reported.</param>
    /// <returns>The exception to throw, with no inner exception.</returns>
    private IspConfigApiException Failed(string method, PluginHttpException fault)
    {
        _logger.LogWarning("ISPConfig {Method} failed ({Fault}).", method, fault.Fault);
        var failure = fault.Fault switch
        {
            PluginHttpFault.TooLarge => IspConfigFailure.ReplyTooLarge,
            PluginHttpFault.UnexpectedHost => IspConfigFailure.UnexpectedHost,
            PluginHttpFault.Transport => IspConfigFailure.Transport,
            PluginHttpFault.TimedOut => IspConfigFailure.TimedOut,
            _ => throw new ArgumentOutOfRangeException(nameof(fault), fault.Fault, "Unknown HTTP fault."),
        };
        return new IspConfigApiException(failure);
    }

    /// <summary>Reads the envelope of an answer.</summary>
    /// <param name="method">The remote function, for the log line.</param>
    /// <param name="body">The body bytes.</param>
    /// <returns>The envelope.</returns>
    /// <exception cref="IspConfigApiException">The body is not the remote API's envelope.</exception>
    private IspConfigEnvelope Read(string method, byte[] body)
    {
        IspConfigEnvelopeWire? wire;
        try
        {
            wire = JsonSerializer.Deserialize<IspConfigEnvelopeWire>(body);
        }
        catch (JsonException)
        {
            wire = null;
        }

        if (wire?.Code is null)
        {
            _logger.LogWarning("ISPConfig {Method} was answered with something that is not the remote API.", method);
            throw new IspConfigApiException(IspConfigFailure.NotAnApiReply);
        }

        return new IspConfigEnvelope(IspConfigFaultCodes.Classify(method, wire.Code, wire.Message), wire.Response);
    }
}
