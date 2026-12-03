using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Tests.Support;

/// <summary>
/// A fake ISPConfig remote API, written from the panel's source: one JSON server that answers the functions the plugin
/// calls against a small state of clients, templates and sites, and records every request. It prints database values
/// as text, the way the real panel does, and it answers an unknown or expired session with a fault.
/// <c>client_get_by_username</c> answers the login's <c>sys_user</c> row, as the real function does, which names the
/// client and holds none of the client's own fields; only <c>client_get</c> answers the client record, or <c>false</c>
/// for a number it does not hold. Every fault is answered the way the panel's JSON server does it: the code
/// <c>remote_fault</c> and the text of the fault in <c>message</c>, never the fault's own code. Tests change its
/// state, force an HTTP status or a fault for one function, stall one function, or lose the answer of a function
/// after it was carried out.
/// </summary>
internal sealed class FakeIspConfigPanel : HttpMessageHandler
{
    /// <summary>The remote user the fake accepts; synthetic.</summary>
    public const string RemoteUser = "remote-admin";

    /// <summary>The remote user's password the fake accepts; synthetic.</summary>
    public const string RemoteSecret = "remote-secret-4821";

    /// <summary>The start of every session id the fake issues, so a test can search for any of them.</summary>
    public const string SessionPrefix = "session-secret-";

    /// <summary>The web server number clients are created on.</summary>
    public const int DefaultWebServer = 1;

    /// <summary>The user name of a login that belongs to no client, such as the panel's own administrator.</summary>
    public const string ClientlessLogin = "panel-admin";

    /// <summary>The code of a call that ran.</summary>
    private const string OkCode = "ok";

    /// <summary>The code the panel's JSON server gives every fault, whatever the fault's own code was.</summary>
    private const string RemoteFaultCode = "remote_fault";

    /// <summary>The fault the fake raises for a client it does not hold.</summary>
    private const string NotFoundCode = "no_client_found";

    /// <summary>The fault the fake raises for data its validation rejects.</summary>
    private const string InvalidCode = "data_processing_error";

    /// <summary>The fault the fake raises for a session it does not know.</summary>
    private const string NoSessionCode = "session_does_not_exist";

    /// <summary>The fault the fake raises for a remote user that is not allowed to call a function.</summary>
    private const string DeniedCode = "permission_denied";

    /// <summary>The fault the fake raises for a sign in it refuses.</summary>
    private const string LoginFailedCode = "login_failed";

    /// <summary>The text of a fault the plugin does not know; it echoes a made up input, as real texts can.</summary>
    private const string EchoText = "Failed for acme01 with Sample-pass-9154 on isp.example.test";

    /// <summary>The line the panel's form validation adds for a user name that is taken.</summary>
    private const string TakenUsernameLine = "username_error_unique<br />\r\n";

    /// <summary>The line the panel's client add adds when a login of that name exists.</summary>
    private const string DuplicateUsernameLine = "Duplicate username<br />";

    /// <summary>The number a login row without a client carries as its client.</summary>
    private const string NoClient = "0";

    /// <summary>How far a login's <c>userid</c> is from the number of its client.</summary>
    private const int LoginIdOffset = 5000;

    /// <summary>The sessions that are open.</summary>
    private readonly HashSet<string> _sessions = [];

    /// <summary>Completes when a stalled function has started to wait.</summary>
    private readonly TaskCompletionSource _stalled = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>The number the next session id carries.</summary>
    private int _nextSession = 1;

    /// <summary>The number the next client gets.</summary>
    private int _nextClientId = 100;

    /// <summary>
    /// Initializes the panel with the main templates <c>starter</c> and <c>business</c> and the additional template
    /// <c>extra-mail</c>.
    /// </summary>
    public FakeIspConfigPanel()
    {
        Templates.Add(new FakeTemplate(1, "starter", "m"));
        Templates.Add(new FakeTemplate(2, "business", "m"));
        Templates.Add(new FakeTemplate(3, "extra-mail", "a"));
    }

