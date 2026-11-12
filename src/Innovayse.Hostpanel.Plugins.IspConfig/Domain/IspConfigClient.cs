namespace Innovayse.Hostpanel.Plugins.IspConfig.Domain;

/// <summary>
/// What ISPConfig holds for one client, as far as the plugin needs it, read from the client record of
/// <c>client_get</c>. A client is one hosting account.
/// </summary>
/// <param name="ClientId">The panel's number for the client, which every later call names.</param>
/// <param name="Username">The client's user name, which is the provisioning reference.</param>
/// <param name="Locked">
/// <see langword="true"/> when the client is locked, which is how ISPConfig suspends an account.
/// </param>
/// <param name="PackageId">The number of the main client template the client is on, or 0 when it has none.</param>
/// <param name="WebServerId">
/// The number of the web server new sites of the client are placed on, or 0 when the panel gave none.
/// </param>
public sealed record IspConfigClient(int ClientId, string Username, bool Locked, int PackageId, int WebServerId);
