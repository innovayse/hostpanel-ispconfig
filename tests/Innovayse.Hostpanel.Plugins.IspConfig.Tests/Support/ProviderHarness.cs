using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.IspConfig.Application;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Time.Testing;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Tests.Support;

/// <summary>
/// The provider wired the way the host wires it, with the real classes and only the outside faked: a fake panel behind
/// a fake transport, a clock the test moves and a recording logger. It also builds the contexts the tests send.
/// </summary>
internal sealed class ProviderHarness
{
    /// <summary>The password every sample create uses; synthetic.</summary>
    public const string SamplePassword = "Sample-pass-9154";

    /// <summary>The password every sample password change uses; synthetic.</summary>
    public const string NewPassword = "Fresh-pass-6071";

    /// <summary>The host name of the sample server; synthetic.</summary>
    public const string Hostname = "isp.example.test";

    /// <summary>
    /// Initializes the harness with an empty panel that offers the packages <c>starter</c> and <c>business</c>.
    /// </summary>
    public ProviderHarness()
    {
        Panel = new FakeIspConfigPanel();
        Transport = new FakePanelTransport(Panel);
        Clock = new FakeTimeProvider();
        Log = new RecordingLogger<IspConfigProvisioningProvider>();
        Provider = new IspConfigProvisioningProvider(new ConfigurationBuilder().Build(), Log, Transport, Clock);
    }

    /// <summary>Gets the fake panel.</summary>
    public FakeIspConfigPanel Panel { get; }

    /// <summary>Gets the fake transport.</summary>
    public FakePanelTransport Transport { get; }

    /// <summary>Gets the clock the provider's deadlines run on; a test moves it to make a deadline pass.</summary>
    public FakeTimeProvider Clock { get; }

    /// <summary>Gets the logger the provider writes to.</summary>
    public RecordingLogger<IspConfigProvisioningProvider> Log { get; }

    /// <summary>Gets the provider under test.</summary>
    public IspConfigProvisioningProvider Provider { get; }

    /// <summary>Builds the saved server of the fake panel, reached over HTTPS on the default port.</summary>
    /// <param name="secret">
    /// The remote user's password to use; the fake accepts <see cref="FakeIspConfigPanel.RemoteSecret"/>.
    /// </param>
    /// <param name="username">
    /// The remote user to use; the fake accepts <see cref="FakeIspConfigPanel.RemoteUser"/>.
    /// </param>
    /// <returns>The server.</returns>
    public static PanelServerConnection Server(
        string? secret = FakeIspConfigPanel.RemoteSecret,
        string? username = FakeIspConfigPanel.RemoteUser)
    {
        return new PanelServerConnection(7, "server-one", Hostname, "192.0.2.10", null, true, username, null, secret);
    }

    /// <summary>Builds the reference of a service.</summary>
    /// <param name="username">The account's user name, or <see langword="null"/> for a create.</param>
    /// <returns>The service.</returns>
    public static PanelService Service(string? username)
    {
        return new PanelService(42, username);
    }

    /// <summary>Builds the context of an operation on one account.</summary>
    /// <param name="username">The account's user name.</param>
    /// <returns>The context.</returns>
    public static PanelAccountContext Account(string username)
    {
        return new PanelAccountContext(Server(), Service(username));
    }

    /// <summary>Builds a create for the sample client.</summary>
    /// <param name="username">The user name the host chose.</param>
    /// <param name="package">The package name.</param>
    /// <param name="email">The client's e-mail address, or <see langword="null"/> when the host has none.</param>
    /// <param name="domain">The primary domain of the account.</param>
    /// <param name="password">The initial password.</param>
    /// <param name="name">The client's display name, or <see langword="null"/> when the host has none.</param>
    /// <param name="productOptions">The per product choices, or <see langword="null"/> for a product with none.</param>
    /// <returns>The context.</returns>
    public static PanelCreateAccountContext Create(
        string username = "acme01",
        string package = "starter",
        string? email = "owner@example.test",
        string domain = "example.test",
        string password = SamplePassword,
        string? name = "Sample Client",
        IReadOnlyDictionary<string, string>? productOptions = null)
    {
        return new PanelCreateAccountContext(
            Server(),
            Service(null),
            new PanelClientRef("client-1", email, name),
            new PanelPackage(package),
            domain,
            username,
            password)
        {
            ProductOptions = productOptions,
        };
    }
}
