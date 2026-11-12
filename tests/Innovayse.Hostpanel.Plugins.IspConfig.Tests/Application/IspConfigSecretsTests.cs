using System.Net;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.IspConfig.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.IspConfig.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Tests.Application;

/// <summary>
/// No credential, password, session id or panel sentence reaches a log line, an address, or the printed form of a
/// context or a result.
/// </summary>
public sealed class IspConfigSecretsTests
{
    /// <summary>Gets the harness the test runs on.</summary>
    private ProviderHarness Harness { get; } = new();

    /// <summary>
    /// After successful, refused and failing operations, the log holds none of the secrets and none of the panel's own
    /// sentence, which echoes the caller's input.
    /// </summary>
    [Fact]
    public async Task Operations_NeverLogASecret()
    {
        var secrets = new[]
        {
            FakeIspConfigPanel.RemoteSecret,
            ProviderHarness.SamplePassword,
            ProviderHarness.NewPassword,
            FakeIspConfigPanel.SessionPrefix,
            "Failed for",
        };
        var server = ProviderHarness.Server();
        var service = ProviderHarness.Service("acme01");

        var suspend = new PanelSuspendContext(server, service, "overdue");

        await Harness.Provider.CreateAccountAsync(ProviderHarness.Create(), CancellationToken.None);
        await Harness.Provider.ChangePasswordAsync(
            new PanelChangePasswordContext(server, service, ProviderHarness.NewPassword),
            CancellationToken.None);
        await Harness.Provider.SuspendAccountAsync(suspend, CancellationToken.None);
        Harness.Panel.FaultFor["client_update"] = "data_processing_error";
        await Harness.Provider.UnsuspendAccountAsync(new PanelAccountContext(server, service), CancellationToken.None);
        Harness.Panel.FaultFor["client_add"] = "data_processing_error";
        await Harness.Provider.CreateAccountAsync(ProviderHarness.Create(username: "acme02"), CancellationToken.None);
        Harness.Panel.FaultFor.Clear();
        var wrongServer = ProviderHarness.Server(secret: "wrong-secret-0001");
        await Assert.ThrowsAsync<IspConfigAccessRejectedException>(
            () => Harness.Provider.SuspendAccountAsync(
                new PanelSuspendContext(wrongServer, service, "overdue"),
                CancellationToken.None));
        Harness.Panel.ForcedStatus = HttpStatusCode.InternalServerError;
        await Assert.ThrowsAnyAsync<Exception>(
            () => Harness.Provider.CreateAccountAsync(
                ProviderHarness.Create(username: "acme03"),
                CancellationToken.None));
        await Harness.Provider.TestConnectionAsync(new PanelTestConnectionContext(server), CancellationToken.None);

        Assert.NotEmpty(Harness.Log.Lines);
        foreach (var line in Harness.Log.Lines)
        {
            foreach (var secret in secrets.Append("wrong-secret-0001"))
            {
                Assert.DoesNotContain(secret, line, StringComparison.Ordinal);
            }
        }
    }

    /// <summary>
    /// No address the plugin calls holds a credential, a password, a session id or an account name: the query is the
    /// function name alone.
    /// </summary>
    [Fact]
    public async Task Addresses_HoldOnlyTheFunctionName()
    {
        await Harness.Provider.CreateAccountAsync(ProviderHarness.Create(), CancellationToken.None);
        await Harness.Provider.ChangePasswordAsync(
            new PanelChangePasswordContext(
                ProviderHarness.Server(),
                ProviderHarness.Service("acme01"),
                ProviderHarness.NewPassword),
            CancellationToken.None);

        Assert.NotEmpty(Harness.Panel.Calls);
        Assert.All(Harness.Panel.Calls, call => Assert.Matches("^\\?[a-z_]+$", call.Uri.Query));
        Assert.All(Harness.Panel.Calls, call => Assert.Equal("/remote/json.php", call.Uri.AbsolutePath));
    }

    /// <summary>
    /// The results and the contexts the host prints show neither the account's password nor the server's secrets.
    /// </summary>
    [Fact]
    public async Task Results_PrintWithoutSecrets()
    {
        var created = await Harness.Provider.CreateAccountAsync(ProviderHarness.Create(), CancellationToken.None);

        ProvisioningContract.AssertHidesSecrets(
            created,
            ProviderHarness.SamplePassword,
            FakeIspConfigPanel.RemoteSecret);
        ProvisioningContract.AssertHidesSecrets(
            ProviderHarness.Create(),
            ProviderHarness.SamplePassword,
            FakeIspConfigPanel.RemoteSecret);
        ProvisioningContract.AssertHidesSecrets(
            new PanelChangePasswordContext(
                ProviderHarness.Server(),
                ProviderHarness.Service("acme01"),
                ProviderHarness.NewPassword),
            ProviderHarness.NewPassword,
            FakeIspConfigPanel.RemoteSecret);
    }
}
