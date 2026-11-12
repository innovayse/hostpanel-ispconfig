using Innovayse.Hostpanel.Plugins.IspConfig.Domain;
using Innovayse.Hostpanel.Plugins.IspConfig.Domain.Enums;
using Innovayse.Hostpanel.Plugins.IspConfig.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.IspConfig.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.IspConfig.Infrastructure.Dtos;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Infrastructure;

/// <summary>
/// The one place the panel's record shapes become the plugin's own types; nothing of a wire type leaves Infrastructure.
/// </summary>
internal static class IspConfigWireMapper
{
    /// <summary>Maps a client record.</summary>
    /// <param name="wire">The record as <c>client_get</c> printed it.</param>
    /// <returns>The client. A missing template or web server number reads as 0, which means none.</returns>
    /// <exception cref="IspConfigApiException">
    /// The record has no usable client number or user name, so it is not a client record.
    /// </exception>
    public static IspConfigClient ToClient(IspConfigClientWire wire)
    {
        var numberless = !IspConfigJson.TryReadNumber(wire.ClientId, out var clientId) || clientId <= 0;
        if (numberless || string.IsNullOrEmpty(wire.Username))
        {
            throw new IspConfigApiException(IspConfigFailure.NotAnApiReply);
        }

        IspConfigJson.TryReadNumber(wire.TemplateMaster, out var packageId);
        IspConfigJson.TryReadNumber(wire.DefaultWebServer, out var webServerId);
        var locked = wire.Locked == IspConfigFields.Yes;
        return new IspConfigClient(clientId, wire.Username, locked, packageId, webServerId);
    }

    /// <summary>Maps the <c>sys_user</c> row that <c>client_get_by_username</c> answers.</summary>
    /// <param name="wire">The row as the panel printed it.</param>
    /// <returns>
    /// The number of the client the login belongs to, or 0 when the login is no client's (the panel's own
    /// administrator, for example).
    /// </returns>
    /// <exception cref="IspConfigApiException">
    /// The row has no whole number for the client, so it is not a login row.
    /// </exception>
    public static int ToClientId(IspConfigSysUserWire wire)
    {
        return IspConfigJson.TryReadNumber(wire.ClientId, out var clientId)
            ? clientId
            : throw new IspConfigApiException(IspConfigFailure.NotAnApiReply);
    }

    /// <summary>Maps a client template record.</summary>
    /// <param name="wire">The record as the panel printed it.</param>
    /// <returns>The package, or <see langword="null"/> for an additional template, which is not a package.</returns>
    /// <exception cref="IspConfigApiException">A main template has no usable number or name.</exception>
    public static IspConfigPackage? ToPackage(IspConfigTemplateWire wire)
    {
        if (wire.TemplateType != IspConfigFields.MainTemplate)
        {
            return null;
        }

        var numberless = !IspConfigJson.TryReadNumber(wire.TemplateId, out var id) || id <= 0;
        if (numberless || string.IsNullOrEmpty(wire.TemplateName))
        {
            throw new IspConfigApiException(IspConfigFailure.NotAnApiReply);
        }

        return new IspConfigPackage(id, wire.TemplateName);
    }
}
