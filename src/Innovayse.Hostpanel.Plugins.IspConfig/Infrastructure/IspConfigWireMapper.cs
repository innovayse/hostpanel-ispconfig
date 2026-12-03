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
    /// <summary>The number of bytes in a kilobyte, the unit of the disk reading.</summary>
    private const long BytesPerKilobyte = 1024;

    /// <summary>The number of bytes in a megabyte, the unit of every quota the panel keeps.</summary>
    private const long BytesPerMegabyte = 1024 * 1024;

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

        return new IspConfigPackage(id, wire.TemplateName)
        {
            DiskLimitMb = ToLimit(wire.LimitWebQuota),
            TrafficLimitMb = ToLimit(wire.LimitTrafficQuota),
            MailboxesLimit = ToCount(wire.LimitMailbox),
            DatabasesLimit = ToCount(wire.LimitDatabase),
            DomainsLimit = ToCount(wire.LimitWebDomain),
        };
    }

    /// <summary>Maps the disk and traffic figures of a client's web sites to one reading.</summary>
    /// <param name="sites">The site records <c>quota_get_by_user</c> answered; empty for a client with no site.</param>
    /// <param name="traffic">The traffic entries <c>trafficquota_get_by_user</c> answered, one per host name.</param>
    /// <returns>
    /// The reading in bytes. Disk and traffic used are sums over the sites; a limit is a sum too, and is absent as soon
    /// as one site has none, because the account is then not capped.
    /// </returns>
    public static IspConfigUsageReading ToUsage(
        IReadOnlyList<IspConfigQuotaWire> sites,
        IReadOnlyList<IspConfigTrafficWire> traffic)
    {
        long? diskUsed = null;
        foreach (var site in sites)
        {
            if (IspConfigJson.TryReadSigned(site.Used, out var kilobytes) && kilobytes >= 0)
            {
                diskUsed = (diskUsed ?? 0) + (kilobytes * BytesPerKilobyte);
            }
        }

        long? bandwidthUsed = null;
        if (sites.Count > 0)
        {
            // A host name without a row of traffic this month has sent nothing, which is a reading of zero.
            bandwidthUsed = 0;
            foreach (var entry in traffic)
            {
                if (IspConfigJson.TryReadSigned(entry.ThisMonth, out var bytes) && bytes >= 0)
                {
                    bandwidthUsed += bytes;
                }
            }
        }

        return new IspConfigUsageReading(
            diskUsed,
            SumLimits(sites.Select(site => site.HdQuota).ToList()),
            bandwidthUsed,
            SumLimits(sites.Select(site => site.TrafficQuota).ToList()));
    }

    /// <summary>Adds up the quotas of several sites, in megabytes, into bytes.</summary>
    /// <param name="quotas">One quota text per site.</param>
    /// <returns>The sum in bytes, or <see langword="null"/> when there is no site or one site is unlimited.</returns>
    private static long? SumLimits(IReadOnlyList<string?> quotas)
    {
        if (quotas.Count == 0)
        {
            return null;
        }

        long total = 0;
        foreach (var quota in quotas)
        {
            // Zero and a negative number both mean no cap of the site's own in ISPConfig, and so does a missing value.
            if (!IspConfigJson.TryReadSigned(quota, out var megabytes) || megabytes <= 0)
            {
                return null;
            }

            total += megabytes * BytesPerMegabyte;
        }

        return total;
    }

    /// <summary>Reads a template limit that counts megabytes or things; <c>-1</c> and anything unreadable are no limit.</summary>
    /// <param name="text">The member as the panel printed it.</param>
    /// <returns>The limit, or <see langword="null"/>.</returns>
    private static long? ToLimit(string? text)
    {
        return IspConfigJson.TryReadSigned(text, out var value) && value > 0 ? value : null;
    }

    /// <summary>Reads a template limit that counts things.</summary>
    /// <param name="text">The member as the panel printed it.</param>
    /// <returns>The limit, or <see langword="null"/> when it is unlimited, unreadable or too large.</returns>
    private static int? ToCount(string? text)
    {
        return ToLimit(text) is { } value and <= int.MaxValue ? (int)value : null;
    }
}
