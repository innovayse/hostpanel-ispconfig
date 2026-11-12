namespace Innovayse.Hostpanel.Plugins.IspConfig.Domain.Exceptions;

/// <summary>
/// The server the host saved cannot be called: it has no remote user, no password, or an address or port that is not
/// usable. That is a wrong server setting, not an outcome for one account, so it is raised for every operation and no
/// request is made; the connection test reports it as not configured. The message never holds a value of the server.
/// </summary>
public sealed class IspConfigNotConfiguredException : Exception
{
    /// <summary>Initializes the exception.</summary>
    public IspConfigNotConfiguredException()
        : base("The saved ISPConfig server has no usable remote user, password, address or port.")
    {
    }
}
