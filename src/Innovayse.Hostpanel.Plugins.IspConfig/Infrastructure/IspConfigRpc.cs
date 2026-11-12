using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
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
/// and the HTTP status and nothing the panel said, and every failure it raises carries no inner exception, because the
/// fault behind it can name the address or an argument.
/// </summary>
internal sealed class IspConfigRpc : IDisposable
{
    /// <summary>
    /// The most bytes of one answer the plugin reads. An answer is a few kilobytes and a listing of every client a few
    /// megabytes; anything past this is a misbehaving or hostile endpoint, and it is refused instead of being held in
    /// memory.
    /// </summary>
    public const long MaxResponseBytes = 8 * 1024 * 1024;

    /// <summary>
    /// How long reading an answer's body may take, counted from the moment the headers arrived. The host's transport
    /// bounds the wait for the headers; nothing else bounds a body that stops arriving.
    /// </summary>
    public static readonly TimeSpan BodyTimeout = TimeSpan.FromSeconds(60);

    /// <summary>How many bytes of an answer are read at a time.</summary>
    private const int ChunkBytes = 81920;

    /// <summary>The media type the requests are written in.</summary>
    private const string JsonMediaType = "application/json";

    /// <summary>The client from the host's transport; the host owns its connection pool.</summary>
    private readonly HttpClient _http;

    /// <summary>Where the server answers.</summary>
    private readonly IspConfigEndpoint _endpoint;

    /// <summary>The clock the body deadline runs on.</summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Structured logger; it never receives a credential, a session id, a name or a panel sentence.
    /// </summary>
    private readonly ILogger _logger;

    /// <summary>Initializes the sender.</summary>
    /// <param name="http">The client created by the host's transport for this operation.</param>
    /// <param name="endpoint">Where the server answers.</param>
    /// <param name="timeProvider">The clock the body deadline runs on.</param>
    /// <param name="logger">Structured logger.</param>
    public IspConfigRpc(HttpClient http, IspConfigEndpoint endpoint, TimeProvider timeProvider, ILogger logger)
    {
        _http = http;
        _endpoint = endpoint;
        _timeProvider = timeProvider;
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
        using var response = await PostAsync(request, method, ct);

        // A redirect to another host must not be followed: its answer is not the panel's, and the body is not read.
        if (!CameFromEndpoint(response))
        {
            _logger.LogWarning("ISPConfig {Method} was answered from another address.", method);
            throw new IspConfigApiException(IspConfigFailure.UnexpectedHost, response.StatusCode);
        }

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

        var body = await ReadBodyAsync(response, method, ct);
        return Read(method, body);
    }

    /// <summary>Releases the client; the connection pool behind it stays with the host.</summary>
    public void Dispose()
    {
        _http.Dispose();
    }

    /// <summary>Tells whether a fault is the connection failing rather than the panel answering.</summary>
    /// <param name="fault">The fault.</param>
    /// <returns><see langword="true"/> when the fault is a failed request or a broken stream.</returns>
    private static bool IsTransportFault(Exception fault)
    {
        return fault is HttpRequestException or IOException;
    }

    /// <summary>
    /// Tells whether the answer was produced by the address the call was sent to: same scheme, host and port. A
    /// response that names no request cannot be tied to the server, so it is not trusted.
    /// </summary>
    /// <param name="response">The response, whose headers have arrived.</param>
    /// <returns><see langword="true"/> when the answer came from the endpoint's own scheme, host and port.</returns>
    private bool CameFromEndpoint(HttpResponseMessage response)
    {
        var answered = response.RequestMessage?.RequestUri;
        return answered is not null
            && Uri.Compare(
                answered,
                _endpoint.BaseAddress,
                UriComponents.SchemeAndServer,
                UriFormat.Unescaped,
                StringComparison.OrdinalIgnoreCase) == 0;
    }

