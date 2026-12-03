using System.Globalization;
using Hostpanel.Sdk.Base;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Hostpanel.Sdk.Plugins.Results;
using Innovayse.Hostpanel.Plugins.IspConfig.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.IspConfig.Domain;
using Innovayse.Hostpanel.Plugins.IspConfig.Domain.Enums;
using Innovayse.Hostpanel.Plugins.IspConfig.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.IspConfig.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Application;

/// <summary>
/// The ISPConfig control panel as a Hostpanel provisioning plugin (<see cref="IProvisioningPanelPlugin"/>). One
/// instance serves every ISPConfig server: each call carries its server, and the plugin keeps no state between calls.
/// A hosting account is an ISPConfig client with one web site, and the client's user name is the provisioning
/// reference, which the host chooses and stores before the first create. Every operation opens one session on the
/// server and signs out of it again, also when the work failed.
/// </summary>
/// <remarks>
/// <para>
/// A refusal is an outcome only when the panel clearly and finally refused. A server that cannot be called, or that
/// does not accept the saved remote user, is a wrong setting and throws a typed exception, and so does every failure
/// that leaves the outcome open (the panel could not be reached, did not answer in time, answered something that is not
/// its remote API, or answered a fault this plugin does not know), so the host retries. Refusal reasons come from the
/// plugin's own checks of its input and from the kind of fault the panel reports, which the plugin places only by the
/// fixed texts of the panel's source and never by the rest of a sentence that can echo what the caller sent.
/// </para>
/// <para>
/// ISPConfig has no function that issues a sign in link, so single sign on is answered as not supported and nothing is
/// sent for it. Usage is read from <c>quota_get_by_user</c> and <c>trafficquota_get_by_user</c>.
/// </para>
/// </remarks>
public sealed class IspConfigProvisioningProvider : ProvisioningProviderBase, IProvisioningPanelLoginPlugin, IProvisioningPanelPackagesPlugin
{
    /// <summary>The plugin id as declared in plugin.json.</summary>
    public const string PluginId = "ispconfig";

    /// <summary>
    /// How many accounts one page of <see cref="ListAccountsAsync"/> holds; each costs one request for its record.
    /// </summary>
    public const int AccountsPerPage = 50;

    /// <summary>The number of bytes in a megabyte, the unit of the quotas of a client template.</summary>
    private const long BytesPerMegabyte = 1024 * 1024;

    /// <summary>The door to the servers, which opens one session per operation.</summary>
    private readonly IIspConfigGateway _gateway;

    /// <summary>The clock that stamps the moment a usage figure was read.</summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>Initializes the provider; called by the plugin activator through its one public constructor.</summary>
    /// <param name="configuration">The configuration the host composed; it holds no server data.</param>
    /// <param name="logger">Structured logger.</param>
    /// <param name="transport">The host's transport, which creates the client every panel request is sent on.</param>
    public IspConfigProvisioningProvider(
        IConfiguration configuration,
        ILogger<IspConfigProvisioningProvider> logger,
        IPanelTransport transport)
        : this(configuration, logger, transport, TimeProvider.System)
    {
    }

    /// <summary>Initializes the provider with a clock the caller controls.</summary>
    /// <param name="configuration">The configuration the host composed; it holds no server data.</param>
    /// <param name="logger">Structured logger.</param>
    /// <param name="transport">The host's transport, which creates the client every panel request is sent on.</param>
    /// <param name="timeProvider">The clock the answer deadline and the sign out limit run on.</param>
    internal IspConfigProvisioningProvider(
        IConfiguration configuration,
        ILogger<IspConfigProvisioningProvider> logger,
        IPanelTransport transport,
        TimeProvider timeProvider)
        : base(PluginId, configuration, logger)
    {
        _gateway = new IspConfigGateway(transport, timeProvider, Logger);
        _timeProvider = timeProvider;
    }

