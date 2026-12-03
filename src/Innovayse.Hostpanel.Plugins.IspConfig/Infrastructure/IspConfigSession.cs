using System.Text.Json;
using System.Text.Json.Nodes;
using Hostpanel.Sdk.Plugins.Enums;
using Innovayse.Hostpanel.Plugins.IspConfig.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.IspConfig.Domain;
using Innovayse.Hostpanel.Plugins.IspConfig.Domain.Enums;
using Innovayse.Hostpanel.Plugins.IspConfig.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.IspConfig.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.IspConfig.Infrastructure.Dtos;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Infrastructure;

/// <summary>
/// One signed in session on an ISPConfig server. The session id is held in a private field and written only into the
/// body of a request: it is never in an address, a log line, an exception or a printed form. Disposing the session
/// signs out, and the sign out runs also when the work failed or was cancelled, on its own time limit so a cancelled
/// call still releases the session.
/// </summary>
internal sealed class IspConfigSession : IIspConfigSession
{
    /// <summary>
    /// How long the sign out may take; it runs after the work, also when the caller's token is already cancelled.
    /// </summary>
    public static readonly TimeSpan SignOutTimeout = TimeSpan.FromSeconds(10);

    /// <summary>Sends the calls and owns the client behind them.</summary>
    private readonly IspConfigRpc _rpc;

    /// <summary>The session id the panel gave at the sign in. Secret.</summary>
    private readonly string _sessionId;

    /// <summary>The clock the sign out limit runs on.</summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Structured logger; it never receives a credential, a session id, a name or a panel sentence.
    /// </summary>
    private readonly ILogger _logger;

    /// <summary>Whether the session was already signed out and released.</summary>
    private bool _released;

