using Innovayse.Hostpanel.Plugins.IspConfig.Domain;
using Innovayse.Hostpanel.Plugins.IspConfig.Domain.Enums;
using Innovayse.Hostpanel.Plugins.IspConfig.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.IspConfig.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.IspConfig.Infrastructure.Dtos;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Infrastructure;

/// <summary>The one place the panel's record shapes become the plugin's own types; nothing of a wire type leaves Infrastructure.</summary>
internal static class IspConfigWireMapper
{
    /// <summary>Maps a client record.</summary>
    /// <param name="wire">The record as the panel printed it.</param>
    /// <returns>The client. A missing template or web server number reads as 0, which means none.</returns>
    /// <exception cref="IspConfigApiException">The record has no usable client number or user name, so it is not a client record.</exception>
    public static IspConfigClient ToClient(IspConfigClientWire wire)
    {
        if (!IspConfigJson.TryReadNumber(wire.ClientId, out var clientId) || clientId <= 0 || string.IsNullOrEmpty(wire.Username))
        {
            throw new IspConfigApiException(IspConfigFailure.NotAnApiReply);
        }

        IspConfigJson.TryReadNumber(wire.TemplateMaster, out var packageId);
        IspConfigJson.TryReadNumber(wire.DefaultWebServer, out var webServerId);
        return new IspConfigClient(clientId, wire.Username, wire.Locked == IspConfigFields.Yes, packageId, webServerId);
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

        if (!IspConfigJson.TryReadNumber(wire.TemplateId, out var id) || id <= 0 || string.IsNullOrEmpty(wire.TemplateName))
        {
            throw new IspConfigApiException(IspConfigFailure.NotAnApiReply);
        }

        return new IspConfigPackage(id, wire.TemplateName);
    }
}