    /// <inheritdoc/>
    public async Task<PanelCreateResult> CreateAccountAsync(PanelCreateAccountContext context, CancellationToken ct)
    {
        if (InputRefusal(context, out var email) is { } invalid)
        {
            Logger.LogWarning(
                "ISPConfig refused the create of service {ServiceId}: an input is not acceptable ({Reason}).",
                context.Service.ServiceId,
                invalid);
            return PanelCreateResult.Refused(invalid);
        }

        // A choice of the product the panel would misread is refused like any other input, before anything is sent.
        if (!IspConfigSiteOptions.TryParse(context.ProductOptions, out var options))
        {
            Logger.LogWarning(
                "ISPConfig refused the create of service {ServiceId}: a product option is not acceptable.",
                context.Service.ServiceId);
            return PanelCreateResult.Refused(PanelRefusalReason.Other);
        }

        await using var session = await _gateway.OpenSessionAsync(context.Server, ct);

        // The user name is the key of the create: an account that is already there, finished or half finished, is
        // completed and never created again, and the package is not looked at, so a package that has since left the
        // list cannot turn a repeat into a refusal.
        var existing = await session.FindClientAsync(context.Username, ct);
        if (existing.TryGet(out var client))
        {
            return await CompleteExistingAsync(session, client, context, options, ct);
        }

        if (existing.TryGetRefusal(out var denied))
        {
            return PanelCreateResult.Refused(denied);
        }

        var packages = await session.ListPackagesAsync(ct);
        if (!packages.TryGet(out var offered, out var listing))
        {
            return PanelCreateResult.Refused(listing);
        }

        var package = FindPackage(offered, context.Package.Name);
        if (package is null)
        {
            return PanelCreateResult.Refused(PanelRefusalReason.PackageUnknown);
        }

        var newClient = new IspConfigNewClient(
            context.Username,
            context.Password,
            ContactName(context),
            email,
            package.Id)
        {
            Options = options,
        };
        var added = await session.AddClientAsync(newClient, ct);
        if (!added.TryGet(out var clientId, out var refusal))
        {
            // A concurrent attempt may have won: a refusal is only final when the account is still not there.
            var winner = await session.FindClientAsync(context.Username, ct);
            if (winner.TryGet(out var concurrent))
            {
                return await CompleteExistingAsync(session, concurrent, context, options, ct);
            }

            Logger.LogWarning(
                "ISPConfig refused to create the account of service {ServiceId} ({Reason}).",
                context.Service.ServiceId,
                refusal);
            return PanelCreateResult.Refused(refusal);
        }

        var created = await session.GetClientAsync(clientId, ct);
        if (!created.TryGet(out var createdClient))
        {
            throw new IspConfigApiException(IspConfigFailure.Inconsistent);
        }

        var domain = new IspConfigNewDomain(createdClient.WebServerId, context.DomainName) { Options = options };
        var site = await session.AddDomainAsync(clientId, domain, ct);
        if (site.TryGetRefusal(out var siteRefusal))
        {
            await RemoveHalfAccountAsync(session, clientId, ct);
            Logger.LogWarning(
                "ISPConfig refused the web site of service {ServiceId} ({Reason}).",
                context.Service.ServiceId,
                siteRefusal);
            return PanelCreateResult.Refused(siteRefusal);
        }

        Logger.LogInformation(
            "ISPConfig account created for service {ServiceId} on server {ServerId}.",
            context.Service.ServiceId,
            context.Server.ServerId);
        return PanelCreateResult.Created(context.Username, session.ControlPanelUrl);
    }

    /// <inheritdoc/>
    public Task<PanelActionResult> SuspendAccountAsync(PanelSuspendContext context, CancellationToken ct)
    {
        return SetSuspendedAsync(context.Server, context.Service, true, ct);
    }

    /// <inheritdoc/>
    public Task<PanelActionResult> UnsuspendAccountAsync(PanelAccountContext context, CancellationToken ct)
    {
        return SetSuspendedAsync(context.Server, context.Service, false, ct);
    }

