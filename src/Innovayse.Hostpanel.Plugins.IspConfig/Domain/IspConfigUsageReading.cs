namespace Innovayse.Hostpanel.Plugins.IspConfig.Domain;

/// <summary>
/// The disk and traffic figures of one client, summed over its web sites and converted to bytes. A figure the panel
/// did not report, or a limit that is unlimited on any site, is <see langword="null"/>.
/// </summary>
/// <param name="DiskUsedBytes">The disk space the sites use, or <see langword="null"/> when no site reports it.</param>
/// <param name="DiskLimitBytes">The disk quota of all sites together, or <see langword="null"/> when a site has none.</param>
/// <param name="BandwidthUsedBytes">The traffic of the current month, or <see langword="null"/> when none is reported.</param>
/// <param name="BandwidthLimitBytes">The monthly traffic quota of all sites together, or <see langword="null"/> when a site has none.</param>
public sealed record IspConfigUsageReading(
    long? DiskUsedBytes,
    long? DiskLimitBytes,
    long? BandwidthUsedBytes,
    long? BandwidthLimitBytes);
