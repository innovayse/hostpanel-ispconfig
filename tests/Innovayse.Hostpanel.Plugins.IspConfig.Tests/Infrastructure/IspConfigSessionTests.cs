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
/// The gateway and the session it opens: signing in and out, the order of the arguments each remote function takes, and
/// the way answers become the plugin's own results.
/// </summary>
public sealed class IspConfigSessionTests
{
    /// <summary>The backslash, which starts a JSON escape; a test writes an escape into a JSON text with it, so the C# source holds none.</summary>
    private static readonly string Backslash = new((char)0x5C, 1);

    /// <summary>Gets the harness whose panel the sessions talk to.</summary>
    private ProviderHarness Harness { get; } = new();

    /// <summary>Opens a session on the sample server.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The session.</returns>
    private Task<IIspConfigSession> OpenAsync(CancellationToken ct = default)
    {
        return new IspConfigGateway(Harness.Transport, Harness.Log).OpenSessionAsync(ProviderHarness.Server(), ct);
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

    /// <summary>A call cancelled while the panel works still ends with the sign out, which runs on its own limit.</summary>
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

    /// <summary>A sign out the panel fails does not throw and does not hide the work's own answer, and the log holds no secret.</summary>
    [Fact]
    public async Task Dispose_SignOutFails_DoesNotThrow()
    {
        Harness.Panel.StatusFor["logout"] = HttpStatusCode.BadGateway;
        var session = await OpenAsync();

        await session.DisposeAsync();

        Assert.Contains(Harness.Log.Lines, line => line.Contains("sign out failed", StringComparison.Ordinal));
        Assert.All(Harness.Log.Lines, line => Assert.DoesNotContain(FakeIspConfigPanel.SessionPrefix, line, StringComparison.Ordinal));
    }

    /// <summary>A server without a remote user or password throws the typed exception and no client is created.</summary>
    [Fact]
    public async Task Open_NotConfigured_ThrowsBeforeAnyRequest()
    {
        var gateway = new IspConfigGateway(Harness.Transport, Harness.Log);

        await Assert.ThrowsAsync<IspConfigNotConfiguredException>(() => gateway.OpenSessionAsync(ProviderHarness.Server(secret: null), CancellationToken.None));

        Assert.Equal(0, Harness.Transport.ClientsCreated);
        Assert.Empty(Harness.Panel.Calls);
    }

    /// <summary>A refused sign in throws the typed exception, whose text holds nothing of the credentials.</summary>
    [Fact]
    public async Task Open_WrongPassword_ThrowsAccessRejected()
    {
        var gateway = new IspConfigGateway(Harness.Transport, Harness.Log);

        var failure = await Assert.ThrowsAsync<IspConfigAccessRejectedException>(() => gateway.OpenSessionAsync(ProviderHarness.Server(secret: "wrong-secret-0001"), CancellationToken.None));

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
            Content = new StringContent("{\"code\":\"ok\",\"message\":\"\",\"response\":\"bad" + Backslash + "u0001id\"}"),
        });
        var gateway = new IspConfigGateway(new FakePanelTransport(handler), Harness.Log);

        var failure = await Assert.ThrowsAsync<IspConfigApiException>(() => gateway.OpenSessionAsync(ProviderHarness.Server(), CancellationToken.None));