    /// <inheritdoc/>
    public async Task<PanelActionResult> TerminateAccountAsync(PanelTerminateContext context, CancellationToken ct)
    {
        // A reference that cannot be a user name names no account the panel could hold, and no account is the wanted
        // state.
        if (!IspConfigUsernames.IsValid(context.Service.ProvisioningRef))
        {
            return PanelActionResult.AlreadyDone();
        }

        await using var session = await _gateway.OpenSessionAsync(context.Server, ct);
        var lookup = await session.FindClientAsync(context.Service.ProvisioningRef, ct);
        if (!lookup.TryGet(out var client))
        {
            return lookup.TryGetRefusal(out var denied)
                ? PanelActionResult.Refused(denied)
                : PanelActionResult.AlreadyDone();
        }

        var deleted = await session.DeleteClientAsync(client.ClientId, ct);
        if (deleted.Outcome == IspConfigOutcome.Accepted)
        {
            Logger.LogInformation("ISPConfig account of service {ServiceId} terminated.", context.Service.ServiceId);
            return PanelActionResult.Done();
        }

        if (!deleted.TryGetRefusal(out var refusal))
        {
            return PanelActionResult.AlreadyDone();
        }

        // A refused delete is only a failure when the account is still there.
        var after = await session.FindClientAsync(client.Username, ct);
        return after.TryGet(out _) ? PanelActionResult.Refused(refusal) : PanelActionResult.AlreadyDone();
    }

    /// <inheritdoc/>
    public async Task<PanelActionResult> ChangePackageAsync(PanelChangePackageContext context, CancellationToken ct)
    {
        if (!IspConfigUsernames.IsValid(context.Service.ProvisioningRef))
        {
            return PanelActionResult.NotFound();
        }

        if (!IspConfigInputRules.IsSendable(context.Package.Name))
        {
            return PanelActionResult.Refused(PanelRefusalReason.PackageUnknown);
        }

        return await OnClientAsync(
            context.Server,
            context.Service.ProvisioningRef,
            async (session, client) =>
            {
                // ISPConfig keeps the number of a template on the client, not its name, so the list is read to turn
                // the name into the number the account is compared with.
                var packages = await session.ListPackagesAsync(ct);
                if (!packages.TryGet(out var offered, out var listing))
                {
                    return PanelActionResult.Refused(listing);
                }

                var wanted = FindPackage(offered, context.Package.Name);
                if (wanted is null)
                {
                    return PanelActionResult.Refused(PanelRefusalReason.PackageUnknown);
                }

                if (client.PackageId == wanted.Id)
                {
                    return PanelActionResult.AlreadyDone();
                }

                return ToActionResult(await session.SetPackageAsync(client.ClientId, wanted.Id, ct));
            },
            ct);
    }

