using System.Text.Json.Serialization;
using Innovayse.Hostpanel.Plugins.IspConfig.Infrastructure.Configuration;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Infrastructure.Dtos;

/// <summary>
/// The members of an ISPConfig client template record the plugin reads. Every member is read as text, see
/// <see cref="IspConfigTextConverter"/>.
/// </summary>
internal sealed record IspConfigTemplateWire
{
    /// <summary>Gets the template's number.</summary>
    [JsonPropertyName(IspConfigFields.TemplateId)]
    [JsonConverter(typeof(IspConfigTextConverter))]
    public string? TemplateId { get; init; }

    /// <summary>Gets the template's name.</summary>
    [JsonPropertyName(IspConfigFields.TemplateName)]
    [JsonConverter(typeof(IspConfigTextConverter))]
    public string? TemplateName { get; init; }

    /// <summary>Gets <c>m</c> for a main template and <c>a</c> for an additional one.</summary>
    [JsonPropertyName(IspConfigFields.TemplateType)]
    [JsonConverter(typeof(IspConfigTextConverter))]
    public string? TemplateType { get; init; }

    /// <summary>Gets the disk quota in megabytes; <c>-1</c> is unlimited.</summary>
    [JsonPropertyName(IspConfigFields.LimitWebQuota)]
    [JsonConverter(typeof(IspConfigTextConverter))]
    public string? LimitWebQuota { get; init; }

    /// <summary>Gets the monthly traffic quota in megabytes; <c>-1</c> is unlimited.</summary>
    [JsonPropertyName(IspConfigFields.LimitTrafficQuota)]
    [JsonConverter(typeof(IspConfigTextConverter))]
    public string? LimitTrafficQuota { get; init; }

    /// <summary>Gets the number of mailboxes; <c>-1</c> is unlimited.</summary>
    [JsonPropertyName(IspConfigFields.LimitMailbox)]
    [JsonConverter(typeof(IspConfigTextConverter))]
    public string? LimitMailbox { get; init; }

    /// <summary>Gets the number of databases; <c>-1</c> is unlimited.</summary>
    [JsonPropertyName(IspConfigFields.LimitDatabase)]
    [JsonConverter(typeof(IspConfigTextConverter))]
    public string? LimitDatabase { get; init; }

    /// <summary>Gets the number of web sites; <c>-1</c> is unlimited.</summary>
    [JsonPropertyName(IspConfigFields.LimitWebDomain)]
    [JsonConverter(typeof(IspConfigTextConverter))]
    public string? LimitWebDomain { get; init; }
}
