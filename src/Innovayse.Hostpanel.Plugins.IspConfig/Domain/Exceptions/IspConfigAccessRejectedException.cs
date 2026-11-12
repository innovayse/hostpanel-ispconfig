using System.Net;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Domain.Exceptions;

/// <summary>
/// The panel does not accept the remote user and password the host saved for the server: the sign in was refused, or
/// the server answered HTTP 401 or 403. That is a wrong server setting, not an outcome for one account, so it is
/// raised for every operation; the connection test reports it as a failed authentication. The message never holds the
/// user or the password.
/// </summary>
public sealed class IspConfigAccessRejectedException : Exception
{
    /// <summary>Initializes the exception for a sign in the panel refused.</summary>
    public IspConfigAccessRejectedException()
        : base("The ISPConfig server did not accept the saved remote user and password.")
    {
    }

    /// <summary>Initializes the exception for an HTTP status that refuses access.</summary>
    /// <param name="status">The HTTP status the server answered.</param>
    public IspConfigAccessRejectedException(HttpStatusCode status)
        : base($"The ISPConfig server refused access (HTTP {(int)status}).")
    {
    }
}