    /// <summary>Initializes the session.</summary>
    /// <param name="rpc">Sends the calls; the session takes ownership and releases it when it is disposed.</param>
    /// <param name="controlPanelUrl">The address of the panel's login page.</param>
    /// <param name="sessionId">The session id the panel gave at the sign in. Secret.</param>
    /// <param name="timeProvider">The clock the sign out limit runs on.</param>
    /// <param name="logger">Structured logger.</param>
    public IspConfigSession(
        IspConfigRpc rpc,
        string controlPanelUrl,
        string sessionId,
        TimeProvider timeProvider,
        ILogger logger)
    {
        _rpc = rpc;
        ControlPanelUrl = controlPanelUrl;
        _sessionId = sessionId;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    /// <inheritdoc/>
    public string ControlPanelUrl { get; }

    /// <inheritdoc/>
    public async Task<IspConfigLookup<IspConfigClient>> FindClientAsync(string username, CancellationToken ct)
    {
        // The function answers the login's sys_user row, which names the client but holds none of its fields, so the
        // client record itself is read in a second call.
        var arguments = NewArguments();
        arguments[IspConfigFields.Username] = username;
        var login = await LookupAsync(IspConfigMethods.ClientGetByUsername, arguments, ReadClientId, ct);
        if (!login.TryGet(out var clientId))
        {
            return login.TryGetRefusal(out var refusal)
                ? IspConfigLookup<IspConfigClient>.Refuse(refusal)
                : IspConfigLookup<IspConfigClient>.Missing();
        }

        return await GetClientAsync(clientId, ct);
    }

    /// <inheritdoc/>
    public Task<IspConfigLookup<IspConfigClient>> GetClientAsync(int clientId, CancellationToken ct)
    {
        var arguments = NewArguments();
        arguments[IspConfigFields.ClientId] = clientId;
        return LookupAsync(IspConfigMethods.ClientGet, arguments, ReadClient, ct);
    }

    /// <inheritdoc/>
    public Task<IspConfigReply<IReadOnlyList<int>>> ListClientIdsAsync(CancellationToken ct)
    {
        return ReplyAsync(IspConfigMethods.ClientGetAll, NewArguments(), ReadClientIds, null, ct);
    }

    /// <inheritdoc/>
    public Task<IspConfigReply<IReadOnlyList<IspConfigPackage>>> ListPackagesAsync(CancellationToken ct)
    {
        return ReplyAsync(IspConfigMethods.ClientTemplatesGetAll, NewArguments(), ReadPackages, null, ct);
    }

    /// <inheritdoc/>
    public async Task<IspConfigLookup<IReadOnlyList<string>>> ListDomainsAsync(int clientId, CancellationToken ct)
    {
        var groupArguments = NewArguments();
        groupArguments[IspConfigFields.ClientId] = clientId;
        var group = await LookupAsync(IspConfigMethods.ClientGetGroupId, groupArguments, ReadGroupId, ct);
        if (!group.TryGet(out var groupId))
        {
            return group.TryGetRefusal(out var refusal)
                ? IspConfigLookup<IReadOnlyList<string>>.Refuse(refusal)
                : IspConfigLookup<IReadOnlyList<string>>.Missing();
        }

        var arguments = NewArguments();
        arguments[IspConfigFields.PrimaryId] = new JsonObject
        {
            [IspConfigFields.GroupId] = groupId,
            [IspConfigFields.Type] = IspConfigFields.PrimarySite,
        };
        return await LookupAsync(IspConfigMethods.SitesWebDomainGet, arguments, ReadDomains, ct);
    }

    /// <inheritdoc/>
    public async Task<IspConfigReply<IspConfigUsageReading>> ReadUsageAsync(int clientId, CancellationToken ct)
    {
        var arguments = NewArguments();
        arguments[IspConfigFields.ClientId] = clientId;
        var sites = await ReplyAsync(IspConfigMethods.QuotaGetByUser, arguments, ReadQuotas, null, ct);
        if (!sites.TryGet(out var siteQuotas, out var refusal))
        {
            return IspConfigReply<IspConfigUsageReading>.Refuse(refusal);
        }

        var trafficArguments = NewArguments();
        trafficArguments[IspConfigFields.ClientId] = clientId;
        var traffic = await ReplyAsync(IspConfigMethods.TrafficQuotaGetByUser, trafficArguments, ReadTraffic, null, ct);
        return traffic.TryGet(out var entries, out var trafficRefusal)
            ? IspConfigReply<IspConfigUsageReading>.Accept(IspConfigWireMapper.ToUsage(siteQuotas, entries))
            : IspConfigReply<IspConfigUsageReading>.Refuse(trafficRefusal);
    }

    /// <inheritdoc/>
    public async Task<string?> ReadVersionAsync(CancellationToken ct)
    {
        var version = await ReplyAsync(IspConfigMethods.ServerGetAppVersion, NewArguments(), ReadVersion, null, ct);
        return version.TryGet(out var read, out _) && read.Length > 0 ? read : null;
    }

    /// <inheritdoc/>
    public Task<IspConfigReply<int>> AddClientAsync(IspConfigNewClient client, CancellationToken ct)
    {
        var arguments = NewArguments();
        arguments[IspConfigFields.ResellerId] = client.Options.ResellerId;
        arguments[IspConfigFields.Params] = new JsonObject
        {
            [IspConfigFields.ContactName] = client.ContactName,
            [IspConfigFields.Email] = client.Email,
            [IspConfigFields.Username] = client.Username,
            [IspConfigFields.Password] = client.Password,
            [IspConfigFields.Language] = client.Options.Language,
            [IspConfigFields.UserTheme] = client.Options.Theme,
            [IspConfigFields.TemplateMaster] = client.PackageId,
            [IspConfigFields.TemplateAdditional] = string.Empty,
        };
        return ReplyAsync(IspConfigMethods.ClientAdd, arguments, ReadNewClientId, PanelRefusalReason.Other, ct);
    }

    /// <inheritdoc/>
    public Task<IspConfigCommandResult> AddDomainAsync(int clientId, IspConfigNewDomain domain, CancellationToken ct)
    {
        var arguments = NewArguments();
        arguments[IspConfigFields.ClientId] = clientId;
        var options = domain.Options;
        var tls = options.LetsEncrypt;
        arguments[IspConfigFields.Params] = new JsonObject
        {
            [IspConfigFields.ServerId] = options.WebServerId ?? domain.WebServerId,
            [IspConfigFields.IpAddress] = options.IpAddress,
            [IspConfigFields.Domain] = domain.Domain,
            [IspConfigFields.Type] = IspConfigFields.PrimarySite,
            [IspConfigFields.ParentDomainId] = IspConfigFields.Zero,
            [IspConfigFields.VhostType] = IspConfigFields.NameBasedSite,
            [IspConfigFields.HdQuota] = options.DiskQuotaMb,
            [IspConfigFields.TrafficQuota] = options.TrafficQuotaMb,
            [IspConfigFields.Cgi] = IspConfigFields.No,
            [IspConfigFields.Ssi] = IspConfigFields.No,
            [IspConfigFields.Suexec] = IspConfigFields.Yes,
            [IspConfigFields.ErrorDocs] = IspConfigFields.One,
            [IspConfigFields.IsSubdomainWww] = IspConfigFields.One,
            [IspConfigFields.Subdomain] = IspConfigFields.WwwSubdomain,
            [IspConfigFields.Php] = Flag(options.Php),
            // A Let's Encrypt certificate is served over TLS, so asking for one switches TLS on with it.
            [IspConfigFields.Ssl] = Flag(tls),
            [IspConfigFields.SslLetsEncrypt] = Flag(tls),
            [IspConfigFields.Active] = IspConfigFields.Yes,
        };
        arguments[IspConfigFields.ReadOnly] = false;
        return CommandAsync(IspConfigMethods.SitesWebDomainAdd, arguments, PanelRefusalReason.Other, ct);
    }

    /// <inheritdoc/>
    public Task<IspConfigCommandResult> SetLockedAsync(int clientId, bool locked, CancellationToken ct)
    {
        var flag = locked ? IspConfigFields.Yes : IspConfigFields.No;
        return UpdateClientAsync(clientId, IspConfigFields.Locked, flag, PanelRefusalReason.Other, ct);
    }

    /// <inheritdoc/>
    public Task<IspConfigCommandResult> SetPasswordAsync(int clientId, string password, CancellationToken ct)
    {
        // The password is the one field of this write, so the panel can only be refusing the password.
        return UpdateClientAsync(clientId, IspConfigFields.Password, password, PanelRefusalReason.PasswordRejected, ct);
    }

    /// <inheritdoc/>
    public Task<IspConfigCommandResult> SetPackageAsync(int clientId, int packageId, CancellationToken ct)
    {
        return UpdateClientAsync(
            clientId,
            IspConfigFields.TemplateMaster,
            packageId,
            PanelRefusalReason.PackageUnknown,
            ct);
    }

    /// <inheritdoc/>
    public Task<IspConfigCommandResult> DeleteClientAsync(int clientId, CancellationToken ct)
    {
        var arguments = NewArguments();
        arguments[IspConfigFields.ClientId] = clientId;
        return CommandAsync(IspConfigMethods.ClientDeleteEverything, arguments, PanelRefusalReason.Other, ct);
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (_released)
        {
            return;
        }

        _released = true;
        try
        {
            using var limit = new CancellationTokenSource(SignOutTimeout, _timeProvider);
            await _rpc.CallAsync(IspConfigMethods.Logout, NewArguments(), limit.Token);
        }
        catch (Exception ex) when (ex is IspConfigApiException
            or IspConfigAccessRejectedException
            or OperationCanceledException)
        {
            // A session that cannot be ended is released by the panel's own expiry; the work's own outcome must not
            // be lost to it.
            _logger.LogWarning("ISPConfig sign out failed ({ErrorType}).", ex.GetType().Name);
        }
        finally
        {
            _rpc.Dispose();
        }
    }

    /// <summary>Reads a client record, or no client when the value is not a record.</summary>
    /// <param name="element">
    /// The value the call returned; <c>false</c>, <c>null</c> or an empty list when the panel holds no such client.
    /// </param>
    /// <returns>The client, or no client.</returns>
    /// <exception cref="IspConfigApiException">The value is a record that is not a client record.</exception>
    private static IspConfigLookup<IspConfigClient> ReadClient(JsonElement element)
    {
        return element.ValueKind == JsonValueKind.Object
            ? IspConfigLookup<IspConfigClient>.Found(
                IspConfigWireMapper.ToClient(Deserialize<IspConfigClientWire>(element)))
            : IspConfigLookup<IspConfigClient>.Missing();
    }

    /// <summary>Reads the client number out of the login row that <c>client_get_by_username</c> answers.</summary>
    /// <param name="element">
    /// The value the call returned; <c>false</c>, <c>null</c> or an empty list when the panel holds no such login.
    /// </param>
    /// <returns>
    /// The client number, or no client when the value is not a row or the login belongs to no client.
    /// </returns>
    /// <exception cref="IspConfigApiException">The value is a row that does not name a client number.</exception>
    private static IspConfigLookup<int> ReadClientId(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            return IspConfigLookup<int>.Missing();
        }

        var clientId = IspConfigWireMapper.ToClientId(Deserialize<IspConfigSysUserWire>(element));
        return clientId > 0 ? IspConfigLookup<int>.Found(clientId) : IspConfigLookup<int>.Missing();
    }