    /// <summary>Gets every client the panel holds.</summary>
    public List<FakeClient> Clients { get; } = [];

    /// <summary>Gets every client template the panel holds.</summary>
    public List<FakeTemplate> Templates { get; } = [];

    /// <summary>Gets or sets the version the panel reports, or <see langword="null"/> for an answer without one.</summary>
    public string? AppVersion { get; set; } = "3.2.11";

    /// <summary>Gets the numbers of the web servers the panel holds.</summary>
    public HashSet<int> WebServerIds { get; } = [DefaultWebServer];

    /// <summary>Gets every request the plugin sent, in order.</summary>
    public List<RecordedCall> Calls { get; } = [];

    /// <summary>Gets how many sessions were opened.</summary>
    public int SessionsOpened { get; private set; }

    /// <summary>Gets how many sessions were ended with a sign out.</summary>
    public int SignOuts { get; private set; }

    /// <summary>Gets the number of sessions that are open now.</summary>
    public int OpenSessions => _sessions.Count;

    /// <summary>
    /// Gets a task that completes when a function of <see cref="StalledFunctions"/> was called and has started to
    /// wait, so a test moves the clock only once the call is blocked.
    /// </summary>
    public Task Stalled => _stalled.Task;

    /// <summary>
    /// Gets or sets an HTTP status the panel answers for every request, with <see cref="ForcedBody"/>;
    /// <see langword="null"/> for none.
    /// </summary>
    public HttpStatusCode? ForcedStatus { get; set; }

    /// <summary>Gets or sets the body sent with <see cref="ForcedStatus"/>.</summary>
    public string ForcedBody { get; set; } = string.Empty;

    /// <summary>Gets the HTTP statuses the panel answers for one function, by function name.</summary>
    public Dictionary<string, HttpStatusCode> StatusFor { get; } = [];

    /// <summary>
    /// Gets the faults the panel raises for one function, by function name. The value is the fault's own code, such as
    /// <c>permission_denied</c>; the panel answers it as its JSON server does, with the code <c>remote_fault</c> and
    /// the fault's text. A code the fake has no text for is answered with a text the plugin does not know.
    /// </summary>
    public Dictionary<string, string> FaultFor { get; } = [];

    /// <summary>
    /// Gets the functions whose answer is lost: the panel carries the call out and then answers HTTP 502.
    /// </summary>
    public HashSet<string> LostAnswers { get; } = [];

    /// <summary>
    /// Gets the functions the panel never answers: the request arrives and then waits until the caller gives up.
    /// </summary>
    public HashSet<string> StalledFunctions { get; } = [];

    /// <summary>
    /// Gets or sets an action that runs when a request arrives, with the function name, before the panel looks at it.
    /// </summary>
    public Action<string>? OnRequest { get; set; }

    /// <summary>Adds a client with a web site, the way a finished create leaves one.</summary>
    /// <param name="username">The client's user name.</param>
    /// <param name="packageId">The number of the main template the client is on.</param>
    /// <param name="locked">Whether the client starts locked.</param>
    /// <param name="domain">
    /// The domain of the client's web site, or <see langword="null"/> for a client without a site (a half finished
    /// create).
    /// </param>
    /// <returns>The client.</returns>
    public FakeClient AddClient(
        string username,
        int packageId = 1,
        bool locked = false,
        string? domain = "example.test")
    {
        var client = new FakeClient
        {
            Id = _nextClientId,
            GroupId = _nextClientId + 1000,
            Username = username,
            Password = "Initial-pass-2210",
            PackageId = packageId,
            Locked = locked,
            WebServerId = DefaultWebServer,
        };
        _nextClientId++;
        if (domain is not null)
        {
            client.Domains.Add(domain);
        }

        Clients.Add(client);
        return client;
    }

    /// <summary>Finds a client by user name.</summary>
    /// <param name="username">The user name.</param>
    /// <returns>The client, or <see langword="null"/>.</returns>
    public FakeClient? Find(string username)
    {
        return Clients.FirstOrDefault(client => client.Username == username);
    }

