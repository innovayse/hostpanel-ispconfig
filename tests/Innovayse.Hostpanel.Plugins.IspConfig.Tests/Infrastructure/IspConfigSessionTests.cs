using System.Net;
using Hostpanel.Sdk.Plugins.Enums;
using Innovayse.Hostpanel.Plugins.IspConfig.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.IspConfig.Domain;
using Innovayse.Hostpanel.Plugins.IspConfig.Domain.Enums;
using Innovayse.Hostpanel.Plugins.IspConfig.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.IspConfig.Infrastructure;
using Innovayse.Hostpanel.Plugins.IspConfig.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Tests.Infrastructure;

/// <summary>
/// The gateway and the session it opens: signing in and out, the order of the arguments each remote function takes,
/// the two calls that read a client, and the way answers become the plugin's own results.
/// </summary>
public sealed class IspConfigSessionTests
{
    /// <summary>
    /// The backslash, which starts a JSON escape; a test writes an escape into a JSON text with it, so the C# source
    /// holds none.
    /// </summary>
    private static readonly string Backslash = new((char)0x5C, 1);

    /// <summary>Gets the harness whose panel the sessions talk to.</summary>
    private ProviderHarness Harness { get; } = new();

    /// <summary>Wraps a value in the envelope of a call that ran.</summary>
    /// <param name="response">The JSON of the <c>response</c> member.</param>
    /// <returns>The body.</returns>
    private static string Envelope(string response)
    {
        return "{\"code\":\"ok\",\"message\":\"\",\"response\":" + response + "}";
    }

    /// <summary>Opens a session on the sample server.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The session.</returns>
    private Task<IIspConfigSession> OpenAsync(CancellationToken ct = default)
    {
        return new IspConfigGateway(Harness.Transport, Harness.Clock, Harness.Log)
            .OpenSessionAsync(ProviderHarness.Server(), ct);
    }

