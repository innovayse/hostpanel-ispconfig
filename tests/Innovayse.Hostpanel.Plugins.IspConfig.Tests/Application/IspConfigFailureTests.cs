using System.Net;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.IspConfig.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.IspConfig.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Tests.Application;

/// <summary>
/// What happens when the outcome is unknown or the server is wrong, for every operation that talks to the panel: it
/// throws so the host retries, a cancellation passes through, the session is signed out, and no secret is in what is
/// thrown.
/// </summary>
public sealed class IspConfigFailureTests
{
    /// <summary>The names of the values no exception message may hold.</summary>
    private static readonly string[] Forbidden =
    [
        FakeIspConfigPanel.RemoteSecret,
        FakeIspConfigPanel.RemoteUser,
        FakeIspConfigPanel.SessionPrefix,
        ProviderHarness.SamplePassword,
        ProviderHarness.NewPassword,
        ProviderHarness.Hostname,
        "acme01",
    ];

    /// <summary>Gets the harness the test runs on.</summary>
    private ProviderHarness Harness { get; } = new();

    /// <summary>Builds every operation that talks to the panel, each as a call the test can run.</summary>
    /// <param name="ct">The token every call is given.</param>
    /// <param name="server">The server every call is for.</param>
    /// <returns>The operations by name.</returns>
    private (string Name, Func<Task> Call)[] Operations(CancellationToken ct, PanelServerConnection server)
    {
        var service = ProviderHarness.Service("acme01");
        var create = ProviderHarness.Create() with { Server = server };
        return
        [
            ("create", () => Harness.Provider.CreateAccountAsync(create, ct)),
            ("suspend", () => Harness.Provider.SuspendAccountAsync(
                new PanelSuspendContext(server, service, "overdue"),
                ct)),
            ("unsuspend", () => Harness.Provider.UnsuspendAccountAsync(
                new PanelAccountContext(server, service),
                ct)),
            ("terminate", () => Harness.Provider.TerminateAccountAsync(
                new PanelTerminateContext(server, service, "cancelled"),
                ct)),
            ("change package", () => Harness.Provider.ChangePackageAsync(
                new PanelChangePackageContext(server, service, new PanelPackage("business")),
                ct)),
            ("change password", () => Harness.Provider.ChangePasswordAsync(
                new PanelChangePasswordContext(server, service, ProviderHarness.NewPassword),
                ct)),
            ("list accounts", () => Harness.Provider.ListAccountsAsync(
                new PanelListAccountsContext(server, null),
                ct)),
        ];
    }

    /// <summary>
    /// A server error leaves the outcome unknown for every operation: each throws instead of answering.
    /// </summary>
    [Fact]
    public async Task EveryOperation_ServerError_Throws()
    {
        Harness.Panel.AddClient("acme01");
        Harness.Panel.ForcedStatus = HttpStatusCode.BadGateway;

        foreach (var (_, call) in Operations(CancellationToken.None, ProviderHarness.Server()))
        {
            await Assert.ThrowsAsync<IspConfigApiException>(call);
        }
    }

    /// <summary>
    /// A failure after the sign in throws for every operation that looks the account up, and the session is still
    /// signed out.
    /// </summary>
    [Fact]
    public async Task EveryOperation_FailureAfterSignIn_ThrowsAndSignsOut()
    {
        Harness.Panel.AddClient("acme01");
        Harness.Panel.StatusFor["client_get_by_username"] = HttpStatusCode.InternalServerError;
        Harness.Panel.StatusFor["client_get_all"] = HttpStatusCode.InternalServerError;

        foreach (var (_, call) in Operations(CancellationToken.None, ProviderHarness.Server()))
        {
            await Assert.ThrowsAsync<IspConfigApiException>(call);
        }

        Assert.True(Harness.Panel.SessionsOpened > 0);
        Assert.Equal(0, Harness.Panel.OpenSessions);
        Assert.Equal(Harness.Panel.SessionsOpened, Harness.Panel.SignOuts);
    }

    /// <summary>
    /// An answer with a fault code the plugin does not know leaves the outcome open for every operation.
    /// </summary>
    [Fact]
    public async Task EveryOperation_UnknownFault_Throws()
    {
        Harness.Panel.AddClient("acme01");
        Harness.Panel.FaultFor["client_get_by_username"] = "something_new";
        Harness.Panel.FaultFor["client_get_all"] = "something_new";

        foreach (var (_, call) in Operations(CancellationToken.None, ProviderHarness.Server()))
        {
            await Assert.ThrowsAsync<IspConfigApiException>(call);
        }

        Assert.Equal(0, Harness.Panel.OpenSessions);
    }