        Assert.Equal(IspConfigFailure.NotAnApiReply, failure.Failure);
    }

    /// <summary>A sign in whose answer holds no text for the session id throws.</summary>
    [Fact]
    public async Task Open_NoSessionId_Throws()
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{\"code\":\"ok\",\"message\":\"\",\"response\":false}"),
        });
        var gateway = new IspConfigGateway(new FakePanelTransport(handler), Harness.Log);

        var failure = await Assert.ThrowsAsync<IspConfigApiException>(() => gateway.OpenSessionAsync(ProviderHarness.Server(), CancellationToken.None));

        Assert.Equal(IspConfigFailure.NotAnApiReply, failure.Failure);
    }

    /// <summary>The session id is in the body of every call after the sign in, first, and never in an address or a log line.</summary>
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
        Assert.All(Harness.Panel.Calls, call => Assert.DoesNotContain(FakeIspConfigPanel.SessionPrefix, call.Uri.ToString(), StringComparison.Ordinal));
        Assert.All(Harness.Log.Lines, line => Assert.DoesNotContain(FakeIspConfigPanel.SessionPrefix, line, StringComparison.Ordinal));
    }

    /// <summary>Each remote function gets its arguments in the order of its PHP signature, because the JSON server passes them by position.</summary>
    [Fact]
    public async Task Arguments_FollowTheOrderOfTheFunctionSignatures()
    {
        var client = Harness.Panel.AddClient("acme01");
        await using (var session = await OpenAsync())
        {
            await session.FindClientAsync("acme01", CancellationToken.None);
            await session.GetClientAsync(client.Id, CancellationToken.None);
            await session.ListClientIdsAsync(CancellationToken.None);
            await session.ListPackagesAsync(CancellationToken.None);
            await session.ListDomainsAsync(client.Id, CancellationToken.None);
            await session.SetLockedAsync(client.Id, true, CancellationToken.None);
            await session.AddClientAsync(new IspConfigNewClient("acme02", "Sample-pass-9154", "Sample", "owner@example.test", 1), CancellationToken.None);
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
        Assert.Equal(new IspConfigClient(client.Id, "acme01", true, 2, FakeIspConfigPanel.DefaultWebServer), found);
    }

    /// <summary>The panel's missing client code reads as no client.</summary>
    [Fact]
    public async Task FindClient_MissingClient_IsAbsent()
    {
        await using var session = await OpenAsync();

        var lookup = await session.FindClientAsync("ghost99", CancellationToken.None);

        Assert.Equal(IspConfigOutcome.Absent, lookup.Outcome);
    }

    /// <summary>A record whose numbers arrive as JSON numbers is read like one that prints them as text.</summary>
    [Fact]
    public async Task FindClient_NumbersAsJsonNumbers_AreRead()
    {
        var handler = new StubHandler(request => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(request.RequestUri?.Query == "?login"
                ? "{\"code\":\"ok\",\"message\":\"\",\"response\":\"s1\"}"
                : "{\"code\":\"ok\",\"message\":\"\",\"response\":{\"client_id\":5,\"username\":\"acme01\",\"locked\":\"n\",\"template_master\":2,\"default_webserver\":3}}"),
        });
        await using var session = await new IspConfigGateway(new FakePanelTransport(handler), Harness.Log).OpenSessionAsync(ProviderHarness.Server(), CancellationToken.None);

        var lookup = await session.FindClientAsync("acme01", CancellationToken.None);

        Assert.True(lookup.TryGet(out var found));
        Assert.Equal(new IspConfigClient(5, "acme01", false, 2, 3), found);
    }

    /// <summary>A <c>false</c> or an empty list in place of the record means the panel holds no such client.</summary>
    /// <param name="response">The JSON of the <c>response</c> member.</param>
    [Theory]
    [InlineData("false")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("\"\"")]
    public async Task FindClient_NoRecord_IsAbsent(string response)
    {
        var handler = new StubHandler(request => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(request.RequestUri?.Query == "?login"
                ? "{\"code\":\"ok\",\"message\":\"\",\"response\":\"s1\"}"
                : "{\"code\":\"ok\",\"message\":\"\",\"response\":" + response + "}"),
        });
        await using var session = await new IspConfigGateway(new FakePanelTransport(handler), Harness.Log).OpenSessionAsync(ProviderHarness.Server(), CancellationToken.None);

        var lookup = await session.FindClientAsync("acme01", CancellationToken.None);

        Assert.Equal(IspConfigOutcome.Absent, lookup.Outcome);
    }

    /// <summary>A record that is not a client record leaves the outcome unknown.</summary>
    [Fact]
    public async Task FindClient_RecordWithoutANumber_Throws()
    {
        var handler = new StubHandler(request => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(request.RequestUri?.Query == "?login"
                ? "{\"code\":\"ok\",\"message\":\"\",\"response\":\"s1\"}"
                : "{\"code\":\"ok\",\"message\":\"\",\"response\":{\"username\":\"acme01\"}}"),
        });
        await using var session = await new IspConfigGateway(new FakePanelTransport(handler), Harness.Log).OpenSessionAsync(ProviderHarness.Server(), CancellationToken.None);

        var failure = await Assert.ThrowsAsync<IspConfigApiException>(() => session.FindClientAsync("acme01", CancellationToken.None));

        Assert.Equal(IspConfigFailure.NotAnApiReply, failure.Failure);
    }

    /// <summary>A permission the remote user lacks is a refusal for access, and any other code the plugin does not know throws.</summary>
    [Fact]
    public async Task Calls_PermissionAndUnknownFaults_AreTold()
    {
        Harness.Panel.Deny("client_get_all");
        Harness.Panel.FaultFor["client_templates_get_all"] = "something_new";
        await using var session = await OpenAsync();

        var denied = await session.ListClientIdsAsync(CancellationToken.None);
        var unknown = await Assert.ThrowsAsync<IspConfigApiException>(() => session.ListPackagesAsync(CancellationToken.None));

        Assert.False(denied.TryGet(out _, out var reason));
        Assert.Equal(PanelRefusalReason.AccessDenied, reason);
        Assert.Equal(IspConfigFailure.UnrecognisedFault, unknown.Failure);
    }

    /// <summary>Only main templates are packages, with their numbers.</summary>
    [Fact]
    public async Task ListPackages_KeepsOnlyMainTemplates()
    {
        await using var session = await OpenAsync();

        var packages = await session.ListPackagesAsync(CancellationToken.None);

        Assert.True(packages.TryGet(out var offered, out _));
        Assert.NotNull(offered);
        Assert.Equal(new[] { new IspConfigPackage(1, "starter"), new IspConfigPackage(2, "business") }, offered.ToArray());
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
        var filter = Harness.Panel.Calls.Last(call => call.Method == "sites_web_domain_get").Body["primary_id"]?.ToJsonString();
        Assert.Equal("{\"sys_groupid\":" + client.GroupId + ",\"type\":\"vhost\"}", filter);
    }

    /// <summary>The domains of a client that is not there are no client, not an empty list.</summary>
    [Fact]
    public async Task ListDomains_MissingClient_IsAbsent()
    {
        await using var session = await OpenAsync();

        var domains = await session.ListDomainsAsync(999, CancellationToken.None);

        Assert.Equal(IspConfigOutcome.Absent, domains.Outcome);
    }

    /// <summary>A write the panel's validation rejects is a refusal with the reason of that write: the password for a password change, other for the rest.</summary>
    [Fact]
    public async Task Writes_RejectedData_GiveTheReasonOfTheWrite()
    {
        var client = Harness.Panel.AddClient("acme01");
        Harness.Panel.FaultFor["client_update"] = IspConfigFaultCodes.DataProcessingError;
        Harness.Panel.FaultFor["client_add"] = IspConfigFaultCodes.DataProcessingError;
        Harness.Panel.FaultFor["sites_web_domain_add"] = IspConfigFaultCodes.DataProcessingError;
        await using var session = await OpenAsync();

        var password = await session.SetPasswordAsync(client.Id, "Fresh-pass-6071", CancellationToken.None);
        var locked = await session.SetLockedAsync(client.Id, true, CancellationToken.None);
        var package = await session.SetPackageAsync(client.Id, 2, CancellationToken.None);
        var added = await session.AddClientAsync(new IspConfigNewClient("acme02", "Sample-pass-9154", "Sample", "owner@example.test", 1), CancellationToken.None);
        var site = await session.AddDomainAsync(client.Id, new IspConfigNewDomain(1, "another.test"), CancellationToken.None);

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
}