    /// <summary>Reads the group number of a client.</summary>
    /// <param name="element">The value the call returned.</param>
    /// <returns>The group number, or no client when the value is not a positive whole number.</returns>
    private static IspConfigLookup<int> ReadGroupId(JsonElement element)
    {
        return IspConfigJson.TryReadNumber(element, out var groupId) && groupId > 0
            ? IspConfigLookup<int>.Found(groupId)
            : IspConfigLookup<int>.Missing();
    }

    /// <summary>Reads the domain names of a list of web sites.</summary>
    /// <param name="element">The value the call returned: a list of records, one record, or nothing.</param>
    /// <returns>The domain names; empty when there is no site.</returns>
    /// <exception cref="IspConfigApiException">A record has no domain name.</exception>
    private static IspConfigLookup<IReadOnlyList<string>> ReadDomains(JsonElement element)
    {
        List<JsonElement> records = element.ValueKind switch
        {
            JsonValueKind.Array => element.EnumerateArray().ToList(),
            JsonValueKind.Object => [element],
            _ => [],
        };
        var domains = new List<string>(records.Count);
        foreach (var record in records)
        {
            var name = Deserialize<IspConfigDomainWire>(record).Domain;
            if (string.IsNullOrEmpty(name))
            {
                throw new IspConfigApiException(IspConfigFailure.NotAnApiReply);
            }

            domains.Add(name);
        }

        return IspConfigLookup<IReadOnlyList<string>>.Found(domains);
    }

