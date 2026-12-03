using System.Net;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.IspConfig.Application;
using Innovayse.Hostpanel.Plugins.IspConfig.Tests.Support;
using Microsoft.Extensions.Configuration;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Tests.Application;

/// <summary>
/// The connection test: it answers for every server, never throws for a panel that cannot be reached, changes nothing
/// and always signs out.
/// </summary>
public sealed class IspConfigConnectionTests
{
    /// <summary>Gets the harness the test runs on.</summary>
    private ProviderHarness Harness { get; } = new();

    /// <summary>Tests the connection of a server.</summary>
    /// <param name="server">The server.</param>
    /// <returns>The result.</returns>
    private Task<PanelConnectionTestResult> TestAsync(PanelServerConnection? server = null)
    {
        var context = new PanelTestConnectionContext(server ?? ProviderHarness.Server());
        return Harness.Provider.TestConnectionAsync(context, CancellationToken.None);
    }

    /// <summary>
    /// A reachable panel with accepted credentials connects, reports its client count and version, and the session
    /// is signed out.
    /// </summary>
    [Fact]
    public async Task TestConnection_Reachable_ConnectsWithTheClientCount()
    {
        Harness.Panel.AddClient("acme01");
        Harness.Panel.AddClient("acme02");

        var result = await TestAsync();

        Assert.Equal(PanelConnectionOutcome.Connected, result.Outcome);
        Assert.Equal(2, result.AccountCount);
        Assert.Equal("3.2.11", result.Version);
        Assert.Equal(0, Harness.Panel.OpenSessions);
        Assert.Equal(1, Harness.Panel.SignOuts);
    }

    /// <summary>The test changes nothing on the panel: it only signs in, reads and signs out.</summary>
    [Fact]
    public async Task TestConnection_ChangesNothing()
    {
        await TestAsync();

        var methods = Harness.Panel.Calls.Select(call => call.Method).ToArray();
        Assert.Equal(new[] { "login", "client_get_all", "server_get_app_version", "logout" }, methods);
    }

    /// <summary>A server without a remote user or password is not configured, and nothing is sent.</summary>
    /// <param name="username">The remote user.</param>
    /// <param name="secret">The password.</param>
    [Theory]
    [InlineData(null, "secret")]
    [InlineData("remote-admin", null)]
    [InlineData("", "secret")]
    public async Task TestConnection_MissingCredentials_IsNotConfigured(string? username, string? secret)
    {
        var result = await TestAsync(ProviderHarness.Server(secret, username));

        Assert.Equal(PanelConnectionOutcome.NotConfigured, result.Outcome);
        Assert.Empty(Harness.Panel.Calls);
    }

    /// <summary>A password the panel refuses is a failed authentication.</summary>
    [Fact]
    public async Task TestConnection_WrongPassword_IsAuthenticationFailed()
    {
        var result = await TestAsync(ProviderHarness.Server(secret: "wrong-secret-0001"));

        Assert.Equal(PanelConnectionOutcome.AuthenticationFailed, result.Outcome);
    }

    /// <summary>
    /// A remote user that signs in but may not list clients is a failed authentication, and the session is still
    /// signed out.
    /// </summary>
    [Fact]
    public async Task TestConnection_NoPermissionToListClients_IsAuthenticationFailed()
    {
        Harness.Panel.Deny("client_get_all");

        var result = await TestAsync();

        Assert.Equal(PanelConnectionOutcome.AuthenticationFailed, result.Outcome);
        Assert.Equal(0, Harness.Panel.OpenSessions);
    }

    /// <summary>HTTP 401 is a failed authentication.</summary>
    [Fact]
    public async Task TestConnection_Unauthorized_IsAuthenticationFailed()
    {
        Harness.Panel.ForcedStatus = HttpStatusCode.Unauthorized;

        var result = await TestAsync();

        Assert.Equal(PanelConnectionOutcome.AuthenticationFailed, result.Outcome);
    }

