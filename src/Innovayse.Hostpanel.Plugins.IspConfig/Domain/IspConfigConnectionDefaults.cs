namespace Innovayse.Hostpanel.Plugins.IspConfig.Domain;

/// <summary>The numbers an ISPConfig server address is built from when the host saved nothing more specific.</summary>
public static class IspConfigConnectionDefaults
{
    /// <summary>
    /// The port the ISPConfig control panel and its remote API answer on unless the administrator moved it; the host
    /// never guesses a port for a plugin.
    /// </summary>
    public const int Port = 8080;

    /// <summary>The lowest TCP port a server address may carry.</summary>
    public const int MinPort = 1;

    /// <summary>The highest TCP port a server address may carry.</summary>
    public const int MaxPort = 65535;
}
