using System.Text.Json.Serialization;
using Innovayse.Hostpanel.Plugins.IspConfig.Infrastructure.Configuration;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Infrastructure.Dtos;

/// <summary>
/// The members of an ISPConfig web site record the plugin reads. Every member is read as text, see
/// <see cref="IspConfigTextConverter"/>.
/// </summary>
internal sealed record IspConfigDomainWire
{
    /// <summary>Gets the site's domain name.</summary>
    [JsonPropertyName(IspConfigFields.Domain)]
    [JsonConverter(typeof(IspConfigTextConverter))]
    public string? Domain { get; init; }
}
