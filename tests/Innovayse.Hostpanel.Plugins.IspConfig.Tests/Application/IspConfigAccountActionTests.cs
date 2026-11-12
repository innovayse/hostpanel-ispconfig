using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.IspConfig.Domain.Enums;
using Innovayse.Hostpanel.Plugins.IspConfig.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.IspConfig.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Tests.Application;

/// <summary>
/// Suspend, unsuspend, terminate, change package and change password: the state is read first, from the client's own
/// record, a refusal is re-read, and an account that is gone is told apart from one that is refused.
/// </summary>
public sealed class IspConfigAccountActionTests
{
    /// <summary>Gets the harness the test runs on.</summary>
    private ProviderHarness Harness { get; } = new();

    /// <summary>Builds a suspend of the sample account.</summary>
    /// <param name="username">The account's reference.</param>
    /// <returns>The context.</returns>
    private static PanelSuspendContext Suspend(string? username = "acme01")
    {
        return new PanelSuspendContext(ProviderHarness.Server(), ProviderHarness.Service(username), "overdue");
    }

    /// <summary>Builds a terminate of the sample account.</summary>
    /// <param name="username">The account's reference.</param>
    /// <returns>The context.</returns>
    private static PanelTerminateContext Terminate(string? username = "acme01")
    {
        return new PanelTerminateContext(ProviderHarness.Server(), ProviderHarness.Service(username), "cancelled");
    }

    /// <summary>Builds a package change of the sample account.</summary>
    /// <param name="package">The package name.</param>
    /// <param name="username">The account's reference.</param>
    /// <returns>The context.</returns>
    private static PanelChangePackageContext ChangePackage(string package, string? username = "acme01")
    {
        return new PanelChangePackageContext(
            ProviderHarness.Server(),
            ProviderHarness.Service(username),
            new PanelPackage(package));
    }

    /// <summary>Builds a password change of the sample account.</summary>
    /// <param name="password">The new password.</param>
    /// <param name="username">The account's reference.</param>
    /// <returns>The context.</returns>
    private static PanelChangePasswordContext ChangePassword(string password, string? username = "acme01")
    {
        return new PanelChangePasswordContext(ProviderHarness.Server(), ProviderHarness.Service(username), password);
    }

