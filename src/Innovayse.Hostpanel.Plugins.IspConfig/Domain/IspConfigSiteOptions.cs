using System.Net;
using System.Text.RegularExpressions;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Domain;

/// <summary>
/// The choices a product makes for the account a create makes: the limits and settings of the first web site, the
/// language and theme of the client, the web server and the reseller. They arrive as text in the create's product
/// options (<see cref="IspConfigProductOptionKeys"/>); <see cref="TryParse"/> checks them before anything is sent, so a
/// value the panel would misread never reaches it. The defaults are the values the plugin has always sent.
/// </summary>
public sealed record IspConfigSiteOptions
{
    /// <summary>The quota value that means no limit of the site's own; the client's template sets the limits.</summary>
    public const int Unlimited = -1;

    /// <summary>The address that stands for every address of the server.</summary>
    public const string AnyAddress = "*";

    /// <summary>The language a new client gets unless the product says otherwise.</summary>
    public const string DefaultLanguage = "en";

    /// <summary>The theme a new client gets unless the product says otherwise.</summary>
    public const string DefaultTheme = "default";

    /// <summary>The flag value that switches a setting on.</summary>
    private const string Yes = "y";

    /// <summary>The flag value that switches a setting off.</summary>
    private const string No = "n";

    /// <summary>The largest quota, in megabytes, a product may set; far above any real plan, below the panel's number range.</summary>
    private const int MaxQuotaMb = 100_000_000;

    /// <summary>The shape of a panel language code.</summary>
    private static readonly Regex LanguagePattern = new("^[a-z]{2}$", RegexOptions.CultureInvariant);

    /// <summary>The shape of a panel theme name.</summary>
    private static readonly Regex ThemePattern = new("^[a-z0-9_-]{1,32}$", RegexOptions.CultureInvariant);

    /// <summary>Gets the options a product that sets none gets.</summary>
    public static IspConfigSiteOptions Defaults { get; } = new();

    /// <summary>Gets the disk quota of the site in megabytes, or <see cref="Unlimited"/> for the template's limit.</summary>
    public int DiskQuotaMb { get; init; } = Unlimited;

    /// <summary>Gets the traffic quota of the site in megabytes per month, or <see cref="Unlimited"/> for the template's limit.</summary>
    public int TrafficQuotaMb { get; init; } = Unlimited;

    /// <summary>Gets the address the site listens on: <see cref="AnyAddress"/> or one IP address.</summary>
    public string IpAddress { get; init; } = AnyAddress;

    /// <summary>Gets whether PHP is on for the site.</summary>
    public bool Php { get; init; } = true;

    /// <summary>Gets whether the site gets a Let's Encrypt certificate, which needs TLS on.</summary>
    public bool LetsEncrypt { get; init; }

    /// <summary>Gets the language of the panel for the new client.</summary>
    public string Language { get; init; } = DefaultLanguage;

    /// <summary>Gets the theme of the panel for the new client.</summary>
    public string Theme { get; init; } = DefaultTheme;

    /// <summary>Gets the number of the web server the site is placed on, or <see langword="null"/> for the client's default.</summary>
    public int? WebServerId { get; init; }

    /// <summary>Gets the number of the reseller the client is placed under; 0 means none.</summary>
    public int ResellerId { get; init; }

    /// <summary>Reads the options of a product.</summary>
    /// <param name="values">The product options the host sent, or <see langword="null"/> when the product has none.</param>
    /// <param name="options">The options; the defaults when <paramref name="values"/> sets none.</param>
    /// <returns>
    /// <see langword="false"/> when a key the plugin knows holds a value it cannot use, in which case nothing is sent;
    /// <see langword="true"/> otherwise.
    /// </returns>
    public static bool TryParse(IReadOnlyDictionary<string, string>? values, out IspConfigSiteOptions options)
    {
        options = Defaults;
        if (values is null || values.Count == 0)
        {
            return true;
        }

        var parsed = Defaults;
        if (values.TryGetValue(IspConfigProductOptionKeys.DiskQuotaMb, out var disk))
        {
            if (!TryQuota(disk, out var diskMb))
            {
                return false;
            }

            parsed = parsed with { DiskQuotaMb = diskMb };
        }

        if (values.TryGetValue(IspConfigProductOptionKeys.TrafficQuotaMb, out var traffic))
        {
            if (!TryQuota(traffic, out var trafficMb))
            {
                return false;
            }

            parsed = parsed with { TrafficQuotaMb = trafficMb };
        }

        if (values.TryGetValue(IspConfigProductOptionKeys.IpAddress, out var address))
        {
            if (!IsAddress(address))
            {
                return false;
            }

            parsed = parsed with { IpAddress = address };
        }

        if (values.TryGetValue(IspConfigProductOptionKeys.Php, out var php))
        {
            if (!TryFlag(php, out var phpOn))
            {
                return false;
            }

            parsed = parsed with { Php = phpOn };
        }

        if (values.TryGetValue(IspConfigProductOptionKeys.LetsEncrypt, out var certificate))
        {
            if (!TryFlag(certificate, out var certificateOn))
            {
                return false;
            }

            parsed = parsed with { LetsEncrypt = certificateOn };
        }

        if (values.TryGetValue(IspConfigProductOptionKeys.Language, out var language))
        {
            if (!LanguagePattern.IsMatch(language))
            {
                return false;
            }

            parsed = parsed with { Language = language };
        }

        if (values.TryGetValue(IspConfigProductOptionKeys.Theme, out var theme))
        {
            if (!ThemePattern.IsMatch(theme))
            {
                return false;
            }

            parsed = parsed with { Theme = theme };
        }

        if (values.TryGetValue(IspConfigProductOptionKeys.WebServerId, out var server))
        {
            if (!IspConfigNumbers.TryPositive(server, out var serverId))
            {
                return false;
            }

            parsed = parsed with { WebServerId = serverId };
        }

        if (values.TryGetValue(IspConfigProductOptionKeys.ResellerId, out var reseller))
        {
            if (!IspConfigNumbers.TryPositive(reseller, out var resellerId))
            {
                return false;
            }

            parsed = parsed with { ResellerId = resellerId };
        }

        options = parsed;
        return true;
    }

    /// <summary>Reads a quota in megabytes: <c>-1</c> or a positive whole number up to <see cref="MaxQuotaMb"/>.</summary>
    /// <param name="text">The product option's text.</param>
    /// <param name="quota">The quota.</param>
    /// <returns><see langword="true"/> when the text is a usable quota.</returns>
    private static bool TryQuota(string text, out int quota)
    {
        if (text == "-1")
        {
            quota = Unlimited;
            return true;
        }

        return IspConfigNumbers.TryPositive(text, out quota) && quota <= MaxQuotaMb;
    }

    /// <summary>Reads a <c>y</c> or <c>n</c> flag, exactly.</summary>
    /// <param name="text">The product option's text.</param>
    /// <param name="on">Whether the flag is on.</param>
    /// <returns><see langword="true"/> when the text is <c>y</c> or <c>n</c>.</returns>
    private static bool TryFlag(string text, out bool on)
    {
        on = text == Yes;
        return text is Yes or No;
    }

    /// <summary>Tells whether a text is <see cref="AnyAddress"/> or a literal IP address.</summary>
    /// <param name="text">The product option's text.</param>
    /// <returns><see langword="true"/> for a usable address.</returns>
    private static bool IsAddress(string text)
    {
        // TryParse also accepts shorthand such as "1", so the round trip must give the same text back.
        return text == AnyAddress || (IPAddress.TryParse(text, out var address) && address.ToString() == text);
    }
}
