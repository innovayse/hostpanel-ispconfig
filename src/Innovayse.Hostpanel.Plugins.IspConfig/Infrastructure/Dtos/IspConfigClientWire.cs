using System.Text.Json.Serialization;
using Innovayse.Hostpanel.Plugins.IspConfig.Infrastructure.Configuration;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Infrastructure.Dtos;

/// <summary>
/// The members of an ISPConfig client record the plugin reads, as <c>client_get</c> answers it. Every member is read as
/// text, see <see cref="IspConfigTextConverter"/>.
/// </summary>
internal sealed record IspConfigClientWire
{
    /// <summary>Gets the client's number.</summary>
    [JsonPropertyName(IspConfigFields.ClientId)]
    [JsonConverter(typeof(IspConfigTextConverter))]
    public string? ClientId { get; init; }

    /// <summary>Gets the client's user name.</summary>
    [JsonPropertyName(IspConfigFields.Username)]
    [JsonConverter(typeof(IspConfigTextConverter))]
    public string? Username { get; init; }

    /// <summary>Gets <c>y</c> while the client is locked.</summary>
    [JsonPropertyName(IspConfigFields.Locked)]
    [JsonConverter(typeof(IspConfigTextConverter))]
    public string? Locked { get; init; }

    /// <summary>Gets the number of the main client template.</summary>
    [JsonPropertyName(IspConfigFields.TemplateMaster)]
    [JsonConverter(typeof(IspConfigTextConverter))]
    public string? TemplateMaster { get; init; }

    /// <summary>Gets the number of the web server new sites are placed on.</summary>
    [JsonPropertyName(IspConfigFields.DefaultWebServer)]
    [JsonConverter(typeof(IspConfigTextConverter))]
    public string? DefaultWebServer { get; init; }
}