    /// <summary>A suspend locks the client.</summary>
    [Fact]
    public async Task Suspend_ActiveAccount_LocksTheClient()
    {
        var client = Harness.Panel.AddClient("acme01");

        var result = await Harness.Provider.SuspendAccountAsync(Suspend(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.True(client.Locked);
        Assert.Equal(0, Harness.Panel.OpenSessions);
    }

    /// <summary>An account that is locked already is a success and nothing is sent to change it.</summary>
    [Fact]
    public async Task Suspend_AlreadySuspended_AnswersAlreadyApplied()
    {
        Harness.Panel.AddClient("acme01", locked: true);

        var result = await Harness.Provider.SuspendAccountAsync(Suspend(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, result.Outcome);
        Assert.Equal(0, Harness.Panel.Count("client_update"));
    }

    /// <summary>An unsuspend unlocks the client, and an account that is active already is a success.</summary>
    [Fact]
    public async Task Unsuspend_UnlocksAndIsIdempotent()
    {
        var client = Harness.Panel.AddClient("acme01", locked: true);

        var account = ProviderHarness.Account("acme01");

        var first = await Harness.Provider.UnsuspendAccountAsync(account, CancellationToken.None);
        var second = await Harness.Provider.UnsuspendAccountAsync(account, CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, first.Outcome);
        Assert.Equal(PanelOperationOutcome.AlreadyApplied, second.Outcome);
        Assert.False(client.Locked);
        Assert.Equal(1, Harness.Panel.Count("client_update"));
    }

    /// <summary>
    /// A suspend or unsuspend of an account that is not there is NotFound, and so is one with a reference that cannot
    /// be a user name, without any request.
    /// </summary>
    [Fact]
    public async Task SuspendAndUnsuspend_MissingAccount_AreNotFound()
    {
        var missing = await Harness.Provider.SuspendAccountAsync(Suspend("ghost99"), CancellationToken.None);
        var missingBack = await Harness.Provider.UnsuspendAccountAsync(
            ProviderHarness.Account("ghost99"),
            CancellationToken.None);
        var calls = Harness.Panel.Calls.Count;
        var badReference = await Harness.Provider.SuspendAccountAsync(Suspend("bad reference"), CancellationToken.None);
        var noReference = await Harness.Provider.UnsuspendAccountAsync(
            new PanelAccountContext(ProviderHarness.Server(), ProviderHarness.Service(null)),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.NotFound, missing.Outcome);
        Assert.Equal(PanelOperationOutcome.NotFound, missingBack.Outcome);
        Assert.Equal(PanelOperationOutcome.NotFound, badReference.Outcome);
        Assert.Equal(PanelOperationOutcome.NotFound, noReference.Outcome);
        Assert.Equal(calls, Harness.Panel.Calls.Count);
    }

    /// <summary>A refused lock of an account that is still active is a refusal with the reason of the code.</summary>
    [Fact]
    public async Task Suspend_RefusedAndStillActive_IsRefused()
    {
        var client = Harness.Panel.AddClient("acme01");
        Harness.Panel.Deny("client_update");

        var result = await Harness.Provider.SuspendAccountAsync(Suspend(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(PanelRefusalReason.AccessDenied, result.Reason);
        Assert.False(client.Locked);
    }

    /// <summary>
    /// A refusal of a lock the panel carried out after all is read again and answered AlreadyApplied.
    /// </summary>
    [Fact]
    public async Task Suspend_RefusedButTheStateIsReached_AnswersAlreadyApplied()
    {
        var client = Harness.Panel.AddClient("acme01");
        Harness.Panel.Deny("client_update");
        Harness.Panel.OnRequest = method =>
        {
            if (method == "client_update")
            {
                client.Locked = true;
            }
        };

        var result = await Harness.Provider.SuspendAccountAsync(Suspend(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, result.Outcome);
    }

    /// <summary>
    /// A refusal of an unlock the panel carried out after all is read again and answered AlreadyApplied.
    /// </summary>
    [Fact]
    public async Task Unsuspend_RefusedButTheStateIsReached_AnswersAlreadyApplied()
    {
        var client = Harness.Panel.AddClient("acme01", locked: true);
        Harness.Panel.Deny("client_update");
        Harness.Panel.OnRequest = method =>
        {
            if (method == "client_update")
            {
                client.Locked = false;
            }
        };

        var result = await Harness.Provider.UnsuspendAccountAsync(
            ProviderHarness.Account("acme01"),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, result.Outcome);
    }

    /// <summary>A lock refused because the account has vanished meanwhile is NotFound, not a refusal.</summary>
    [Fact]
    public async Task Suspend_RefusedAndGoneMeanwhile_IsNotFound()
    {
        var client = Harness.Panel.AddClient("acme01");
        Harness.Panel.Deny("client_update");
        Harness.Panel.OnRequest = method =>
        {
            if (method == "client_update")
            {
                Harness.Panel.Clients.Remove(client);
            }
        };

        var result = await Harness.Provider.SuspendAccountAsync(Suspend(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.NotFound, result.Outcome);
    }

    /// <summary>
    /// A remote user that may not read clients is refused for access, by every operation that looks the account up.
    /// </summary>
    [Fact]
    public async Task AccountOperations_LookupDenied_AreRefusedForAccess()
    {
        Harness.Panel.AddClient("acme01");
        Harness.Panel.Deny("client_get_by_username");

        var results = new[]
        {
            await Harness.Provider.SuspendAccountAsync(Suspend(), CancellationToken.None),
            await Harness.Provider.UnsuspendAccountAsync(ProviderHarness.Account("acme01"), CancellationToken.None),
            await Harness.Provider.TerminateAccountAsync(Terminate(), CancellationToken.None),
            await Harness.Provider.ChangePackageAsync(ChangePackage("business"), CancellationToken.None),
            await Harness.Provider.ChangePasswordAsync(
                ChangePassword(ProviderHarness.NewPassword),
                CancellationToken.None),
        };

        Assert.All(results, result =>
        {
            Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
            Assert.Equal(PanelRefusalReason.AccessDenied, result.Reason);
        });
    }

    /// <summary>
    /// A terminate removes the client with everything it owns, and a repeat answers that it is already gone.
    /// </summary>
    [Fact]
    public async Task Terminate_RemovesOnce_ThenAlreadyApplied()
    {
        Harness.Panel.AddClient("acme01");

        var first = await Harness.Provider.TerminateAccountAsync(Terminate(), CancellationToken.None);
        var second = await Harness.Provider.TerminateAccountAsync(Terminate(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, first.Outcome);
        Assert.Equal(PanelOperationOutcome.AlreadyApplied, second.Outcome);
        Assert.Empty(Harness.Panel.Clients);
        Assert.Equal(1, Harness.Panel.Count("client_delete_everything"));
    }

    /// <summary>A terminate of a reference that cannot name an account is already done, and sends nothing.</summary>
    /// <param name="reference">The reference, or <see langword="null"/>.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("bad reference")]
    public async Task Terminate_NoUsableReference_IsAlreadyApplied(string? reference)
    {
        var result = await Harness.Provider.TerminateAccountAsync(Terminate(reference), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, result.Outcome);
        Assert.Empty(Harness.Panel.Calls);
    }

    /// <summary>A refused removal of an account that is still there is a refusal, never AlreadyApplied.</summary>
    [Fact]
    public async Task Terminate_RefusedAndStillThere_IsRefused()
    {
        Harness.Panel.AddClient("acme01");
        Harness.Panel.Deny("client_delete_everything");

        var result = await Harness.Provider.TerminateAccountAsync(Terminate(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(PanelRefusalReason.AccessDenied, result.Reason);
        Assert.NotNull(Harness.Panel.Find("acme01"));
    }

    /// <summary>
    /// A refused removal of an account that is gone by then is AlreadyApplied, because the wanted state is reached.
    /// </summary>
    [Fact]
    public async Task Terminate_RefusedButGoneMeanwhile_IsAlreadyApplied()
    {
        var client = Harness.Panel.AddClient("acme01");
        Harness.Panel.Deny("client_delete_everything");
        Harness.Panel.OnRequest = method =>
        {
            if (method == "client_delete_everything")
            {
                Harness.Panel.Clients.Remove(client);
            }
        };

        var result = await Harness.Provider.TerminateAccountAsync(Terminate(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, result.Outcome);
    }

    /// <summary>
    /// The sentence of a lookup that finds no login is believed only from that lookup, so a removal answered with it
    /// leaves the outcome open and throws.
    /// </summary>
    [Fact]
    public async Task Terminate_LookupSentenceFromTheRemoval_Throws()
    {
        Harness.Panel.AddClient("acme01");
        Harness.Panel.FaultFor["client_delete_everything"] = "no_client_found";

        var failure = await Assert.ThrowsAsync<IspConfigApiException>(
            () => Harness.Provider.TerminateAccountAsync(Terminate(), CancellationToken.None));

        Assert.Equal(IspConfigFailure.UnrecognisedFault, failure.Failure);
    }

    /// <summary>
    /// A package change moves the client to the template of the name, and a repeat is AlreadyApplied without another
    /// write. The package the client is on is read from the client's own record.
    /// </summary>
    [Fact]
    public async Task ChangePackage_MovesOnce_ThenAlreadyApplied()
    {
        var client = Harness.Panel.AddClient("acme01", packageId: 1);

        var first = await Harness.Provider.ChangePackageAsync(ChangePackage("business"), CancellationToken.None);
        var second = await Harness.Provider.ChangePackageAsync(ChangePackage("business"), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, first.Outcome);
        Assert.Equal(PanelOperationOutcome.AlreadyApplied, second.Outcome);
        Assert.Equal(2, client.PackageId);
        Assert.Equal(1, Harness.Panel.Count("client_update"));
    }

    /// <summary>
    /// A package the panel does not list, an additional template and a name that is different by case are
    /// PackageUnknown, and nothing is written.
    /// </summary>
    /// <param name="package">The package name.</param>
    [Theory]
    [InlineData("platinum")]
    [InlineData("extra-mail")]
    [InlineData("BUSINESS")]
    public async Task ChangePackage_UnknownPackage_IsRefused(string package)
    {
        var client = Harness.Panel.AddClient("acme01", packageId: 1);

        var result = await Harness.Provider.ChangePackageAsync(ChangePackage(package), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(PanelRefusalReason.PackageUnknown, result.Reason);
        Assert.Equal(1, client.PackageId);
        Assert.Equal(0, Harness.Panel.Count("client_update"));
    }

    /// <summary>
    /// A package name that cannot be sent is refused as unknown before any request, even for an account that is not
    /// there.
    /// </summary>
    /// <param name="package">The package name.</param>
    [Theory]
    [InlineData("")]
    [InlineData("busi\u0001ness")]
    public async Task ChangePackage_UnsendablePackage_IsRefusedBeforeAnyRequest(string package)
    {
        var result = await Harness.Provider.ChangePackageAsync(ChangePackage(package), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(PanelRefusalReason.PackageUnknown, result.Reason);
        Assert.Empty(Harness.Panel.Calls);
    }

    /// <summary>A package change of an account that is not there is NotFound.</summary>
    [Fact]
    public async Task ChangePackage_MissingAccount_IsNotFound()
    {
        var result = await Harness.Provider.ChangePackageAsync(
            ChangePackage("business", "ghost99"),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.NotFound, result.Outcome);
    }

    /// <summary>
    /// A package change the panel's validation rejects is refused as an unknown package; one it denies is refused for
    /// access.
    /// </summary>
    [Fact]
    public async Task ChangePackage_WriteRefused_GivesTheReasonOfTheCode()
    {
        Harness.Panel.AddClient("acme01", packageId: 1);
        Harness.Panel.FaultFor["client_update"] = "data_processing_error";
        var rejected = await Harness.Provider.ChangePackageAsync(ChangePackage("business"), CancellationToken.None);
        Harness.Panel.Deny("client_update");
        var denied = await Harness.Provider.ChangePackageAsync(ChangePackage("business"), CancellationToken.None);

        Assert.Equal(PanelRefusalReason.PackageUnknown, rejected.Reason);
        Assert.Equal(PanelRefusalReason.AccessDenied, denied.Reason);
    }

    /// <summary>A password change sets the password, and a repeat sets it again and succeeds.</summary>
    [Fact]
    public async Task ChangePassword_SetsThePasswordEachTime()
    {
        var client = Harness.Panel.AddClient("acme01");

        var change = ChangePassword(ProviderHarness.NewPassword);

        var first = await Harness.Provider.ChangePasswordAsync(change, CancellationToken.None);
        var second = await Harness.Provider.ChangePasswordAsync(change, CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, first.Outcome);
        Assert.Equal(PanelOperationOutcome.Succeeded, second.Outcome);
        Assert.Equal(ProviderHarness.NewPassword, client.Password);
    }

    /// <summary>A password change of an account that is not there is NotFound.</summary>
    [Fact]
    public async Task ChangePassword_MissingAccount_IsNotFound()
    {
        var result = await Harness.Provider.ChangePasswordAsync(
            ChangePassword(ProviderHarness.NewPassword, "ghost99"),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.NotFound, result.Outcome);
    }

    /// <summary>A password that cannot be sent is refused as rejected before any request.</summary>
    /// <param name="password">The password.</param>
    [Theory]
    [InlineData("")]
    [InlineData("pass\u0001word")]
    [InlineData("pass\uFFFEword")]
    public async Task ChangePassword_UnsendablePassword_IsRefusedBeforeAnyRequest(string password)
    {
        Harness.Panel.AddClient("acme01");
        var calls = Harness.Panel.Calls.Count;

        var result = await Harness.Provider.ChangePasswordAsync(ChangePassword(password), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(PanelRefusalReason.PasswordRejected, result.Reason);
        Assert.Equal(calls, Harness.Panel.Calls.Count);
        Assert.Equal(0, Harness.Transport.ClientsCreated);
    }

    /// <summary>A password the panel's validation rejects is refused as rejected.</summary>
    [Fact]
    public async Task ChangePassword_PanelRejectsIt_IsRefusedAsRejected()
    {
        Harness.Panel.AddClient("acme01");
        Harness.Panel.FaultFor["client_update"] = "data_processing_error";

        var result = await Harness.Provider.ChangePasswordAsync(ChangePassword("short"), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(PanelRefusalReason.PasswordRejected, result.Reason);
    }
}