    /// <summary>
    /// A server error, a page that is not the API, an unknown fault and a failure after the sign in are all
    /// unreachable, and the session is signed out.
    /// </summary>
    /// <param name="scenario">Which failure to stage.</param>
    [Theory]
    [InlineData("server-error")]
    [InlineData("not-the-api")]
    [InlineData("unknown-fault")]
    [InlineData("failure-after-login")]
    public async Task TestConnection_Failures_AreUnreachable(string scenario)
    {
        switch (scenario)
        {
            case "server-error":
                Harness.Panel.ForcedStatus = HttpStatusCode.InternalServerError;
                break;
            case "not-the-api":
                Harness.Panel.ForcedStatus = HttpStatusCode.OK;
                Harness.Panel.ForcedBody = "<html>welcome</html>";
                break;
            case "unknown-fault":
                Harness.Panel.FaultFor["client_get_all"] = "something_new";
                break;
            default:
                Harness.Panel.StatusFor["client_get_all"] = HttpStatusCode.BadGateway;
                break;
        }

        var result = await TestAsync();

        Assert.Equal(PanelConnectionOutcome.Unreachable, result.Outcome);
        Assert.Equal(0, Harness.Panel.OpenSessions);
    }

    /// <summary>
    /// A panel that cannot be reached at all is unreachable, not an exception, and the log holds no address or secret.
    /// </summary>
    [Fact]
    public async Task TestConnection_ConnectionRefused_IsUnreachable()
    {
        var log = new RecordingLogger<IspConfigProvisioningProvider>();
        var transport = new FakePanelTransport(new UnreachablePanel());
        var provider = new IspConfigProvisioningProvider(new ConfigurationBuilder().Build(), log, transport);

        var result = await provider.TestConnectionAsync(
            new PanelTestConnectionContext(ProviderHarness.Server()),
            CancellationToken.None);

        Assert.Equal(PanelConnectionOutcome.Unreachable, result.Outcome);
        Assert.All(log.Lines, line => Assert.DoesNotContain(ProviderHarness.Hostname, line, StringComparison.Ordinal));
        Assert.All(
            log.Lines,
            line => Assert.DoesNotContain(FakeIspConfigPanel.RemoteSecret, line, StringComparison.Ordinal));
    }

    /// <summary>
    /// A panel that never sends its headers is unreachable too, not an exception: the timed out failure is told apart
    /// from a cancellation by the caller's own token.
    /// </summary>
    [Fact]
    public async Task TestConnection_HeadersNeverArrive_IsUnreachable()
    {
        var log = new RecordingLogger<IspConfigProvisioningProvider>();
        var transport = new FakePanelTransport(new TimedOutPanel());
        var provider = new IspConfigProvisioningProvider(new ConfigurationBuilder().Build(), log, transport);

        var result = await provider.TestConnectionAsync(
            new PanelTestConnectionContext(ProviderHarness.Server()),
            CancellationToken.None);

        Assert.Equal(PanelConnectionOutcome.Unreachable, result.Outcome);
        Assert.All(log.Lines, line => Assert.DoesNotContain(ProviderHarness.Hostname, line, StringComparison.Ordinal));
    }

    /// <summary>A cancelled test is a cancellation, not an unreachable panel.</summary>
    [Fact]
    public async Task TestConnection_Cancelled_PropagatesTheCancellation()
    {
        using var source = new CancellationTokenSource();
        await source.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => Harness.Provider.TestConnectionAsync(
                new PanelTestConnectionContext(ProviderHarness.Server()),
                source.Token));
    }

    /// <summary>A remote user that may not read the version still connects, with no version.</summary>
    [Fact]
    public async Task TestConnection_VersionNotPermitted_ConnectsWithoutAVersion()
    {
        Harness.Panel.Deny("server_get_app_version");

        var result = await TestAsync();

        Assert.Equal(PanelConnectionOutcome.Connected, result.Outcome);
        Assert.Null(result.Version);
    }

    /// <summary>A panel that answers the version call with a fault the plugin does not know still connects, with no version.</summary>
    [Fact]
    public async Task TestConnection_VersionAnswersAnUnknownFault_ConnectsWithoutAVersion()
    {
        Harness.Panel.FaultFor["server_get_app_version"] = "something_else";

        var result = await TestAsync();

        Assert.Equal(PanelConnectionOutcome.Connected, result.Outcome);
        Assert.Null(result.Version);
        Assert.Equal(0, Harness.Panel.OpenSessions);
    }
}