    /// <summary>Reads the numbers of a list of clients.</summary>
    /// <param name="element">The value the call returned: a list of numbers, or nothing.</param>
    /// <returns>The numbers; empty when there is no client.</returns>
    /// <exception cref="IspConfigApiException">An entry is not a whole number.</exception>
    private static IReadOnlyList<int> ReadClientIds(JsonElement element)
    {
        var ids = new List<int>();
        if (element.ValueKind != JsonValueKind.Array)
        {
            return ids;
        }

        foreach (var item in element.EnumerateArray())
        {
            if (!IspConfigJson.TryReadNumber(item, out var id))
            {
                throw new IspConfigApiException(IspConfigFailure.NotAnApiReply);
            }

            ids.Add(id);
        }

        return ids;
    }

    /// <summary>Reads the main templates of a list of client templates.</summary>
    /// <param name="element">The value the call returned: a list of records, or nothing.</param>
    /// <returns>The packages; empty when there is no main template.</returns>
    /// <exception cref="IspConfigApiException">A main template has no usable number or name.</exception>
    private static IReadOnlyList<IspConfigPackage> ReadPackages(JsonElement element)
    {
        var packages = new List<IspConfigPackage>();
        if (element.ValueKind != JsonValueKind.Array)
        {
            return packages;
        }

        foreach (var record in element.EnumerateArray())
        {
            if (IspConfigWireMapper.ToPackage(Deserialize<IspConfigTemplateWire>(record)) is { } package)
            {
                packages.Add(package);
            }
        }

        return packages;
    }

    /// <summary>Reads the site records of the answer of <c>quota_get_by_user</c>.</summary>
    /// <param name="element">The value the call returned: a list of records, or an empty value for a client with no site.</param>
    /// <returns>The records; empty when there is no site.</returns>
    /// <exception cref="IspConfigApiException">An entry does not have the shape of a site record.</exception>
    private static IReadOnlyList<IspConfigQuotaWire> ReadQuotas(JsonElement element)
    {
        var sites = new List<IspConfigQuotaWire>();
        if (element.ValueKind != JsonValueKind.Array)
        {
            return sites;
        }

        foreach (var record in element.EnumerateArray())
        {
            sites.Add(Deserialize<IspConfigQuotaWire>(record));
        }

        return sites;
    }