    /// <summary>Counts the requests for one function.</summary>
    /// <param name="method">The function name.</param>
    /// <returns>The number of requests.</returns>
    public int Count(string method)
    {
        return Calls.Count(call => call.Method == method);
    }

    /// <summary>
    /// Gives the fake's own denial for a function, so a test can make the remote user lose a permission.
    /// </summary>
    /// <param name="method">The function name.</param>
    public void Deny(string method)
    {
        FaultFor[method] = DeniedCode;
    }

    /// <summary>Answers a request.</summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The answer.</returns>
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var response = await AnswerAsync(request, cancellationToken);
        response.RequestMessage = request;
        return response;
    }

    /// <summary>Builds an HTTP answer.</summary>
    /// <param name="status">The status.</param>
    /// <param name="body">The body.</param>
    /// <returns>The answer.</returns>
    private static HttpResponseMessage Answer(HttpStatusCode status, string body)
    {
        return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }

    /// <summary>Builds the envelope of a call that ran.</summary>
    /// <param name="response">The value the call returns.</param>
    /// <returns>The envelope.</returns>
    private static JsonObject Ok(JsonNode? response)
    {
        return new JsonObject { ["code"] = OkCode, ["message"] = string.Empty, ["response"] = response };
    }

    /// <summary>
    /// Builds the envelope of a fault the way the panel's JSON server does: the code <c>remote_fault</c> and the text
    /// of the fault, which is all that tells the fault apart.
    /// </summary>
    /// <param name="code">The fault's own code, which never reaches the answer.</param>
    /// <returns>The envelope.</returns>
    private static JsonObject Fault(string code)
    {
        return Raised(code switch
        {
            DeniedCode => "You do not have the permissions to access this function.",
            LoginFailedCode => "The login failed. Username or password wrong.",
            NotFoundCode => "There is no user account for this user name.",
            NoSessionCode => "The Session is expired or does not exist.",
            InvalidCode => EchoText + "<br />\r\n",
            _ => EchoText,
        });
    }

    /// <summary>Builds the envelope of a fault with a given text.</summary>
    /// <param name="message">The text of the fault.</param>
    /// <returns>The envelope.</returns>
    private static JsonObject Raised(string message)
    {
        return new JsonObject { ["code"] = RemoteFaultCode, ["message"] = message, ["response"] = false };
    }

    /// <summary>Reads a number that was sent as a number or as text.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The number, or 0.</returns>
    private static int IntOf(JsonNode? node)
    {
        return node is null ? 0 : int.Parse(node.ToString(), CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Builds the <c>sys_user</c> row of a login, every value as text. The row names the client the login belongs to
    /// and holds none of the client's own fields: no lock state, no template, no web server.
    /// </summary>
    /// <param name="username">The login's user name.</param>
    /// <param name="client">
    /// The client the login belongs to, or <see langword="null"/> for a login that has none.
    /// </param>
    /// <returns>The envelope with the row.</returns>
    private static JsonObject LoginRow(string username, FakeClient? client)
    {
        var clientId = client is null ? NoClient : client.Id.ToString(CultureInfo.InvariantCulture);
        return Ok(new JsonObject
        {
            ["userid"] = ((client?.Id ?? 0) + LoginIdOffset).ToString(CultureInfo.InvariantCulture),
            ["username"] = username,
            ["typ"] = client is null ? "admin" : "user",
            ["active"] = "1",
            ["client_id"] = clientId,
        });
    }

    /// <summary>Builds the record of a client, every value as text.</summary>
    /// <param name="client">The client.</param>
    /// <returns>The envelope with the record, or with <c>false</c> for a client that is not there.</returns>
    private static JsonObject ClientRecord(FakeClient? client)
    {
        if (client is null)
        {
            return Ok(false);
        }

        return Ok(new JsonObject
        {
            ["client_id"] = client.Id.ToString(CultureInfo.InvariantCulture),
            ["username"] = client.Username,
            ["locked"] = client.Locked ? "y" : "n",
            ["template_master"] = client.PackageId.ToString(CultureInfo.InvariantCulture),
            ["default_webserver"] = client.WebServerId.ToString(CultureInfo.InvariantCulture),
        });
    }

    /// <summary>Builds the record of a template, every value as text.</summary>
    /// <param name="template">The template.</param>
    /// <returns>The record.</returns>
    private static JsonNode? Template(FakeTemplate template)
    {
        return new JsonObject
        {
            ["template_id"] = template.Id.ToString(CultureInfo.InvariantCulture),
            ["template_name"] = template.Name,
            ["template_type"] = template.Type,
            ["limit_web_quota"] = template.WebQuotaMb.ToString(CultureInfo.InvariantCulture),
            ["limit_traffic_quota"] = template.TrafficQuotaMb.ToString(CultureInfo.InvariantCulture),
            ["limit_mailbox"] = template.Mailboxes.ToString(CultureInfo.InvariantCulture),
            ["limit_database"] = template.Databases.ToString(CultureInfo.InvariantCulture),
            ["limit_web_domain"] = template.WebDomains.ToString(CultureInfo.InvariantCulture),
        };
    }

    /// <summary>Answers a request the way the panel would, after recording it.</summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The answer.</returns>
    private async Task<HttpResponseMessage> AnswerAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        // A transport sends nothing once the caller has given up.
        cancellationToken.ThrowIfCancellationRequested();
        var uri = request.RequestUri ?? throw new InvalidOperationException("The request has no address.");
        var method = uri.Query.TrimStart('?');
        var text = request.Content is null ? "{}" : await request.Content.ReadAsStringAsync(cancellationToken);
        var body = JsonNode.Parse(text)?.AsObject() ?? new JsonObject();
        Calls.Add(new RecordedCall(method, uri, body));

        OnRequest?.Invoke(method);
        cancellationToken.ThrowIfCancellationRequested();

        if (StalledFunctions.Contains(method))
        {
            _stalled.TrySetResult();
            await Task.Delay(Timeout.Infinite, cancellationToken);
        }

        if (ForcedStatus is { } forced)
        {
            return Answer(forced, ForcedBody);
        }

        if (StatusFor.TryGetValue(method, out var status))
        {
            return Answer(status, "<html>gateway trouble</html>");
        }

        var envelope = FaultFor.TryGetValue(method, out var code) ? Fault(code) : Handle(method, body);
        return LostAnswers.Contains(method)
            ? Answer(HttpStatusCode.BadGateway, "<html>lost</html>")
            : Answer(HttpStatusCode.OK, envelope.ToJsonString());
    }

    /// <summary>Runs one function against the state.</summary>
    /// <param name="method">The function name.</param>
    /// <param name="body">The request body.</param>
    /// <returns>The envelope to answer.</returns>
    private JsonObject Handle(string method, JsonObject body)
    {
        if (method == "login")
        {
            return Login(body);
        }

        var session = body["session_id"]?.GetValue<string>();
        if (session is null || !_sessions.Contains(session))
        {
            return Fault(NoSessionCode);
        }

        switch (method)
        {
            case "logout":
                _sessions.Remove(session);
                SignOuts++;
                return Ok(true);
            case "client_get_by_username":
                return LoginOrFault(body["username"]?.GetValue<string>() ?? string.Empty);
            case "client_get":
                return ClientRecord(Clients.FirstOrDefault(client => client.Id == IntOf(body["client_id"])));
            case "client_get_all":
                return Ok(new JsonArray(Clients
                    .Select(client => (JsonNode?)JsonValue.Create(client.Id.ToString(CultureInfo.InvariantCulture)))
                    .ToArray()));
            case "client_get_groupid":
                var owner = Clients.FirstOrDefault(client => client.Id == IntOf(body["client_id"]));
                return owner is null ? Fault(NotFoundCode) : Ok(owner.GroupId.ToString(CultureInfo.InvariantCulture));
            case "client_templates_get_all":
                return Ok(new JsonArray(Templates.Select(Template).ToArray()));
            case "client_add":
                return CreateClient(body["params"]?.AsObject(), body);
            case "client_update":
                return Update(IntOf(body["client_id"]), body["params"]?.AsObject());
            case "client_delete_everything":
                var doomed = Clients.FirstOrDefault(client => client.Id == IntOf(body["client_id"]));
                if (doomed is null)
                {
                    return Fault(NotFoundCode);
                }

                Clients.Remove(doomed);
                return Ok(true);
            case "quota_get_by_user":
                return Quota(IntOf(body["client_id"]));
            case "trafficquota_get_by_user":
                return Traffic(IntOf(body["client_id"]));
            case "server_get_app_version":
                return Ok(new JsonObject { ["ispc_app_version"] = AppVersion });
            case "sites_web_domain_get":
                return Sites(body["primary_id"]?.AsObject());
            case "sites_web_domain_add":
                return AddSite(IntOf(body["client_id"]), body["params"]?.AsObject());
            default:
                return Fault("unknown_function");
        }
    }

    /// <summary>
    /// Answers <c>client_get_by_username</c>: the login's row, or the fault for a login nobody holds.
    /// </summary>
    /// <param name="username">The login's user name.</param>
    /// <returns>The envelope.</returns>
    private JsonObject LoginOrFault(string username)
    {
        if (username == ClientlessLogin)
        {
            return LoginRow(username, null);
        }

        var client = Find(username);
        return client is null ? Fault(NotFoundCode) : LoginRow(username, client);
    }

    /// <summary>Signs a remote user in.</summary>
    /// <param name="body">The request body.</param>
    /// <returns>The envelope with the session id, or the fault of a refused sign in.</returns>
    private JsonObject Login(JsonObject body)
    {
        var wrongUser = body["username"]?.GetValue<string>() != RemoteUser;
        if (wrongUser || body["password"]?.GetValue<string>() != RemoteSecret)
        {
            return Fault(LoginFailedCode);
        }

        var id = SessionPrefix + _nextSession++;
        _sessions.Add(id);
        SessionsOpened++;
        return Ok(id);
    }

    /// <summary>
    /// Adds a client from the fields of a write. A user name that a login already holds, a client's or the panel's
    /// own administrator, is refused with the two lines the real panel reports for it and nothing is written.
    /// </summary>
    /// <param name="fields">The fields.</param>
    /// <param name="body">The whole request body, which carries the reseller.</param>
    /// <returns>The envelope with the new client's number, or the fault of a rejected write.</returns>
    private JsonObject CreateClient(JsonObject? fields, JsonObject body)
    {
        var username = fields?["username"]?.GetValue<string>();
        var template = IntOf(fields?["template_master"]);
        if (username is not null && (username == ClientlessLogin || Find(username) is not null))
        {
            return Raised(TakenUsernameLine + DuplicateUsernameLine);
        }

        if (username is null || Templates.All(candidate => candidate.Id != template))
        {
            return Fault(InvalidCode);
        }

        var client = AddClient(username, template, false, null);
        client.ClientFields = fields!.DeepClone().AsObject();
        client.ResellerId = IntOf(body["reseller_id"]);
        client.Password = fields?["password"]?.GetValue<string>() ?? string.Empty;
        return Ok(client.Id.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>Changes fields of a client.</summary>
    /// <param name="clientId">The client's number.</param>
    /// <param name="fields">The fields to change.</param>
    /// <returns>The envelope, or the fault for a client that is not there or a rejected write.</returns>
    private JsonObject Update(int clientId, JsonObject? fields)
    {
        var client = Clients.FirstOrDefault(candidate => candidate.Id == clientId);
        if (client is null)
        {
            return Fault(NotFoundCode);
        }

        if (fields?["locked"] is { } locked)
        {
            client.Locked = locked.GetValue<string>() == "y";
        }

        if (fields?["password"] is { } password)
        {
            client.Password = password.GetValue<string>();
        }

        if (fields?["template_master"] is { } template)
        {
            if (Templates.All(candidate => candidate.Id != IntOf(template)))
            {
                return Fault(InvalidCode);
            }

            client.PackageId = IntOf(template);
        }

        return Ok(1);
    }

    /// <summary>Lists the web sites that match a filter.</summary>
    /// <param name="filter">The filter: the group that owns the sites and the kind of site.</param>
    /// <returns>The envelope with the matching records.</returns>
    private JsonObject Sites(JsonObject? filter)
    {
        var group = IntOf(filter?["sys_groupid"]);
        var owner = Clients.FirstOrDefault(client => client.GroupId == group);
        var rows = owner is null
            ? Array.Empty<JsonNode?>()
            : owner.Domains
                .Select(domain => (JsonNode?)new JsonObject { ["domain"] = domain, ["type"] = "vhost" })
                .ToArray();
        return Ok(new JsonArray(rows));
    }

    /// <summary>Adds a web site to a client.</summary>
    /// <param name="clientId">The client's number.</param>
    /// <param name="fields">The fields of the site.</param>
    /// <returns>The envelope with the new site's number, or the fault of a rejected write.</returns>
    private JsonObject AddSite(int clientId, JsonObject? fields)
    {
        var client = Clients.FirstOrDefault(candidate => candidate.Id == clientId);
        if (client is null)
        {
            return Fault(NotFoundCode);
        }

        var domain = fields?["domain"]?.GetValue<string>();
        if (domain is null
            || Clients.Any(candidate => candidate.Domains.Contains(domain))
            || !WebServerIds.Contains(IntOf(fields?["server_id"])))
        {
            return Fault(InvalidCode);
        }

        client.Domains.Add(domain);
        client.SiteFields.Add(fields!.DeepClone().AsObject());
        return Ok("900");
    }

    /// <summary>
    /// Answers <c>quota_get_by_user</c> the way the panel does: one record per site with the disk reading of the
    /// monitor (kilobytes, empty when not measured) added to the site row, every value as text.
    /// </summary>
    /// <param name="clientId">The client's number.</param>
    /// <returns>The envelope with the records; an empty list for a client without a site.</returns>
    private JsonObject Quota(int clientId)
    {
        var client = Clients.FirstOrDefault(candidate => candidate.Id == clientId);
        var rows = client is null
            ? Array.Empty<JsonNode?>()
            : client.Domains
                .Select(domain => (JsonNode?)new JsonObject
                {
                    ["domain"] = domain,
                    ["used"] = client.DiskUsedKb?.ToString(CultureInfo.InvariantCulture),
                    ["hd_quota"] = client.DiskQuotaMb.ToString(CultureInfo.InvariantCulture),
                    ["traffic_quota"] = client.TrafficQuotaMb.ToString(CultureInfo.InvariantCulture),
                })
                .ToArray();
        return Ok(new JsonArray(rows));
    }

    /// <summary>
    /// Answers <c>trafficquota_get_by_user</c>: a record keyed by host name, or an empty list (PHP's empty array) for
    /// a client with no site.
    /// </summary>
    /// <param name="clientId">The client's number.</param>
    /// <returns>The envelope.</returns>
    private JsonObject Traffic(int clientId)
    {
        var client = Clients.FirstOrDefault(candidate => candidate.Id == clientId);
        if (client is null || client.Domains.Count == 0)
        {
            return Ok(new JsonArray());
        }

        var entries = new JsonObject();
        foreach (var domain in client.Domains)
        {
            var entry = new JsonObject { ["domain_id"] = "900" };
            if (client.TrafficBytes is { } bytes)
            {
                entry["this_month"] = bytes.ToString(CultureInfo.InvariantCulture);
            }

            entries[domain] = entry;
        }

        return Ok(entries);
    }
}
