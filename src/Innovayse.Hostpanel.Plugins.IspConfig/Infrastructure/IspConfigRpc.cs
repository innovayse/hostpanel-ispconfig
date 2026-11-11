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
/// Sends the calls of the ISPConfig remote API over the client the host's transport created, one POST per call, and reads
/// the answer. Every request is sent once: the transport never repeats a request and neither does this class. The function
/// name is the whole query string of the address, so no argument, password or session id is ever in an address. It logs the
/// function and the HTTP status and nothing the panel said.
/// </summary>
internal sealed class IspConfigRpc : IDisposable
{
    /// <summary>
    /// The most bytes of one answer the plugin reads. An answer is a few kilobytes and a listing of every client a few
    /// megabytes; anything past this is a misbehaving or hostile endpoint, and it is refused instead of being held in memory.
    /// </summary>
    public const long MaxResponseBytes = 8 * 1024 * 1024;

    /// <summary>How many bytes of an answer are read at a time.</summary>
    private const int ChunkBytes = 81920;

    /// <summary>The media type the requests are written in.</summary>
    private const string JsonMediaType = "application/json";

    /// <summary>The client from the host's transport; the host owns its connection pool.</summary>
    private readonly HttpClient _http;

    /// <summary>Where the server answers.</summary>
    private readonly IspConfigEndpoint _endpoint;

    /// <summary>Structured logger; it never receives a credential, a session id, a name or a panel sentence.</summary>
    private readonly ILogger _logger;

    /// <summary>Initializes the sender.</summary>
    /// <param name="http">The client created by the host's transport for this operation.</param>
    /// <param name="endpoint">Where the server answers.</param>
    /// <param name="logger">Structured logger.</param>
    public IspConfigRpc(HttpClient http, IspConfigEndpoint endpoint, ILogger logger)
    {
        _http = http;
        _endpoint = endpoint;
        _logger = logger;
    }

    /// <summary>Sends one call and reads the answer.</summary>
    /// <param name="method">The remote function, one of <see cref="IspConfigMethods"/>.</param>
    /// <param name="arguments">The arguments in the order of the function's signature, secrets included.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>What the answer's code says and the value it returned.</returns>
    /// <exception cref="IspConfigAccessRejectedException">The server answered HTTP 401 or 403.</exception>
    /// <exception cref="IspConfigApiException">The request could not be sent, the server answered another HTTP error, or the answer is too long or is not the remote API's envelope.</exception>
    public async Task<IspConfigEnvelope> CallAsync(string method, JsonObject arguments, CancellationToken ct)
    {
        byte[] body;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, _endpoint.MethodUri(method))
            {
                Content = new StringContent(arguments.ToJsonString(), Encoding.UTF8, JsonMediaType),
            };
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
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

            body = await ReadBoundedAsync(response.Content, ct);
        }
        catch (Exception ex) when (ex is not (IspConfigApiException or IspConfigAccessRejectedException) && !ct.IsCancellationRequested)
        {
            // The exception type only: its text could name the address, which the host's guard may have refused.
            _logger.LogWarning("ISPConfig {Method} could not be sent ({ErrorType}).", method, ex.GetType().Name);
            throw new IspConfigApiException(IspConfigFailure.Transport);
        }

        return Read(method, body);
    }

    /// <summary>Releases the client; the connection pool behind it stays with the host.</summary>
    public void Dispose()
    {
        _http.Dispose();
    }

    /// <summary>Reads an answer's body, never holding more than <see cref="MaxResponseBytes"/> of it.</summary>
    /// <param name="content">The content of the response.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The body bytes.</returns>
    /// <exception cref="IspConfigApiException">The body is longer than the cap, by its announced length or while it is read.</exception>
    private static async Task<byte[]> ReadBoundedAsync(HttpContent content, CancellationToken ct)
    {
        if (content.Headers.ContentLength > MaxResponseBytes)
        {
            throw new IspConfigApiException(IspConfigFailure.ReplyTooLarge);
        }

        await using var stream = await content.ReadAsStreamAsync(ct);
        using var buffer = new MemoryStream();
        var chunk = new byte[ChunkBytes];
        int read;
        while ((read = await stream.ReadAsync(chunk, ct)) > 0)
        {
            if (buffer.Length + read > MaxResponseBytes)
            {
                throw new IspConfigApiException(IspConfigFailure.ReplyTooLarge);
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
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

        return new IspConfigEnvelope(IspConfigFaultCodes.Classify(wire.Code), wire.Response);
    }
}
