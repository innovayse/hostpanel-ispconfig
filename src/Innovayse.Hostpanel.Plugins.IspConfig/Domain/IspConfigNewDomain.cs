namespace Innovayse.Hostpanel.Plugins.IspConfig.Domain;

/// <summary>Everything ISPConfig needs to add the primary web site of a client.</summary>
/// <param name="WebServerId">The number of the web server the site is placed on.</param>
/// <param name="Domain">The domain name of the site; already checked by <see cref="IspConfigDomains"/>.</param>
public sealed record IspConfigNewDomain(int WebServerId, string Domain)
{
    /// <summary>Gets the limits and settings of the site; the defaults when the product sets none.</summary>
    public IspConfigSiteOptions Options { get; init; } = IspConfigSiteOptions.Defaults;
}
