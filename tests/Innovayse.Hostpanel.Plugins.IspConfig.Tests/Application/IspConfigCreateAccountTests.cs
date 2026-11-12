using Hostpanel.Sdk.Plugins.Enums;
using Innovayse.Hostpanel.Plugins.IspConfig.Domain.Enums;
using Innovayse.Hostpanel.Plugins.IspConfig.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.IspConfig.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Tests.Application;

/// <summary>
/// Creating an account: the client and its site, idempotency including a half finished create, refusals, and input
/// checked before anything is sent.
/// </summary>
public sealed class IspConfigCreateAccountTests
{
    /// <summary>Gets the harness the test runs on.</summary>
    private ProviderHarness Harness { get; } = new();

    /// <summary>
    /// Gets the bad inputs of a create with the reason each is refused with, built at run time because an attribute
    /// cannot carry a lone surrogate.
    /// </summary>
    public static TheoryData<CreateInputField, string?, PanelRefusalReason> UnsendableInputs => new()
    {
        { CreateInputField.Username, "bad name", PanelRefusalReason.UsernameInvalid },
        { CreateInputField.Username, string.Empty, PanelRefusalReason.UsernameInvalid },
        { CreateInputField.Username, "acme" + UnwritableText.Control, PanelRefusalReason.UsernameInvalid },
        { CreateInputField.Username, "acme" + UnwritableText.LoneHigh, PanelRefusalReason.UsernameInvalid },
        { CreateInputField.Username, "acme" + UnwritableText.NonCharacterFffe, PanelRefusalReason.UsernameInvalid },
        { CreateInputField.Password, string.Empty, PanelRefusalReason.PasswordRejected },
        { CreateInputField.Password, "pass" + UnwritableText.Control + "word", PanelRefusalReason.PasswordRejected },
        { CreateInputField.Password, "pass" + Environment.NewLine + "word", PanelRefusalReason.PasswordRejected },
        { CreateInputField.Password, "pass" + UnwritableText.LoneLow + "word", PanelRefusalReason.PasswordRejected },
        {
            CreateInputField.Password,
            "pass" + UnwritableText.NonCharacterFfff + "word",
            PanelRefusalReason.PasswordRejected
        },
        { CreateInputField.Domain, "no-dot", PanelRefusalReason.DomainInvalid },
        { CreateInputField.Domain, "exa" + UnwritableText.Control + "mple.test", PanelRefusalReason.DomainInvalid },
        { CreateInputField.Domain, "example.test" + UnwritableText.LoneHigh, PanelRefusalReason.DomainInvalid },
        { CreateInputField.Package, string.Empty, PanelRefusalReason.PackageUnknown },
        { CreateInputField.Package, "star" + UnwritableText.Control + "ter", PanelRefusalReason.PackageUnknown },
        { CreateInputField.Package, "star" + UnwritableText.LoneHigh + "ter", PanelRefusalReason.PackageUnknown },
        {
            CreateInputField.Package,
            "star" + UnwritableText.NonCharacterFffe + "ter",
            PanelRefusalReason.PackageUnknown
        },
        { CreateInputField.Email, null, PanelRefusalReason.Other },
        { CreateInputField.Email, "not an address", PanelRefusalReason.Other },
        { CreateInputField.Email, "owner@exa" + UnwritableText.Control + "mple.test", PanelRefusalReason.Other },
        { CreateInputField.Name, "Sam" + UnwritableText.Control + "ple", PanelRefusalReason.Other },
        { CreateInputField.Name, "Sam" + UnwritableText.LoneHigh + "ple", PanelRefusalReason.Other },
        { CreateInputField.Name, "Sam" + UnwritableText.NonCharacterFfff + "ple", PanelRefusalReason.Other },
    };

