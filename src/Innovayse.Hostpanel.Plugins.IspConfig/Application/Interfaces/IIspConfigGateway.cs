using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.IspConfig.Domain.Exceptions;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Application.Interfaces;

/// <summary>
/// The door to the ISPConfig servers: it opens one signed in session on the server of a call. ISPConfig's remote API
/// signs in with a remote user and answers a session id that every later call carries, so a call never runs without a
/// session.
/// </summary>
public interface IIspConfigGateway
{
    /// <summary>
    /// Signs in on a server and returns the session. Disposing the session signs out again, also when the work failed.
    /// </summary>
    /// <param name="server">
    /// The server the host saved: host name, optional port, the HTTPS setting, the remote user and its password (the
    /// password member, or the API token of a server saved earlier).
    /// </param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The open session; the caller disposes it.</returns>
    /// <exception cref="IspConfigNotConfiguredException">
    /// The server has no usable remote user, password, address or port; nothing was sent.
    /// </exception>
    /// <exception cref="IspConfigAccessRejectedException">The panel refused the remote user and password.</exception>
    /// <exception cref="IspConfigApiException">
    /// The panel could not be reached or did not answer as its remote API does.
    /// </exception>
    Task<IIspConfigSession> OpenSessionAsync(PanelServerConnection server, CancellationToken ct);
}