    /// <summary>Opens a session on a panel that answers each function with one exact value.</summary>
    /// <param name="responseFor">
    /// Gives the JSON of the <c>response</c> member for a function other than the sign in.
    /// </param>
    /// <returns>The session.</returns>
    private Task<IIspConfigSession> OpenOnAsync(Func<string, string> responseFor)
    {
        var handler = new StubHandler(request =>
        {
            var method = request.RequestUri?.Query.TrimStart('?') ?? string.Empty;
            var response = method == "login" ? "\"s1\"" : responseFor(method);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Envelope(response)) };
        });
        return new IspConfigGateway(new FakePanelTransport(handler), Harness.Clock, Harness.Log)
            .OpenSessionAsync(ProviderHarness.Server(), CancellationToken.None);
    }

    /// <summary>Lists the names of the members of a recorded body, in order.</summary>
    /// <param name="method">The function.</param>
    /// <returns>The member names of the first request for the function.</returns>
    private string[] MemberNames(string method)
    {
        return Harness.Panel.Calls.First(call => call.Method == method).Body.Select(member => member.Key).ToArray();
    }

    /// <summary>Disposing a session signs out once, and disposing it again sends nothing.</summary>
    [Fact]
    public async Task Dispose_SignsOutOnce()
    {
        var session = await OpenAsync();
        Assert.Equal(1, Harness.Panel.OpenSessions);

        await session.DisposeAsync();
        await session.DisposeAsync();

        Assert.Equal(0, Harness.Panel.OpenSessions);
        Assert.Equal(1, Harness.Panel.SignOuts);
        Assert.Equal(1, Harness.Panel.Count("logout"));
    }

    /// <summary>A session whose work throws is still signed out.</summary>
    [Fact]
    public async Task Dispose_AfterAFailure_StillSignsOut()
    {
        Harness.Panel.StatusFor["client_get_by_username"] = HttpStatusCode.InternalServerError;

        await Assert.ThrowsAsync<IspConfigApiException>(async () =>
        {
            await using var session = await OpenAsync();
            await session.FindClientAsync("acme01", CancellationToken.None);
        });

        Assert.Equal(0, Harness.Panel.OpenSessions);
        Assert.Equal(1, Harness.Panel.SignOuts);
    }

    /// <summary>
    /// A call cancelled while the panel works still ends with the sign out, which runs on its own limit.
    /// </summary>
    [Fact]
    public async Task Dispose_AfterACancellation_StillSignsOut()
    {
        using var source = new CancellationTokenSource();
        Harness.Panel.OnRequest = method =>
        {
            if (method == "client_get_by_username")
            {
                source.Cancel();
            }
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await using var session = await OpenAsync(source.Token);
            await session.FindClientAsync("acme01", source.Token);
        });

        Assert.Equal(0, Harness.Panel.OpenSessions);
        Assert.Equal(1, Harness.Panel.SignOuts);
    }

    /// <summary>
    /// A sign out the panel fails does not throw and does not hide the work's own answer, and the log holds no secret.
    /// </summary>
    [Fact]
    public async Task Dispose_SignOutFails_DoesNotThrow()
    {
        Harness.Panel.StatusFor["logout"] = HttpStatusCode.BadGateway;
        var session = await OpenAsync();

        await session.DisposeAsync();

        Assert.Contains(Harness.Log.Lines, line => line.Contains("sign out failed", StringComparison.Ordinal));
        Assert.All(
            Harness.Log.Lines,
            line => Assert.DoesNotContain(FakeIspConfigPanel.SessionPrefix, line, StringComparison.Ordinal));
    }

    /// <summary>
    /// A sign out the panel never answers is given up when the sign out limit passes on the injected clock, so a
    /// session is never held open by a silent panel. No real time passes.
    /// </summary>
    [Fact]
    public async Task Dispose_SignOutNeverAnswered_GivesUpWhenTheLimitPasses()
    {
        Harness.Panel.StalledFunctions.Add("logout");
        var session = await OpenAsync();

        var disposal = session.DisposeAsync().AsTask();
        await Harness.Panel.Stalled;
        Harness.Clock.Advance(IspConfigSession.SignOutTimeout - TimeSpan.FromSeconds(1));
        Assert.False(disposal.IsCompleted);
        Harness.Clock.Advance(TimeSpan.FromSeconds(2));
        await disposal;

        Assert.Contains(Harness.Log.Lines, line => line.Contains("sign out failed", StringComparison.Ordinal));
        Assert.All(
            Harness.Log.Lines,
            line => Assert.DoesNotContain(FakeIspConfigPanel.SessionPrefix, line, StringComparison.Ordinal));
    }

    /// <summary>
    /// The client of a session is created for the server being opened, so the operator's setting for a self signed
    /// certificate of that server applies.
    /// </summary>
    [Fact]
    public async Task Open_CreatesTheClientForTheServer()
    {
        var server = ProviderHarness.Server();

        await new IspConfigGateway(Harness.Transport, Harness.Clock, Harness.Log)
            .OpenSessionAsync(server, CancellationToken.None);

        Assert.Same(server, Harness.Transport.LastServer);
    }

    /// <summary>
    /// A server without a remote user or password throws the typed exception and no client is created.
    /// </summary>
    [Fact]
    public async Task Open_NotConfigured_ThrowsBeforeAnyRequest()
    {
        var gateway = new IspConfigGateway(Harness.Transport, Harness.Clock, Harness.Log);

        await Assert.ThrowsAsync<IspConfigNotConfiguredException>(
            () => gateway.OpenSessionAsync(ProviderHarness.Server(secret: null), CancellationToken.None));

        Assert.Equal(0, Harness.Transport.ClientsCreated);
        Assert.Empty(Harness.Panel.Calls);
    }

    /// <summary>A refused sign in throws the typed exception, whose text holds nothing of the credentials.</summary>
    [Fact]
    public async Task Open_WrongPassword_ThrowsAccessRejected()
    {
        var gateway = new IspConfigGateway(Harness.Transport, Harness.Clock, Harness.Log);

        var wrong = ProviderHarness.Server(secret: "wrong-secret-0001");

        var failure = await Assert.ThrowsAsync<IspConfigAccessRejectedException>(
            () => gateway.OpenSessionAsync(wrong, CancellationToken.None));

        Assert.DoesNotContain("wrong-secret-0001", failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(FakeIspConfigPanel.RemoteUser, failure.Message, StringComparison.Ordinal);
        Assert.Equal(0, Harness.Panel.SessionsOpened);
    }

    /// <summary>A sign in answered with a fault the plugin does not know leaves the outcome open and throws.</summary>
    [Fact]
    public async Task Open_UnknownFault_Throws()
    {
        Harness.Panel.FaultFor["login"] = "remote_user_locked";

        var failure = await Assert.ThrowsAsync<IspConfigApiException>(() => OpenAsync());

        Assert.Equal(IspConfigFailure.UnrecognisedFault, failure.Failure);
    }

    /// <summary>A session id that cannot be written back into a request is not a session id.</summary>
    [Fact]
    public async Task Open_SessionIdTheBodyCannotCarry_Throws()
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(Envelope("\"bad" + Backslash + "u0001id\"")),
        });
        var gateway = new IspConfigGateway(new FakePanelTransport(handler), Harness.Clock, Harness.Log);

        var failure = await Assert.ThrowsAsync<IspConfigApiException>(
            () => gateway.OpenSessionAsync(ProviderHarness.Server(), CancellationToken.None));

        Assert.Equal(IspConfigFailure.NotAnApiReply, failure.Failure);
    }

    /// <summary>A sign in whose answer holds no text for the session id throws.</summary>
    [Fact]
    public async Task Open_NoSessionId_Throws()
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(Envelope("false")),
        });
        var gateway = new IspConfigGateway(new FakePanelTransport(handler), Harness.Clock, Harness.Log);

        var failure = await Assert.ThrowsAsync<IspConfigApiException>(
            () => gateway.OpenSessionAsync(ProviderHarness.Server(), CancellationToken.None));

        Assert.Equal(IspConfigFailure.NotAnApiReply, failure.Failure);
    }

    /// <summary>
    /// The session id is in the body of every call after the sign in, first, and never in an address or a log line.
    /// </summary>
    [Fact]
    public async Task SessionId_IsInTheBodyOnly()
    {
        Harness.Panel.AddClient("acme01");
        await using (var session = await OpenAsync())
        {
            await session.FindClientAsync("acme01", CancellationToken.None);
            await session.ListPackagesAsync(CancellationToken.None);
        }

        var calls = Harness.Panel.Calls.Where(call => call.Method != "login").ToList();
        Assert.NotEmpty(calls);
        Assert.All(calls, call => Assert.Equal("session_id", call.Body.First().Key));
        Assert.All(
            Harness.Panel.Calls,
            call => Assert.DoesNotContain(
                FakeIspConfigPanel.SessionPrefix,
                call.Uri.ToString(),
                StringComparison.Ordinal));
        Assert.All(
            Harness.Log.Lines,
            line => Assert.DoesNotContain(FakeIspConfigPanel.SessionPrefix, line, StringComparison.Ordinal));
    }

    /// <summary>
    /// Each remote function gets its arguments in the order of its PHP signature, because the JSON server passes them
    /// by position.
    /// </summary>
    [Fact]
    public async Task Arguments_FollowTheOrderOfTheFunctionSignatures()
    {
        var client = Harness.Panel.AddClient("acme01");
        var newClient = new IspConfigNewClient("acme02", "Sample-pass-9154", "Sample", "owner@example.test", 1);
        await using (var session = await OpenAsync())
        {
            await session.FindClientAsync("acme01", CancellationToken.None);
            await session.GetClientAsync(client.Id, CancellationToken.None);
            await session.ListClientIdsAsync(CancellationToken.None);
            await session.ListPackagesAsync(CancellationToken.None);
            await session.ListDomainsAsync(client.Id, CancellationToken.None);
            await session.SetLockedAsync(client.Id, true, CancellationToken.None);
            await session.AddClientAsync(newClient, CancellationToken.None);
            await session.AddDomainAsync(client.Id, new IspConfigNewDomain(1, "another.test"), CancellationToken.None);
            await session.DeleteClientAsync(client.Id, CancellationToken.None);
        }

        Assert.Equal(new[] { "username", "password" }, MemberNames("login"));
        Assert.Equal(new[] { "session_id", "username" }, MemberNames("client_get_by_username"));
        Assert.Equal(new[] { "session_id", "client_id" }, MemberNames("client_get"));
        Assert.Equal(new[] { "session_id" }, MemberNames("client_get_all"));
        Assert.Equal(new[] { "session_id" }, MemberNames("client_templates_get_all"));
        Assert.Equal(new[] { "session_id", "client_id" }, MemberNames("client_get_groupid"));
        Assert.Equal(new[] { "session_id", "primary_id" }, MemberNames("sites_web_domain_get"));
        Assert.Equal(new[] { "session_id", "client_id", "reseller_id", "params" }, MemberNames("client_update"));
        Assert.Equal(new[] { "session_id", "reseller_id", "params" }, MemberNames("client_add"));
        Assert.Equal(new[] { "session_id", "client_id", "params", "readonly" }, MemberNames("sites_web_domain_add"));
        Assert.Equal(new[] { "session_id", "client_id" }, MemberNames("client_delete_everything"));
        Assert.Equal(new[] { "session_id" }, MemberNames("logout"));
    }

    /// <summary>The lookup of a client reads the numbers and flags the panel prints as text.</summary>
    [Fact]
    public async Task FindClient_ReadsTheClient()
    {
        var client = Harness.Panel.AddClient("acme01", packageId: 2, locked: true);
        await using var session = await OpenAsync();

        var lookup = await session.FindClientAsync("acme01", CancellationToken.None);

        Assert.True(lookup.TryGet(out var found));
        var expected = new IspConfigClient(client.Id, "acme01", true, 2, FakeIspConfigPanel.DefaultWebServer);
        Assert.Equal(expected, found);
    }

    /// <summary>
    /// The function that finds a client by user name answers the login's <c>sys_user</c> row, so the lookup takes the
    /// client number from it and reads the client record by that number: the lock state, the template and the web
    /// server are the client's own, never the row's.
    /// </summary>
    [Fact]
    public async Task FindClient_NamesTheClientByTheLoginRow_ThenReadsTheClientRecord()
    {
        var client = Harness.Panel.AddClient("acme01", packageId: 2, locked: true);
        await using var session = await OpenAsync();

        await session.FindClientAsync("acme01", CancellationToken.None);

        var methods = Harness.Panel.Calls.Select(call => call.Method).ToArray();
        Assert.Equal(new[] { "login", "client_get_by_username", "client_get" }, methods);
        Assert.Equal(client.Id, int.Parse(Harness.Panel.Calls.Last().Body["client_id"]?.ToString() ?? "0"));
    }

    /// <summary>
    /// A login row that holds nothing but the client number is enough: every field of the client comes from the
    /// client record, whether the panel prints its numbers as JSON numbers or as text.
    /// </summary>
    [Fact]
    public async Task FindClient_ReadsEveryClientFieldFromTheClientRecord()
    {
        await using var session = await OpenOnAsync(method => method switch
        {
            "client_get_by_username" => "{\"userid\":5005,\"username\":\"acme01\",\"client_id\":5}",
            _ => "{\"client_id\":5,\"username\":\"acme01\",\"locked\":\"y\","
                + "\"template_master\":2,\"default_webserver\":3}",
        });

        var lookup = await session.FindClientAsync("acme01", CancellationToken.None);

        Assert.True(lookup.TryGet(out var found));
        Assert.Equal(new IspConfigClient(5, "acme01", true, 2, 3), found);
    }

    /// <summary>The panel's missing client code reads as no client.</summary>
    [Fact]
    public async Task FindClient_MissingClient_IsAbsent()
    {
        await using var session = await OpenAsync();

        var lookup = await session.FindClientAsync("ghost99", CancellationToken.None);

        Assert.Equal(IspConfigOutcome.Absent, lookup.Outcome);
        Assert.Equal(0, Harness.Panel.Count("client_get"));
    }

    /// <summary>
    /// A <c>false</c> or an empty list in place of the login row means the panel holds no such login.
    /// </summary>
    /// <param name="response">The JSON of the <c>response</c> member.</param>
    [Theory]
    [InlineData("false")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("\"\"")]
    public async Task FindClient_NoLoginRow_IsAbsent(string response)
    {
        await using var session = await OpenOnAsync(_ => response);

        var lookup = await session.FindClientAsync("acme01", CancellationToken.None);

        Assert.Equal(IspConfigOutcome.Absent, lookup.Outcome);
    }

    /// <summary>
    /// A login that belongs to no client, such as the panel's own administrator, is no client, and no client record is
    /// asked for.
    /// </summary>
    [Fact]
    public async Task FindClient_LoginOfNoClient_IsAbsent()
    {
        await using var session = await OpenAsync();

        var lookup = await session.FindClientAsync(FakeIspConfigPanel.ClientlessLogin, CancellationToken.None);

        Assert.Equal(IspConfigOutcome.Absent, lookup.Outcome);
        Assert.Equal(0, Harness.Panel.Count("client_get"));
    }

    /// <summary>A login whose client record has gone is no client.</summary>
    [Fact]
    public async Task FindClient_ClientRecordGone_IsAbsent()
    {
        await using var session = await OpenOnAsync(method => method switch
        {
            "client_get_by_username" => "{\"username\":\"acme01\",\"client_id\":\"5\"}",
            _ => "false",
        });

        var lookup = await session.FindClientAsync("acme01", CancellationToken.None);

        Assert.Equal(IspConfigOutcome.Absent, lookup.Outcome);
    }

    /// <summary>A login row that names no client number is not a login row, so the outcome is unknown.</summary>
    [Fact]
    public async Task FindClient_LoginRowWithoutAClientNumber_Throws()
    {
        await using var session = await OpenOnAsync(_ => "{\"username\":\"acme01\"}");

        var failure = await Assert.ThrowsAsync<IspConfigApiException>(
            () => session.FindClientAsync("acme01", CancellationToken.None));

        Assert.Equal(IspConfigFailure.NotAnApiReply, failure.Failure);
    }

    /// <summary>A client record that is not a client record leaves the outcome unknown.</summary>
    [Fact]
    public async Task FindClient_ClientRecordWithoutANumber_Throws()
    {
        await using var session = await OpenOnAsync(method => method switch
        {
            "client_get_by_username" => "{\"username\":\"acme01\",\"client_id\":\"5\"}",
            _ => "{\"username\":\"acme01\"}",
        });

        var failure = await Assert.ThrowsAsync<IspConfigApiException>(
            () => session.FindClientAsync("acme01", CancellationToken.None));

        Assert.Equal(IspConfigFailure.NotAnApiReply, failure.Failure);
    }

    /// <summary>A lookup the remote user may not make is a refusal, and the client record is not asked for.</summary>
    [Fact]
    public async Task FindClient_LookupDenied_IsRefused()
    {
        Harness.Panel.AddClient("acme01");
        Harness.Panel.Deny("client_get_by_username");
        await using var session = await OpenAsync();

        var lookup = await session.FindClientAsync("acme01", CancellationToken.None);

        Assert.True(lookup.TryGetRefusal(out var reason));
        Assert.Equal(PanelRefusalReason.AccessDenied, reason);
        Assert.Equal(0, Harness.Panel.Count("client_get"));
    }

    /// <summary>
    /// A permission the remote user lacks is a refusal for access, and any other code the plugin does not know throws.
    /// </summary>
    [Fact]
    public async Task Calls_PermissionAndUnknownFaults_AreTold()
    {
        Harness.Panel.Deny("client_get_all");
        Harness.Panel.FaultFor["client_templates_get_all"] = "something_new";
        await using var session = await OpenAsync();

        var denied = await session.ListClientIdsAsync(CancellationToken.None);
        var unknown = await Assert.ThrowsAsync<IspConfigApiException>(
            () => session.ListPackagesAsync(CancellationToken.None));

        Assert.False(denied.TryGet(out _, out var reason));
        Assert.Equal(PanelRefusalReason.AccessDenied, reason);
        Assert.Equal(IspConfigFailure.UnrecognisedFault, unknown.Failure);
    }

    /// <summary>
    /// A client without a group is told by a code the plugin does not know, so the outcome of listing its domains is
    /// open and the call throws.
    /// </summary>
    [Fact]
    public async Task ListDomains_ClientWithoutAGroup_Throws()
    {
        var client = Harness.Panel.AddClient("acme01");
        Harness.Panel.FaultFor["client_get_groupid"] = "no_group_found";
        await using var session = await OpenAsync();

        var failure = await Assert.ThrowsAsync<IspConfigApiException>(
            () => session.ListDomainsAsync(client.Id, CancellationToken.None));

        Assert.Equal(IspConfigFailure.UnrecognisedFault, failure.Failure);
    }

    /// <summary>Only main templates are packages, with their numbers.</summary>
    [Fact]
    public async Task ListPackages_KeepsOnlyMainTemplates()
    {
        await using var session = await OpenAsync();

        var packages = await session.ListPackagesAsync(CancellationToken.None);

        Assert.True(packages.TryGet(out var offered, out _));
        Assert.NotNull(offered);
        var expected = new[] { new IspConfigPackage(1, "starter"), new IspConfigPackage(2, "business") };
        Assert.Equal(expected, offered.ToArray());
    }

    /// <summary>The domains of a client are found through its group number and the kind of site.</summary>
    [Fact]
    public async Task ListDomains_AsksForThePrimarySitesOfTheClientsGroup()
    {
        var client = Harness.Panel.AddClient("acme01");
        Harness.Panel.AddClient("other01", domain: "other.test");
        await using var session = await OpenAsync();

        var domains = await session.ListDomainsAsync(client.Id, CancellationToken.None);

        Assert.True(domains.TryGet(out var names));
        Assert.NotNull(names);
        Assert.Equal(new[] { "example.test" }, names.ToArray());
        var call = Harness.Panel.Calls.Last(candidate => candidate.Method == "sites_web_domain_get");
        var expectedFilter = "{\"sys_groupid\":" + client.GroupId + ",\"type\":\"vhost\"}";
        Assert.Equal(expectedFilter, call.Body["primary_id"]?.ToJsonString());
    }

    /// <summary>
    /// The domains of a client that is not there are told by a text the plugin does not place for that function, so
    /// the call throws instead of answering an empty list.
    /// </summary>
    [Fact]
    public async Task ListDomains_MissingClient_Throws()
    {
        await using var session = await OpenAsync();

        var failure = await Assert.ThrowsAsync<IspConfigApiException>(
            () => session.ListDomainsAsync(999, CancellationToken.None));

        Assert.Equal(IspConfigFailure.UnrecognisedFault, failure.Failure);
    }

    /// <summary>
    /// A write the panel's validation rejects is a refusal with the reason of that write: the password for a password
    /// change, other for the rest.
    /// </summary>
    [Fact]
    public async Task Writes_RejectedData_GiveTheReasonOfTheWrite()
    {
        var client = Harness.Panel.AddClient("acme01");
        Harness.Panel.FaultFor["client_update"] = "data_processing_error";
        Harness.Panel.FaultFor["client_add"] = "data_processing_error";
        Harness.Panel.FaultFor["sites_web_domain_add"] = "data_processing_error";
        var newClient = new IspConfigNewClient("acme02", "Sample-pass-9154", "Sample", "owner@example.test", 1);
        await using var session = await OpenAsync();

        var password = await session.SetPasswordAsync(client.Id, "Fresh-pass-6071", CancellationToken.None);
        var locked = await session.SetLockedAsync(client.Id, true, CancellationToken.None);
        var package = await session.SetPackageAsync(client.Id, 2, CancellationToken.None);
        var added = await session.AddClientAsync(newClient, CancellationToken.None);
        var domain = new IspConfigNewDomain(1, "another.test");
        var site = await session.AddDomainAsync(client.Id, domain, CancellationToken.None);

        Assert.True(password.TryGetRefusal(out var passwordReason));
        Assert.Equal(PanelRefusalReason.PasswordRejected, passwordReason);
        Assert.True(locked.TryGetRefusal(out var lockedReason));
        Assert.Equal(PanelRefusalReason.Other, lockedReason);
        Assert.True(package.TryGetRefusal(out var packageReason));
        Assert.Equal(PanelRefusalReason.PackageUnknown, packageReason);
        Assert.False(added.TryGet(out _, out var addedReason));
        Assert.Equal(PanelRefusalReason.Other, addedReason);
        Assert.True(site.TryGetRefusal(out var siteReason));
        Assert.Equal(PanelRefusalReason.Other, siteReason);
    }

    /// <summary>
    /// A client add for a user name that a login already holds is answered by the panel with the two lines of its
    /// validation, and the plugin reads that as a refusal: nothing is written and the holder is left as it was.
    /// </summary>
    /// <param name="username">The user name a login holds already.</param>
    [Theory]
    [InlineData("acme01")]
    [InlineData(FakeIspConfigPanel.ClientlessLogin)]
    public async Task AddClient_UsernameTaken_IsRefusedAndNothingIsWritten(string username)
    {
        var holder = Harness.Panel.AddClient("acme01", packageId: 2);
        var newClient = new IspConfigNewClient(username, "Sample-pass-9154", "Sample", "owner@example.test", 1);
        await using var session = await OpenAsync();

        var added = await session.AddClientAsync(newClient, CancellationToken.None);

        Assert.False(added.TryGet(out _, out var reason));
        Assert.Equal(PanelRefusalReason.Other, reason);
        Assert.Same(holder, Assert.Single(Harness.Panel.Clients));
        Assert.Equal(2, holder.PackageId);
        Assert.Equal("Initial-pass-2210", holder.Password);
    }

    /// <summary>
    /// A client add whose fault the plugin cannot place is not a refusal: what the panel did is not known, so the call
    /// throws and the retry decides.
    /// </summary>
    [Fact]
    public async Task AddClient_FaultOfUnknownText_Throws()
    {
        Harness.Panel.FaultFor["client_add"] = "database_error";
        var newClient = new IspConfigNewClient("acme02", "Sample-pass-9154", "Sample", "owner@example.test", 1);
        await using var session = await OpenAsync();

        var failure = await Assert.ThrowsAsync<IspConfigApiException>(
            () => session.AddClientAsync(newClient, CancellationToken.None));

        Assert.Equal(IspConfigFailure.UnrecognisedFault, failure.Failure);
    }
}