    /// <summary>
    /// A create adds the client on the package's template and its web site, answers the user name as the reference
    /// and the login page, and signs out.
    /// </summary>
    [Fact]
    public async Task Create_NewAccount_CreatesTheClientAndTheSite()
    {
        var result = await Harness.Provider.CreateAccountAsync(
            ProviderHarness.Create(package: "business"),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.Equal("acme01", result.ProvisioningRef);
        Assert.Equal("https://isp.example.test:8080/", result.ControlPanelUrl);
        var client = Harness.Panel.Find("acme01");
        Assert.NotNull(client);
        Assert.Equal(2, client.PackageId);
        Assert.False(client.Locked);
        Assert.Equal(ProviderHarness.SamplePassword, client.Password);
        Assert.Equal(new[] { "example.test" }, client.Domains);
        Assert.Equal(0, Harness.Panel.OpenSessions);
        Assert.Equal(1, Harness.Panel.SignOuts);
    }

    /// <summary>The contact name is the host's name for the client, or the user name when the host has none.</summary>
    /// <param name="name">The host's name for the client, or <see langword="null"/>.</param>
    /// <param name="expected">The contact name sent to the panel.</param>
    [Theory]
    [InlineData("Sample Client", "Sample Client")]
    [InlineData(null, "acme01")]
    [InlineData("   ", "acme01")]
    public async Task Create_ContactName_IsTheClientNameOrTheUsername(string? name, string expected)
    {
        await Harness.Provider.CreateAccountAsync(ProviderHarness.Create(name: name), CancellationToken.None);

        var add = Harness.Panel.Calls.Single(call => call.Method == "client_add");
        Assert.Equal(expected, add.Body["params"]?["contact_name"]?.GetValue<string>());
    }

    /// <summary>
    /// A package the panel does not list, or that is only an additional template, is refused as unknown and nothing is
    /// created.
    /// </summary>
    /// <param name="package">The package name.</param>
    [Theory]
    [InlineData("platinum")]
    [InlineData("extra-mail")]
    [InlineData("STARTER")]
    public async Task Create_UnknownPackage_IsRefusedAndCreatesNothing(string package)
    {
        var result = await Harness.Provider.CreateAccountAsync(
            ProviderHarness.Create(package: package),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(PanelRefusalReason.PackageUnknown, result.Reason);
        Assert.Empty(Harness.Panel.Clients);
        Assert.Equal(0, Harness.Panel.Count("client_add"));
        Assert.Equal(0, Harness.Panel.OpenSessions);
    }

    /// <summary>
    /// A repeat of a finished create answers AlreadyApplied with the same reference and the account's domain, and
    /// changes nothing.
    /// </summary>
    [Fact]
    public async Task Create_Repeated_AnswersAlreadyAppliedWithTheDomain()
    {
        await Harness.Provider.CreateAccountAsync(ProviderHarness.Create(), CancellationToken.None);

        var repeat = await Harness.Provider.CreateAccountAsync(ProviderHarness.Create(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, repeat.Outcome);
        Assert.Equal("acme01", repeat.ProvisioningRef);
        Assert.Equal("example.test", repeat.ExistingDomain);
        Assert.Single(Harness.Panel.Clients);
        Assert.Equal(1, Harness.Panel.Count("client_add"));
        Assert.Equal(1, Harness.Panel.Count("sites_web_domain_add"));
    }

    /// <summary>
    /// A repeat finds the account even when the package has left the panel's list since: the package is not looked at.
    /// </summary>
    [Fact]
    public async Task Create_Repeated_AfterThePackageLeftTheList_StillAnswersAlreadyApplied()
    {
        await Harness.Provider.CreateAccountAsync(ProviderHarness.Create(), CancellationToken.None);
        Harness.Panel.Templates.RemoveAll(template => template.Name == "starter");
        var lists = Harness.Panel.Count("client_templates_get_all");

        var repeat = await Harness.Provider.CreateAccountAsync(ProviderHarness.Create(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, repeat.Outcome);
        Assert.Equal(lists, Harness.Panel.Count("client_templates_get_all"));
    }

    /// <summary>
    /// A repeat of a create that stopped after the client finishes it: the site is added on the web server the client
    /// record names, and the answer is AlreadyApplied.
    /// </summary>
    [Fact]
    public async Task Create_HalfFinished_AddsTheSiteAndAnswersAlreadyApplied()
    {
        Harness.Panel.AddClient("acme01", domain: null);

        var result = await Harness.Provider.CreateAccountAsync(ProviderHarness.Create(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, result.Outcome);
        Assert.Equal("acme01", result.ProvisioningRef);
        Assert.Equal("example.test", result.ExistingDomain);
        Assert.Equal(new[] { "example.test" }, Assert.Single(Harness.Panel.Clients).Domains);
        Assert.Equal(0, Harness.Panel.Count("client_add"));
    }

    /// <summary>A lost answer of the client add leaves a client without a site; the retry completes it.</summary>
    [Fact]
    public async Task Create_LostAnswerOfTheClientAdd_IsCompletedByTheRetry()
    {
        Harness.Panel.LostAnswers.Add("client_add");
        await Assert.ThrowsAsync<IspConfigApiException>(
            () => Harness.Provider.CreateAccountAsync(ProviderHarness.Create(), CancellationToken.None));
        Harness.Panel.LostAnswers.Clear();
        Assert.Empty(Assert.Single(Harness.Panel.Clients).Domains);

        var retry = await Harness.Provider.CreateAccountAsync(ProviderHarness.Create(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, retry.Outcome);
        Assert.Equal(new[] { "example.test" }, Assert.Single(Harness.Panel.Clients).Domains);
        Assert.Equal(0, Harness.Panel.OpenSessions);
    }

    /// <summary>
    /// An existing account under a domain of its own is reported with that domain, so the host can tell a stranger's
    /// account from its own.
    /// </summary>
    [Fact]
    public async Task Create_ExistingAccountOfAnotherDomain_ReportsThatDomain()
    {
        Harness.Panel.AddClient("acme01", domain: "other.test");

        var result = await Harness.Provider.CreateAccountAsync(ProviderHarness.Create(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, result.Outcome);
        Assert.Equal("other.test", result.ExistingDomain);
        Assert.Equal(new[] { "other.test" }, Assert.Single(Harness.Panel.Clients).Domains);
    }

    /// <summary>
    /// A concurrent create that wins between the lookup and the add is found again after the refusal and answered from
    /// what exists.
    /// </summary>
    [Fact]
    public async Task Create_RefusedBecauseAConcurrentCreateWon_AnswersAlreadyApplied()
    {
        Harness.Panel.OnRequest = method =>
        {
            if (method == "client_add" && Harness.Panel.Find("acme01") is null)
            {
                Harness.Panel.AddClient("acme01");
            }
        };

        var result = await Harness.Provider.CreateAccountAsync(ProviderHarness.Create(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, result.Outcome);
        Assert.Single(Harness.Panel.Clients);
    }

    /// <summary>
    /// A client add the panel's validation rejects is a refusal with the catch all reason, and nothing is left behind.
    /// </summary>
    [Fact]
    public async Task Create_ClientAddRejected_IsRefused()
    {
        Harness.Panel.FaultFor["client_add"] = "data_processing_error";

        var result = await Harness.Provider.CreateAccountAsync(ProviderHarness.Create(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(PanelRefusalReason.Other, result.Reason);
        Assert.Empty(Harness.Panel.Clients);
    }

    /// <summary>
    /// A user name that a login without a client holds, such as the panel's own administrator, is no account of ours,
    /// so the create goes on to the client add, which the panel refuses with its validation report. The refusal
    /// stands because no client of that name turns up afterwards, and nothing is created.
    /// </summary>
    [Fact]
    public async Task Create_UsernameHeldByALoginWithoutClient_IsRefused()
    {
        var context = ProviderHarness.Create(username: FakeIspConfigPanel.ClientlessLogin);

        var result = await Harness.Provider.CreateAccountAsync(context, CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(PanelRefusalReason.Other, result.Reason);
        Assert.Empty(Harness.Panel.Clients);
        Assert.Equal(1, Harness.Panel.Count("client_add"));
        Assert.Equal(0, Harness.Panel.Count("sites_web_domain_add"));
        Assert.Equal(0, Harness.Panel.OpenSessions);
    }

    /// <summary>
    /// A client add the panel answers with a fault the plugin cannot place is not a refusal: what the panel did is not
    /// known, so the create throws, nothing is left behind and the retry decides.
    /// </summary>
    [Fact]
    public async Task Create_ClientAddFaultOfUnknownText_ThrowsAndCreatesNothing()
    {
        Harness.Panel.FaultFor["client_add"] = "database_error";

        var failure = await Assert.ThrowsAsync<IspConfigApiException>(
            () => Harness.Provider.CreateAccountAsync(ProviderHarness.Create(), CancellationToken.None));

        Assert.Equal(IspConfigFailure.UnrecognisedFault, failure.Failure);
        Assert.Empty(Harness.Panel.Clients);
        Assert.Equal(0, Harness.Panel.OpenSessions);
    }

    /// <summary>
    /// A web site the panel refuses removes the client this very call made, so no half account is left, and the
    /// refusal is answered.
    /// </summary>
    [Fact]
    public async Task Create_SiteRefused_RemovesTheClientItMade()
    {
        Harness.Panel.AddClient("holder01", domain: "example.test");

        var result = await Harness.Provider.CreateAccountAsync(ProviderHarness.Create(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(PanelRefusalReason.Other, result.Reason);
        Assert.Null(Harness.Panel.Find("acme01"));
        Assert.Equal(1, Harness.Panel.Count("client_delete_everything"));
        Assert.Equal(0, Harness.Panel.OpenSessions);
    }

    /// <summary>
    /// When the half account cannot be removed after a refused site, what the panel holds is not known, so the call
    /// throws and the retry decides.
    /// </summary>
    [Fact]
    public async Task Create_SiteRefusedAndRollbackRefused_Throws()
    {
        Harness.Panel.AddClient("holder01", domain: "example.test");
        Harness.Panel.Deny("client_delete_everything");

        var failure = await Assert.ThrowsAsync<IspConfigApiException>(
            () => Harness.Provider.CreateAccountAsync(ProviderHarness.Create(), CancellationToken.None));

        Assert.Equal(IspConfigFailure.Inconsistent, failure.Failure);
        Assert.Equal(0, Harness.Panel.OpenSessions);
    }

    /// <summary>
    /// A remote user without the permission to read clients is refused for access, which is not a wrong setting.
    /// </summary>
    [Fact]
    public async Task Create_RemoteUserLacksPermission_IsRefusedForAccess()
    {
        Harness.Panel.Deny("client_get_by_username");

        var result = await Harness.Provider.CreateAccountAsync(ProviderHarness.Create(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(PanelRefusalReason.AccessDenied, result.Reason);
    }

    /// <summary>An unusable server setting and a rejected sign in are raised, not turned into refusals.</summary>
    [Fact]
    public async Task Create_MisconfiguredServer_Throws()
    {
        var notConfigured = ProviderHarness.Create() with { Server = ProviderHarness.Server(secret: null) };
        var rejected = ProviderHarness.Create() with { Server = ProviderHarness.Server(secret: "wrong-secret-0001") };

        await Assert.ThrowsAsync<IspConfigNotConfiguredException>(
            () => Harness.Provider.CreateAccountAsync(notConfigured, CancellationToken.None));
        await Assert.ThrowsAsync<IspConfigAccessRejectedException>(
            () => Harness.Provider.CreateAccountAsync(rejected, CancellationToken.None));
        Assert.Empty(Harness.Panel.Clients);
    }

    /// <summary>
    /// An input the panel would misread is refused before anything is sent, with the reason that fits it: control
    /// characters, lone surrogates, U+FFFE and U+FFFF in the user name, the password, the domain, the package, the
    /// e-mail address and the client's name, and a missing or malformed value.
    /// </summary>
    /// <param name="field">The input that holds the bad value.</param>
    /// <param name="value">The bad value; <see langword="null"/> for a missing e-mail address or name.</param>
    /// <param name="expected">The reason to refuse with.</param>
    [Theory]
    [MemberData(nameof(UnsendableInputs))]
    public async Task Create_UnsendableInput_IsRefusedBeforeAnyRequest(
        CreateInputField field,
        string? value,
        PanelRefusalReason expected)
    {
        var text = value ?? string.Empty;
        var context = field switch
        {
            CreateInputField.Username => ProviderHarness.Create(username: text),
            CreateInputField.Password => ProviderHarness.Create(password: text),
            CreateInputField.Domain => ProviderHarness.Create(domain: text),
            CreateInputField.Package => ProviderHarness.Create(package: text),
            CreateInputField.Email => ProviderHarness.Create(email: value),
            CreateInputField.Name => ProviderHarness.Create(name: value),
            _ => throw new ArgumentOutOfRangeException(nameof(field)),
        };

        var result = await Harness.Provider.CreateAccountAsync(context, CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(expected, result.Reason);
        Assert.Empty(Harness.Panel.Calls);
        Assert.Equal(0, Harness.Transport.ClientsCreated);
    }
}
