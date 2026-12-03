using System.Text.Json.Serialization;
using Innovayse.Hostpanel.Plugins.IspConfig.Infrastructure.Configuration;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Infrastructure.Dtos;

/// <summary>
/// The members of one host name's entry in the answer of <c>trafficquota_get_by_user</c>. Every member is read as
/// text, see <see cref="IspConfigTextConverter"/>.
/// </summary>
internal sealed record IspConfigTrafficWire
{
    /// <summary>Gets the bytes the host name sent this month; missing when the panel recorded no traffic.</summary>
    [JsonPropertyName(IspConfigFields.ThisMonth)]
    [JsonConverter(typeof(IspConfigTextConverter))]
    public string? ThisMonth { get; init; }
}