    /// <summary>
    /// A cancelled call passes the cancellation on for every operation, instead of turning it into an answer.
    /// </summary>
    [Fact]
    public async Task EveryOperation_Cancelled_PropagatesTheCancellation()
    {
        Harness.Panel.AddClient("acme01");
        using var source = new CancellationTokenSource();
        await source.CancelAsync();

        foreach (var (_, call) in Operations(source.Token, ProviderHarness.Server()))
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(call);
        }

        Assert.Empty(Harness.Panel.Calls);
    }

    /// <summary>
    /// A call cancelled while the panel is working passes the cancellation on and still signs out, for every operation
    /// that looks the account up.
    /// </summary>
    [Fact]
    public async Task EveryOperation_CancelledMidway_PropagatesAndSignsOut()
    {
        Harness.Panel.AddClient("acme01");
        var count = Operations(CancellationToken.None, ProviderHarness.Server()).Length;

        for (var index = 0; index < count; index++)
        {
            using var source = new CancellationTokenSource();
            Harness.Panel.OnRequest = method =>
            {
                if (method is "client_get_by_username" or "client_get_all")
                {
                    source.Cancel();
                }
            };

            var call = Operations(source.Token, ProviderHarness.Server())[index].Call;

            await Assert.ThrowsAnyAsync<OperationCanceledException>(call);
        }

        Assert.Equal(0, Harness.Panel.OpenSessions);
        Assert.Equal(Harness.Panel.SessionsOpened, Harness.Panel.SignOuts);
    }

    /// <summary>
    /// A server without a usable remote user or password is a wrong setting: every operation throws the typed
    /// exception and sends nothing.
    /// </summary>
    [Fact]
    public async Task EveryOperation_NotConfigured_ThrowsBeforeAnyRequest()
    {
        foreach (var (_, call) in Operations(CancellationToken.None, ProviderHarness.Server(secret: null)))
        {
            await Assert.ThrowsAsync<IspConfigNotConfiguredException>(call);
        }

        Assert.Empty(Harness.Panel.Calls);
    }

    /// <summary>
    /// A password the panel refuses is a wrong setting: every operation throws the typed exception, and no session is
    /// left open.
    /// </summary>
    [Fact]
    public async Task EveryOperation_WrongPassword_ThrowsAccessRejected()
    {
        var wrong = ProviderHarness.Server(secret: "wrong-secret-0001");

        foreach (var (_, call) in Operations(CancellationToken.None, wrong))
        {
            var failure = await Assert.ThrowsAsync<IspConfigAccessRejectedException>(call);
            Assert.DoesNotContain("wrong-secret-0001", failure.Message, StringComparison.Ordinal);
        }

        Assert.Equal(0, Harness.Panel.OpenSessions);
    }

    /// <summary>
    /// What is thrown for a server error, a page that is not the API or an unknown fault holds no credential,
    /// session, password, account name or address, for every operation.
    /// </summary>
    /// <param name="scenario">Which failure to stage.</param>
    [Theory]
    [InlineData("server-error")]
    [InlineData("not-the-api")]
    [InlineData("unknown-fault")]
    [InlineData("denied-status")]
    public async Task Exceptions_NeverCarrySecretsOrNames(string scenario)
    {
        Harness.Panel.AddClient("acme01");
        switch (scenario)
        {
            case "server-error":
                Harness.Panel.ForcedStatus = HttpStatusCode.InternalServerError;
                Harness.Panel.ForcedBody =
                    "trace with acme01 and Sample-pass-9154 and remote-secret-4821 on isp.example.test";
                break;
            case "not-the-api":
                Harness.Panel.ForcedStatus = HttpStatusCode.OK;
                Harness.Panel.ForcedBody = "<html>remote-secret-4821 acme01 remote-admin</html>";
                break;
            case "denied-status":
                Harness.Panel.ForcedStatus = HttpStatusCode.Forbidden;
                Harness.Panel.ForcedBody = "denied remote-secret-4821";
                break;
            default:
                Harness.Panel.FaultFor["client_get_by_username"] = "something_new";
                Harness.Panel.FaultFor["client_get_all"] = "something_new";
                break;
        }

        foreach (var (name, call) in Operations(CancellationToken.None, ProviderHarness.Server()))
        {
            var failure = await Assert.ThrowsAnyAsync<Exception>(call);
            foreach (var forbidden in Forbidden)
            {
                var holds = failure.Message.Contains(forbidden, StringComparison.Ordinal);
                Assert.False(holds, $"The exception of {name} holds a forbidden value.");
            }
        }
    }
}