    /// <summary>Reads the host name entries of the answer of <c>trafficquota_get_by_user</c>.</summary>
    /// <param name="element">
    /// The value the call returned: a record keyed by host name, or an empty list for a client with no site (PHP prints an
    /// empty array as a list).
    /// </param>
    /// <returns>One entry per host name; empty when there is none.</returns>
    /// <exception cref="IspConfigApiException">An entry does not have the shape of a traffic record.</exception>
    private static IReadOnlyList<IspConfigTrafficWire> ReadTraffic(JsonElement element)
    {
        var entries = new List<IspConfigTrafficWire>();
        if (element.ValueKind != JsonValueKind.Object)
        {
            return entries;
        }

        foreach (var property in element.EnumerateObject())
        {
            entries.Add(Deserialize<IspConfigTrafficWire>(property.Value));
        }

        return entries;
    }

    /// <summary>Reads the version out of the answer of <c>server_get_app_version</c>.</summary>
    /// <param name="element">The value the call returned: a record with the version, or nothing.</param>
    /// <returns>The version text, or an empty text when the answer holds none, because a reply never holds a null.</returns>
    private static string ReadVersion(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(IspConfigFields.AppVersion, out var value))
        {
            return string.Empty;
        }

        var text = IspConfigJson.ReadText(value);
        return IspConfigInputRules.IsSendable(text) ? text : string.Empty;
    }

    /// <summary>Writes a flag the way the panel keeps it.</summary>
    /// <param name="on">Whether the flag is on.</param>
    /// <returns><c>y</c> or <c>n</c>.</returns>
    private static string Flag(bool on)
    {
        return on ? IspConfigFields.Yes : IspConfigFields.No;
    }

    /// <summary>Reads the number the panel gave a new client.</summary>
    /// <param name="element">The value the call returned.</param>
    /// <returns>The number.</returns>
    /// <exception cref="IspConfigApiException">
    /// The value is not a positive whole number, so it is not the number of a client.
    /// </exception>
    private static int ReadNewClientId(JsonElement element)
    {
        return IspConfigJson.TryReadNumber(element, out var clientId) && clientId > 0
            ? clientId
            : throw new IspConfigApiException(IspConfigFailure.NotAnApiReply);
    }

    /// <summary>Reads a record of a wire type.</summary>
    /// <typeparam name="T">The wire type.</typeparam>
    /// <param name="element">The value.</param>
    /// <returns>The record.</returns>
    /// <exception cref="IspConfigApiException">The value does not have the shape of the wire type.</exception>
    private static T Deserialize<T>(JsonElement element)
        where T : class
    {
        try
        {
            return element.Deserialize<T>() ?? throw new IspConfigApiException(IspConfigFailure.NotAnApiReply);
        }
        catch (JsonException)
        {
            throw new IspConfigApiException(IspConfigFailure.NotAnApiReply);
        }
    }

    /// <summary>
    /// Starts the arguments of a call with the session id, which every call after the sign in carries first.
    /// </summary>
    /// <returns>The arguments.</returns>
    private JsonObject NewArguments()
    {
        return new JsonObject { [IspConfigFields.SessionId] = _sessionId };
    }

    /// <summary>Changes one field of a client.</summary>
    /// <param name="clientId">The panel's number for the client.</param>
    /// <param name="field">The field.</param>
    /// <param name="value">The new value.</param>
    /// <param name="invalid">The reason to give when the panel's validation rejects the data.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The panel's answer.</returns>
    private Task<IspConfigCommandResult> UpdateClientAsync(
        int clientId,
        string field,
        JsonNode value,
        PanelRefusalReason invalid,
        CancellationToken ct)
    {
        var arguments = NewArguments();
        arguments[IspConfigFields.ClientId] = clientId;
        arguments[IspConfigFields.ResellerId] = IspConfigFields.Zero;
        arguments[IspConfigFields.Params] = new JsonObject { [field] = value };
        return CommandAsync(IspConfigMethods.ClientUpdate, arguments, invalid, ct);
    }

    /// <summary>Runs a read that names one client.</summary>
    /// <typeparam name="T">The kind of data the read returns.</typeparam>
    /// <param name="method">The remote function.</param>
    /// <param name="arguments">The arguments.</param>
    /// <param name="read">Reads the value the call returned.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The data, no such client, or a refusal.</returns>
    /// <exception cref="IspConfigApiException">The panel answered a fault the plugin does not know.</exception>
    private async Task<IspConfigLookup<T>> LookupAsync<T>(
        string method,
        JsonObject arguments,
        Func<JsonElement, IspConfigLookup<T>> read,
        CancellationToken ct)
        where T : notnull
    {
        var envelope = await _rpc.CallAsync(method, arguments, ct);
        return envelope.Fault switch
        {
            IspConfigFault.None => read(envelope.Response),
            IspConfigFault.NotFound => IspConfigLookup<T>.Missing(),
            IspConfigFault.PermissionDenied => IspConfigLookup<T>.Refuse(PanelRefusalReason.AccessDenied),
            _ => throw Unknown(method, envelope.Fault),
        };
    }

    /// <summary>Runs a call that returns data and does not name a client that may be missing.</summary>
    /// <typeparam name="T">The kind of data the call returns.</typeparam>
    /// <param name="method">The remote function.</param>
    /// <param name="arguments">The arguments.</param>
    /// <param name="read">Reads the value the call returned.</param>
    /// <param name="invalid">
    /// The reason to give when the panel's validation rejects the data, or <see langword="null"/> for a read, which has
    /// no data to reject.
    /// </param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The data, or a refusal.</returns>
    /// <exception cref="IspConfigApiException">The panel answered a fault the plugin does not know.</exception>
    private async Task<IspConfigReply<T>> ReplyAsync<T>(
        string method,
        JsonObject arguments,
        Func<JsonElement, T> read,
        PanelRefusalReason? invalid,
        CancellationToken ct)
        where T : notnull
    {
        var envelope = await _rpc.CallAsync(method, arguments, ct);
        return envelope.Fault switch
        {
            IspConfigFault.None => IspConfigReply<T>.Accept(read(envelope.Response)),
            IspConfigFault.PermissionDenied => IspConfigReply<T>.Refuse(PanelRefusalReason.AccessDenied),
            IspConfigFault.Invalid when invalid is { } reason => IspConfigReply<T>.Refuse(reason),
            _ => throw Unknown(method, envelope.Fault),
        };
    }

    /// <summary>Runs a write that returns nothing the plugin needs.</summary>
    /// <param name="method">The remote function.</param>
    /// <param name="arguments">The arguments.</param>
    /// <param name="invalid">The reason to give when the panel's validation rejects the data.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Accepted or a refusal.</returns>
    /// <exception cref="IspConfigApiException">The panel answered a fault the plugin does not know.</exception>
    private async Task<IspConfigCommandResult> CommandAsync(
        string method,
        JsonObject arguments,
        PanelRefusalReason invalid,
        CancellationToken ct)
    {
        var envelope = await _rpc.CallAsync(method, arguments, ct);
        return envelope.Fault switch
        {
            IspConfigFault.None => IspConfigCommandResult.Accept(),
            IspConfigFault.PermissionDenied => IspConfigCommandResult.Refuse(PanelRefusalReason.AccessDenied),
            IspConfigFault.Invalid => IspConfigCommandResult.Refuse(invalid),
            _ => throw Unknown(method, envelope.Fault),
        };
    }

    /// <summary>
    /// Builds the exception for an answer whose fault leaves the outcome open, and records the fault kind.
    /// </summary>
    /// <param name="method">The remote function.</param>
    /// <param name="fault">What the code and message said.</param>
    /// <returns>The exception to throw.</returns>
    private IspConfigApiException Unknown(string method, IspConfigFault fault)
    {
        _logger.LogWarning("ISPConfig {Method} answered a fault the plugin cannot act on ({Fault}).", method, fault);
        return new IspConfigApiException(IspConfigFailure.UnrecognisedFault);
    }
}
