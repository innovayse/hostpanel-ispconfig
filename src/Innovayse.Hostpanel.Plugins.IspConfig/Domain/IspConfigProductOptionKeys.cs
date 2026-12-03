namespace Innovayse.Hostpanel.Plugins.IspConfig.Domain;

/// <summary>
/// The names of the per product choices the plugin reads from <c>ProductOptions</c> of a create. The host stores them
/// next to the package, so one package can be sold with different site limits and placement. Every key is optional; a
/// missing key leaves the plugin's documented default, and a key the plugin does not know is ignored.
/// </summary>
public static class IspConfigProductOptionKeys
{
    /// <summary>The disk quota of the site in megabytes; <c>-1</c> leaves the limit to the client template.</summary>
    public const string DiskQuotaMb = "diskQuotaMb";

    /// <summary>The traffic quota of the site in megabytes per month; <c>-1</c> leaves the limit to the client template.</summary>
    public const string TrafficQuotaMb = "trafficQuotaMb";

    /// <summary>The address the site listens on: <c>*</c> for every address of the server, or one IP address.</summary>
    public const string IpAddress = "ipAddress";

    /// <summary>Whether PHP is on for the site: <c>y</c> or <c>n</c>.</summary>
    public const string Php = "php";

    /// <summary>Whether the site gets a Let's Encrypt certificate (which also switches TLS on): <c>y</c> or <c>n</c>.</summary>
    public const string LetsEncrypt = "letsEncrypt";

    /// <summary>The language of the panel for the new client: two lower case letters such as <c>en</c>.</summary>
    public const string Language = "language";

    /// <summary>The theme of the panel for the new client, such as <c>default</c>.</summary>
    public const string Theme = "theme";

    /// <summary>The number of the web server the site is placed on, instead of the client's default web server.</summary>
    public const string WebServerId = "webServerId";

    /// <summary>The number of the reseller client the new client is placed under.</summary>
    public const string ResellerId = "resellerId";
}
