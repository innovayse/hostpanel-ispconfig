using System.Text.Json.Serialization;
using Innovayse.Hostpanel.Plugins.IspConfig.Infrastructure.Configuration;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Infrastructure.Dtos;

/// <summary>
/// The members of a web site record that <c>quota_get_by_user</c> answers: the site row with the disk reading of the
/// panel's monitor added to it. Every member is read as text, see <see cref="IspConfigTextConverter"/>.
/// </summary>
internal sealed record IspConfigQuotaWire
{
    /// <summary>Gets the disk space the site uses in kilobytes; empty until the panel's monitor has measured it.</summary>
    [JsonPropertyName(IspConfigFields.Used)]
    [JsonConverter(typeof(IspConfigTextConverter))]
    public string? Used { get; init; }

    /// <summary>Gets the site's disk quota in megabytes; <c>-1</c> is unlimited.</summary>
    [JsonPropertyName(IspConfigFields.HdQuota)]
    [JsonConverter(typeof(IspConfigTextConverter))]
    public string? HdQuota { get; init; }

    /// <summary>Gets the site's monthly traffic quota in megabytes; <c>-1</c> is unlimited.</summary>
    [JsonPropertyName(IspConfigFields.TrafficQuota)]
    [JsonConverter(typeof(IspConfigTextConverter))]
    public string? TrafficQuota { get; init; }
}