    /// <summary>
    /// Sends the request and reads the headers of the answer, wrapping a failed connection and a wait the transport's
    /// own timeout cut off.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="method">The remote function, for the log line.</param>
    /// <param name="ct">Cancellation token of the caller.</param>
    /// <returns>The response; the caller disposes it.</returns>
    /// <exception cref="IspConfigApiException">
    /// The server could not be reached or the headers did not arrive.
    /// </exception>
    private async Task<HttpResponseMessage> PostAsync(HttpRequestMessage request, string method, CancellationToken ct)
    {
        try
        {
            return await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        }
        catch (OperationCanceledException ex) when (!ct.IsCancellationRequested)
        {
            // The caller did not cancel, so the client's own timeout fired: the outcome is unknown, not cancelled.
            throw TimedOut(method, ex);
        }
        catch (Exception ex) when (IsTransportFault(ex))
        {
            throw TransportFailure(method, ex);
        }
    }

    /// <summary>
    /// Reads an answer's body, never holding more than <see cref="MaxResponseBytes"/> of it and never waiting longer
    /// than <see cref="BodyTimeout"/> for it. A declared length over the cap is refused before a byte is read.
    /// </summary>
    /// <param name="response">The response, whose headers have arrived.</param>
    /// <param name="method">The remote function, for the log line.</param>
    /// <param name="ct">Cancellation token of the caller.</param>
    /// <returns>The body bytes.</returns>
    /// <exception cref="IspConfigApiException">
    /// The body is longer than the cap, arrives too slowly, or the connection broke while it was read.
    /// </exception>
    private async Task<byte[]> ReadBodyAsync(HttpResponseMessage response, string method, CancellationToken ct)
    {
        if (response.Content.Headers.ContentLength > MaxResponseBytes)
        {
            throw new IspConfigApiException(IspConfigFailure.ReplyTooLarge);
        }

        using var deadline = new CancellationTokenSource(BodyTimeout, _timeProvider);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, deadline.Token);
        try
        {
            await using var stream = await response.Content.ReadAsStreamAsync(linked.Token);
            using var buffer = new MemoryStream();
            var chunk = new byte[ChunkBytes];
            int read;
            while ((read = await stream.ReadAsync(chunk, linked.Token)) > 0)
            {
                if (buffer.Length + read > MaxResponseBytes)
                {
                    throw new IspConfigApiException(IspConfigFailure.ReplyTooLarge);
                }

                buffer.Write(chunk, 0, read);
            }

            return buffer.ToArray();
        }
        catch (OperationCanceledException ex) when (deadline.IsCancellationRequested && !ct.IsCancellationRequested)
        {
            throw TimedOut(method, ex);
        }
        catch (Exception ex) when (IsTransportFault(ex))
        {
            throw TransportFailure(method, ex);
        }
    }

    /// <summary>
    /// Logs a wait that ran out and builds the failure that replaces it. The fault is dropped: only the function and
    /// the fault's type are recorded.
    /// </summary>
    /// <param name="method">The remote function.</param>
    /// <param name="fault">The cancellation that the timeout caused.</param>
    /// <returns>The exception to throw, with no inner exception.</returns>
    private IspConfigApiException TimedOut(string method, Exception fault)
    {
        _logger.LogWarning(
            "ISPConfig {Method} timed out waiting for the panel ({ErrorType}).",
            method,
            fault.GetType().Name);
        return new IspConfigApiException(IspConfigFailure.TimedOut);
    }

    /// <summary>
    /// Logs a failed connection and builds the failure that replaces it. The fault is dropped: its text and its inner
    /// exceptions can name the address, which the host's guard may have refused, so only the function and the fault's
    /// type are recorded.
    /// </summary>
    /// <param name="method">The remote function.</param>
    /// <param name="fault">The connection fault.</param>
    /// <returns>The exception to throw, with no inner exception.</returns>
    private IspConfigApiException TransportFailure(string method, Exception fault)
    {
        _logger.LogWarning("ISPConfig {Method} could not be sent ({ErrorType}).", method, fault.GetType().Name);
        return new IspConfigApiException(IspConfigFailure.Transport);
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
