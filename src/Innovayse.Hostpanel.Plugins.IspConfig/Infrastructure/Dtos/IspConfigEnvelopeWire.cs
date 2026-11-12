using System.Text.Json;
using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Infrastructure.Dtos;

/// <summary>The envelope every answer of the ISPConfig JSON server is wrapped in.</summary>
internal sealed record IspConfigEnvelopeWire
{
    /// <summary>Gets the code: <c>ok</c> when the call ran, otherwise the name of the fault.</summary>
    [JsonPropertyName("code")]
    public string? Code { get; init; }

    /// <summary>
    /// Gets the value the call returned; it is not defined when the answer has no <c>response</c> member.
    /// </summary>
    [JsonPropertyName("response")]
    public JsonElement Response { get; init; }
}
