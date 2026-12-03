using Innovayse.Hostpanel.Plugins.IspConfig.Domain;
using Innovayse.Hostpanel.Plugins.IspConfig.Domain.Exceptions;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Application.Interfaces;

/// <summary>
/// The calls the plugin makes to one ISPConfig server inside one signed in session, in the plugin's own terms. A clear
/// and final refusal of the panel comes back as a refused result; a failure that leaves the outcome unknown (the panel
/// could not be reached, answered something that is not its remote API, or answered a fault the plugin does not know)
/// is an <see cref="IspConfigApiException"/>. Disposing the session signs out; the sign out never throws.
/// </summary>
public interface IIspConfigSession : IAsyncDisposable
{
    /// <summary>Gets the address of the panel's login page: a plain address that carries no session or token.</summary>
    string ControlPanelUrl { get; }

    /// <summary>
    /// Reads the client of a user name: the panel names the client for the login, and the client record itself is then
    /// read by its number, so the state is the client's own and not the login's.
    /// </summary>
    /// <param name="username">The client's user name.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The client, no such client, or a refusal.</returns>
    Task<IspConfigLookup<IspConfigClient>> FindClientAsync(string username, CancellationToken ct);

    /// <summary>Reads the client of a number.</summary>
    /// <param name="clientId">The panel's number for the client.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The client, no such client, or a refusal.</returns>
    Task<IspConfigLookup<IspConfigClient>> GetClientAsync(int clientId, CancellationToken ct);

    /// <summary>Lists the numbers of every client the remote user may see.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The client numbers in the order the panel gave them, or a refusal.</returns>
    Task<IspConfigReply<IReadOnlyList<int>>> ListClientIdsAsync(CancellationToken ct);

    /// <summary>Lists the main client templates, which are the packages.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The packages, or a refusal.</returns>
    Task<IspConfigReply<IReadOnlyList<IspConfigPackage>>> ListPackagesAsync(CancellationToken ct);

    /// <summary>Lists the domain names of the web sites a client owns.</summary>
    /// <param name="clientId">The panel's number for the client.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The domain names, no such client, or a refusal.</returns>
    Task<IspConfigLookup<IReadOnlyList<string>>> ListDomainsAsync(int clientId, CancellationToken ct);

    /// <summary>
    /// Reads the disk and traffic figures of the web sites of a client (<c>quota_get_by_user</c> and
    /// <c>trafficquota_get_by_user</c>).
    /// </summary>
    /// <param name="clientId">The panel's number for the client.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The reading in bytes, or a refusal.</returns>
    Task<IspConfigReply<IspConfigUsageReading>> ReadUsageAsync(int clientId, CancellationToken ct);

    /// <summary>Reads the version of the ISPConfig installation.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The version text, or <see langword="null"/> when the remote user may not read it or the panel gave none.</returns>
    Task<string?> ReadVersionAsync(CancellationToken ct);

    /// <summary>Adds a client.</summary>
    /// <param name="client">The client to add.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The number the panel gave the client, or a refusal.</returns>
    Task<IspConfigReply<int>> AddClientAsync(IspConfigNewClient client, CancellationToken ct);

    /// <summary>Adds the primary web site of a client.</summary>
    /// <param name="clientId">The panel's number for the client.</param>
    /// <param name="domain">The site to add.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Accepted or the refusal.</returns>
    Task<IspConfigCommandResult> AddDomainAsync(int clientId, IspConfigNewDomain domain, CancellationToken ct);

    /// <summary>Locks or unlocks a client. The call sets a target state, it does not toggle.</summary>
    /// <param name="clientId">The panel's number for the client.</param>
    /// <param name="locked"><see langword="true"/> to lock the client, <see langword="false"/> to unlock it.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Accepted or the refusal.</returns>
    Task<IspConfigCommandResult> SetLockedAsync(int clientId, bool locked, CancellationToken ct);

    /// <summary>Sets the password of a client.</summary>
    /// <param name="clientId">The panel's number for the client.</param>
    /// <param name="password">The new password. Secret.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Accepted or the refusal.</returns>
    Task<IspConfigCommandResult> SetPasswordAsync(int clientId, string password, CancellationToken ct);

    /// <summary>Moves a client to another main client template.</summary>
    /// <param name="clientId">The panel's number for the client.</param>
    /// <param name="packageId">The number of the template to move to.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Accepted or the refusal.</returns>
    Task<IspConfigCommandResult> SetPackageAsync(int clientId, int packageId, CancellationToken ct);

    /// <summary>Deletes a client together with every site, mailbox and other record it owns.</summary>
    /// <param name="clientId">The panel's number for the client.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Accepted or the refusal.</returns>
    Task<IspConfigCommandResult> DeleteClientAsync(int clientId, CancellationToken ct);
}
