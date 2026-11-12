using System.Text.Json;
using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Infrastructure.Dtos;

/// <summary>The envelope every answer of the ISPConfig JSON server is wrapped in.</summary>
internal sealed record IspConfigEnvelopeWire
{
    /// <summary>
    /// Gets the code: <c>ok</c> when the call ran, <c>remote_fault</c> for every fault the called function raised, or
    /// the name of a failure of the server itself, such as <c>invalid_method</c>.
    /// </summary>
    [JsonPropertyName("code")]
    public string? Code { get; init; }

    /// <summary>
    /// Gets the message: empty when the call ran, otherwise the text of the fault, which is the only thing that
    /// tells one fault from another. It can echo what the caller sent, so it is compared and never kept.
    /// </summary>
    [JsonPropertyName("message")]
    public string? Message { get; init; }

    /// <summary>
    /// Gets the value the call returned; it is not defined when the answer has no <c>response</c> member.
    /// </summary>
    [JsonPropertyName("response")]
    public JsonElement Response { get; init; }
}
