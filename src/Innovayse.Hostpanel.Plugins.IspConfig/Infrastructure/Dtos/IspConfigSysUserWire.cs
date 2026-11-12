using System.Text.Json.Serialization;
using Innovayse.Hostpanel.Plugins.IspConfig.Infrastructure.Configuration;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Infrastructure.Dtos;

/// <summary>
/// The member of an ISPConfig <c>sys_user</c> row the plugin reads. The function <c>client_get_by_username</c> answers
/// this row, not the client record: it carries the number of the client the login belongs to and none of the client's
/// own fields. The member is read as text, see <see cref="IspConfigTextConverter"/>.
/// </summary>
internal sealed record IspConfigSysUserWire
{
    /// <summary>Gets the number of the client the login belongs to; <c>0</c> for a login that is no client's.</summary>
    [JsonPropertyName(IspConfigFields.ClientId)]
    [JsonConverter(typeof(IspConfigTextConverter))]
    public string? ClientId { get; init; }
}
