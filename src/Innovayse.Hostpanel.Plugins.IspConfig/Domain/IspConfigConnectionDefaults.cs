namespace Innovayse.Hostpanel.Plugins.IspConfig.Domain;

/// <summary>The number an ISPConfig server address is built from when the host saved nothing more specific.</summary>
public static class IspConfigConnectionDefaults
{
    /// <summary>
    /// The port the ISPConfig control panel and its remote API answer on unless the administrator moved it; the host
    /// never guesses a port for a plugin.
    /// </summary>
    public const int Port = 8080;
}