    /// <inheritdoc/>
    public async Task<PanelActionResult> ChangePasswordAsync(PanelChangePasswordContext context, CancellationToken ct)
    {
        if (!IspConfigUsernames.IsValid(context.Service.ProvisioningRef))
        {
            return PanelActionResult.NotFound();
        }

        if (!IspConfigInputRules.IsSendable(context.NewPassword))
        {
            return PanelActionResult.Refused(PanelRefusalReason.PasswordRejected);
        }

        return await OnClientAsync(
            context.Server,
            context.Service.ProvisioningRef,
            async (session, client) =>
                ToActionResult(await session.SetPasswordAsync(client.ClientId, context.NewPassword, ct)),
            ct);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// ISPConfig's remote API has no function that issues a sign in link, so nothing is sent and no link is made up.
    /// </remarks>
    public Task<PanelSsoResult> CreateSsoLinkAsync(PanelSsoContext context, CancellationToken ct)
    {
        return ct.IsCancellationRequested
            ? Task.FromCanceled<PanelSsoResult>(ct)
            : Task.FromResult(PanelSsoResult.NotSupported());
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The details are the client's user name, the first site of the account, the server's address and the address of
    /// the panel's login page. ISPConfig never reveals a password, so none is returned. The site is read the way the
    /// create reads it (<c>client_get_groupid</c> and <c>sites_web_domain_get</c>), so a remote user that may run
    /// the create may also read the details.
    /// </remarks>
    public async Task<ValueResult<PanelLoginDetails, PanelRefusalReason>> GetLoginDetailsAsync(
        PanelAccountContext context,
        CancellationToken ct)
    {
        if (!IspConfigUsernames.IsValid(context.Service.ProvisioningRef))
        {
            return ValueResult<PanelLoginDetails, PanelRefusalReason>.NotFound();
        }

        await using var session = await _gateway.OpenSessionAsync(context.Server, ct);
        var lookup = await session.FindClientAsync(context.Service.ProvisioningRef, ct);
        if (!lookup.TryGet(out var client))
        {
            return lookup.TryGetRefusal(out var denied)
                ? ValueResult<PanelLoginDetails, PanelRefusalReason>.Refused(denied)
                : ValueResult<PanelLoginDetails, PanelRefusalReason>.NotFound();
        }

        var domains = await session.ListDomainsAsync(client.ClientId, ct);
        if (domains.TryGetRefusal(out var listing))
        {
            return ValueResult<PanelLoginDetails, PanelRefusalReason>.Refused(listing);
        }

        // A client with no site yet, or with no group the sites could be read through, still has a place to sign in.
        var site = domains.TryGet(out var names) ? names.FirstOrDefault() : null;
        return ValueResult<PanelLoginDetails, PanelRefusalReason>.Done(
            new PanelLoginDetails(client.Username, null, site, context.Server.IpAddress, session.ControlPanelUrl));
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The figures are summed over the client's web sites: the disk space from <c>quota_get_by_user</c> (kilobytes, as
    /// the panel's monitor measures it) and the traffic of the current month from <c>trafficquota_get_by_user</c>
    /// (bytes), with the limits from the same site records (megabytes). The panel measures the disk only periodically,
    /// so a figure it has not measured yet is not reported.
    /// </remarks>
    public async Task<PanelUsageResult> GetUsageAsync(PanelAccountContext context, CancellationToken ct)
    {
        if (!IspConfigUsernames.IsValid(context.Service.ProvisioningRef))
        {
            return PanelUsageResult.NotFound();
        }

        await using var session = await _gateway.OpenSessionAsync(context.Server, ct);
        var lookup = await session.FindClientAsync(context.Service.ProvisioningRef, ct);
        if (!lookup.TryGet(out var client))
        {
            return lookup.TryGetRefusal(out var denied) ? PanelUsageResult.Refused(denied) : PanelUsageResult.NotFound();
        }

        var reading = await session.ReadUsageAsync(client.ClientId, ct);
        if (!reading.TryGet(out var figures, out var refusal))
        {
            return PanelUsageResult.Refused(refusal);
        }

        return PanelUsageResult.Read(new PanelUsage(
            figures.DiskUsedBytes,
            figures.DiskLimitBytes,
            figures.BandwidthUsedBytes,
            figures.BandwidthLimitBytes,
            _timeProvider.GetUtcNow()));
    }

    /// <inheritdoc/>
    public async Task<ValueResult<IReadOnlyList<PanelPackageDetails>, PanelRefusalReason>> ListPackagesAsync(
        PanelListPackagesContext context,
        CancellationToken ct)
    {
        await using var session = await _gateway.OpenSessionAsync(context.Server, ct);
        var listing = await session.ListPackagesAsync(ct);
        if (!listing.TryGet(out var offered, out var refusal))
        {
            return ValueResult<IReadOnlyList<PanelPackageDetails>, PanelRefusalReason>.Refused(refusal);
        }

        // The listing promises a name that is unique, and a template name is not unique in ISPConfig; the first of a
        // name is the one a create by that name picks, so it is the one listed.
        IReadOnlyList<PanelPackageDetails> packages = offered
            .DistinctBy(package => package.Name, StringComparer.Ordinal)
            .Select(ToDetails)
            .ToList();
        return ValueResult<IReadOnlyList<PanelPackageDetails>, PanelRefusalReason>.Done(packages);
    }

    /// <inheritdoc/>
    public async Task<PanelConnectionTestResult> TestConnectionAsync(
        PanelTestConnectionContext context,
        CancellationToken ct)
    {
        try
        {
            await using var session = await _gateway.OpenSessionAsync(context.Server, ct);
            var clients = await session.ListClientIdsAsync(ct);
            if (clients.TryGet(out var ids, out var refusal))
            {
                return PanelConnectionTestResult.Connected(await ReadVersionAsync(session, ct), ids.Count);
            }

            // A remote user that signs in but may not list clients cannot run this plugin's operations, which is a
            // failed authentication; any other refusal means the panel did not answer as the remote API does.
            var outcome = refusal == PanelRefusalReason.AccessDenied
                ? PanelConnectionOutcome.AuthenticationFailed
                : PanelConnectionOutcome.Unreachable;
            return PanelConnectionTestResult.Failed(outcome);
        }
        catch (IspConfigNotConfiguredException)
        {
            return PanelConnectionTestResult.Failed(PanelConnectionOutcome.NotConfigured);
        }
        catch (IspConfigAccessRejectedException)
        {
            return PanelConnectionTestResult.Failed(PanelConnectionOutcome.AuthenticationFailed);
        }
        catch (IspConfigApiException failure)
        {
            // Finding out that the panel cannot be reached is this operation's purpose, so it answers instead of
            // throwing.
            Logger.LogWarning(
                "ISPConfig connection test failed for server {ServerId} ({Failure}).",
                context.Server.ServerId,
                failure.Failure);
            return PanelConnectionTestResult.Failed(PanelConnectionOutcome.Unreachable);
        }
    }

    /// <inheritdoc/>
    public async Task<PanelAccountListResult> ListAccountsAsync(PanelListAccountsContext context, CancellationToken ct)
    {
        var after = 0;
        if (context.Cursor is not null
            && !int.TryParse(context.Cursor, NumberStyles.None, CultureInfo.InvariantCulture, out after))
        {
            throw new ArgumentException("The cursor was not issued by this plugin.", nameof(context));
        }

        await using var session = await _gateway.OpenSessionAsync(context.Server, ct);
        var clients = await session.ListClientIdsAsync(ct);
        if (!clients.TryGet(out var ids, out var listing))
        {
            return PanelAccountListResult.Refused(listing);
        }

        // The cursor is the number of the last client of the previous page, so the listing stays complete and free of
        // repeats even when accounts are created or removed between two pages.
        var window = ids.Where(id => id > after).Distinct().Order().Take(AccountsPerPage + 1).ToList();
        var page = window.Take(AccountsPerPage).ToList();

        var packages = await session.ListPackagesAsync(ct);
        if (!packages.TryGet(out var offered, out var packaging))
        {
            return PanelAccountListResult.Refused(packaging);
        }

        var accounts = new List<PanelAccount>(page.Count);
        foreach (var id in page)
        {
            var lookup = await session.GetClientAsync(id, ct);
            if (lookup.TryGetRefusal(out var denied))
            {
                return PanelAccountListResult.Refused(denied);
            }

            // An account removed since the listing is not a failure of the listing; it is simply no longer there.
            if (lookup.TryGet(out var client))
            {
                var package = offered.FirstOrDefault(candidate => candidate.Id == client.PackageId);
                var status = client.Locked ? PanelAccountStatus.Suspended : PanelAccountStatus.Active;
                accounts.Add(new PanelAccount(client.Username, null, status, package?.Name, session.ControlPanelUrl));
            }
        }

        var next = window.Count > AccountsPerPage ? page[^1].ToString(CultureInfo.InvariantCulture) : null;
        return PanelAccountListResult.Page(accounts, next);
    }

    /// <summary>Reads the panel version for the connection test; a panel that does not tell it is still connected.</summary>
    /// <param name="session">The open session.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The version, or <see langword="null"/>.</returns>
    private async Task<string?> ReadVersionAsync(IIspConfigSession session, CancellationToken ct)
    {
        try
        {
            return await session.ReadVersionAsync(ct);
        }
        catch (IspConfigApiException failure)
        {
            // The version is only for display, so a panel that answers this one call strangely does not fail the test.
            Logger.LogWarning("ISPConfig did not report its version ({Failure}).", failure.Failure);
            return null;
        }
    }

    /// <summary>Turns a client template into the listing entry the host shows, in bytes.</summary>
    /// <param name="package">The template.</param>
    /// <returns>The entry; a limit the template does not set is empty.</returns>
    private static PanelPackageDetails ToDetails(IspConfigPackage package)
    {
        return new PanelPackageDetails(
            package.Name,
            package.DiskLimitMb * BytesPerMegabyte,
            package.TrafficLimitMb * BytesPerMegabyte,
            null,
            package.MailboxesLimit,
            package.DatabasesLimit,
            package.DomainsLimit);
    }

    /// <summary>
    /// Checks the inputs of a create that the panel would misread, each against the reason that fits it, before
    /// anything is sent.
    /// </summary>
    /// <param name="context">The create.</param>
    /// <param name="email">
    /// The client's contact address; a missing address reads as empty, which is not valid, so the value is only used
    /// when no reason comes back.
    /// </param>
    /// <returns>The reason to refuse with, or <see langword="null"/> when every input can be sent.</returns>
    private static PanelRefusalReason? InputRefusal(PanelCreateAccountContext context, out string email)
    {
        email = context.Client.Email ?? string.Empty;
        if (!IspConfigUsernames.IsValid(context.Username))
        {
            return PanelRefusalReason.UsernameInvalid;
        }

        if (!IspConfigInputRules.IsSendable(context.Password))
        {
            return PanelRefusalReason.PasswordRejected;
        }

        if (!IspConfigDomains.IsValid(context.DomainName))
        {
            return PanelRefusalReason.DomainInvalid;
        }

        if (!IspConfigInputRules.IsSendable(context.Package.Name))
        {
            return PanelRefusalReason.PackageUnknown;
        }

        // ISPConfig keeps a contact address for every client, and inventing one would put a made up address on a real
        // account, so a client without a usable address is refused instead. The host's name is optional, and one that
        // cannot be sent is refused rather than changed.
        var nameUnsendable = !string.IsNullOrEmpty(context.Client.Name)
            && !IspConfigInputRules.IsSendable(context.Client.Name);
        return nameUnsendable || !IspConfigEmails.IsValid(email) ? PanelRefusalReason.Other : null;
    }

    /// <summary>
    /// Chooses the contact person's name of a new client: the host's name for the client, or the user name when the
    /// host has none.
    /// </summary>
    /// <param name="context">The create the name is for.</param>
    /// <returns>The name.</returns>
    private static string ContactName(PanelCreateAccountContext context)
    {
        return string.IsNullOrWhiteSpace(context.Client.Name) ? context.Username : context.Client.Name;
    }

    /// <summary>Finds the package with a name among the packages the panel offers.</summary>
    /// <param name="offered">The main client templates of the panel.</param>
    /// <param name="name">The package name the host sent; names are compared exactly.</param>
    /// <returns>The package, or <see langword="null"/> when the panel offers none of that name.</returns>
    private static IspConfigPackage? FindPackage(IReadOnlyList<IspConfigPackage> offered, string name)
    {
        return offered.FirstOrDefault(candidate => string.Equals(candidate.Name, name, StringComparison.Ordinal));
    }

    /// <summary>
    /// Answers the existing account of a create that found its user name already taken, and finishes it when an
    /// earlier attempt stopped before the web site.
    /// </summary>
    /// <param name="session">The open session.</param>
    /// <param name="client">The client the user name belongs to.</param>
    /// <param name="context">The create being repeated.</param>
    /// <param name="options">The product's choices for the site, used when the site still has to be added.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// <c>AlreadyApplied</c> with the reference and the account's domain, so the host can tell its own earlier attempt
    /// from a stranger's account; or a refusal when the panel does not let the account be read or finished.
    /// </returns>
    /// <exception cref="IspConfigApiException">The account disappeared while it was being finished.</exception>
    private static async Task<PanelCreateResult> CompleteExistingAsync(
        IIspConfigSession session,
        IspConfigClient client,
        PanelCreateAccountContext context,
        IspConfigSiteOptions options,
        CancellationToken ct)
    {
        var domains = await session.ListDomainsAsync(client.ClientId, ct);
        if (domains.TryGetRefusal(out var listing))
        {
            return PanelCreateResult.Refused(listing);
        }

        if (domains.TryGet(out var names) && names.Count > 0)
        {
            return PanelCreateResult.AlreadyExists(client.Username, names[0], session.ControlPanelUrl);
        }

        var domain = new IspConfigNewDomain(client.WebServerId, context.DomainName) { Options = options };
        var site = await session.AddDomainAsync(client.ClientId, domain, ct);
        return site.TryGetRefusal(out var refusal)
            ? PanelCreateResult.Refused(refusal)
            : PanelCreateResult.AlreadyExists(client.Username, context.DomainName, session.ControlPanelUrl);
    }

    /// <summary>
    /// Removes the client a create made when the panel then refused its web site, so a refused create leaves no half
    /// account behind.
    /// </summary>
    /// <param name="session">The open session.</param>
    /// <param name="clientId">The number of the client this very call created.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <exception cref="IspConfigApiException">
    /// The client could not be removed, so what the panel holds is not known.
    /// </exception>
    private static async Task RemoveHalfAccountAsync(IIspConfigSession session, int clientId, CancellationToken ct)
    {
        var removed = await session.DeleteClientAsync(clientId, ct);
        if (removed.TryGetRefusal(out _))
        {
            throw new IspConfigApiException(IspConfigFailure.Inconsistent);
        }
    }

    /// <summary>
    /// Turns the result of a write on a client into the answer of an operation that returns nothing else.
    /// </summary>
    /// <param name="result">What the panel answered.</param>
    /// <returns><c>Succeeded</c> or a refusal with its reason.</returns>
    private static PanelActionResult ToActionResult(IspConfigCommandResult result)
    {
        return result.TryGetRefusal(out var reason) ? PanelActionResult.Refused(reason) : PanelActionResult.Done();
    }

    /// <summary>
    /// Runs an operation on an account the panel holds. A server that cannot be called or a remote user the panel
    /// refuses is raised, a read the panel refuses ends as a refusal, and an account the panel does not hold ends as
    /// <c>NotFound</c>.
    /// </summary>
    /// <param name="server">The server the account lives on.</param>
    /// <param name="username">The account's user name, already checked by <see cref="IspConfigUsernames"/>.</param>
    /// <param name="act">The operation itself, given the open session and the client.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The operation's answer.</returns>
    private async Task<PanelActionResult> OnClientAsync(
        PanelServerConnection server,
        string username,
        Func<IIspConfigSession, IspConfigClient, Task<PanelActionResult>> act,
        CancellationToken ct)
    {
        await using var session = await _gateway.OpenSessionAsync(server, ct);
        var lookup = await session.FindClientAsync(username, ct);
        if (lookup.TryGet(out var client))
        {
            return await act(session, client);
        }

        return lookup.TryGetRefusal(out var denied) ? PanelActionResult.Refused(denied) : PanelActionResult.NotFound();
    }

    /// <summary>
    /// Moves an account to the locked or the active state, and leaves it alone when it is there already.
    /// </summary>
    /// <param name="server">The server the account lives on.</param>
    /// <param name="service">The service and its account reference.</param>
    /// <param name="suspended"><see langword="true"/> to suspend, <see langword="false"/> to unsuspend.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns><c>Succeeded</c>, <c>AlreadyApplied</c>, <c>NotFound</c> or a refusal.</returns>
    private async Task<PanelActionResult> SetSuspendedAsync(
        PanelServerConnection server,
        PanelService service,
        bool suspended,
        CancellationToken ct)
    {
        if (!IspConfigUsernames.IsValid(service.ProvisioningRef))
        {
            return PanelActionResult.NotFound();
        }

        return await OnClientAsync(
            server,
            service.ProvisioningRef,
            async (session, client) =>
            {
                // The state is the client's own record, read before anything is written.
                if (client.Locked == suspended)
                {
                    return PanelActionResult.AlreadyDone();
                }

                var changed = await session.SetLockedAsync(client.ClientId, suspended, ct);
                if (!changed.TryGetRefusal(out var refusal))
                {
                    return ToActionResult(changed);
                }

                // The answer may have been a refusal although the panel did it: read the state again before refusing.
                var after = await session.FindClientAsync(client.Username, ct);
                if (after.TryGet(out var current))
                {
                    return current.Locked == suspended
                        ? PanelActionResult.AlreadyDone()
                        : PanelActionResult.Refused(refusal);
                }

                return after.TryGetRefusal(out _) ? PanelActionResult.Refused(refusal) : PanelActionResult.NotFound();
            },
            ct);
    }
}
