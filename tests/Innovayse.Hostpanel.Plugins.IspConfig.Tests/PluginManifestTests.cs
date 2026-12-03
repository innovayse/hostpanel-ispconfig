using System.Text.Json;
using System.Text.Json.Serialization;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Manifest;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.IspConfig.Application;
using Innovayse.Hostpanel.Plugins.IspConfig.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Tests;

/// <summary>The shipped <c>plugin.json</c>: it must read as the SDK's manifest and agree with the code.</summary>
public sealed class PluginManifestTests
{
    /// <summary>
    /// Reads the manifest the way the SDK types describe it: camelCase names, enum names in any case.
    /// </summary>
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    /// <summary>Loads the manifest copied next to the test assembly.</summary>
    /// <returns>The manifest.</returns>
    private static PluginManifest Load()
    {
        var text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "plugin.json"));
        return JsonSerializer.Deserialize<PluginManifest>(text, Options)!;
    }

    /// <summary>
    /// The manifest declares version 2, a provisioning plugin owned by Innovayse, and the id the provider names.
    /// </summary>
    [Fact]
    public void Manifest_DeclaresAV2ProvisioningPlugin()
    {
        var manifest = Load();

        Assert.Equal(2, manifest.ManifestVersion);
        Assert.Equal(PluginType.Provisioning, manifest.Type);
        Assert.Equal(IspConfigProvisioningProvider.PluginId, manifest.Id);
        Assert.Matches("^[a-z0-9-]{1,64}$", manifest.Id);
        Assert.Equal("Innovayse", manifest.Author);
        Assert.Equal("1.0", manifest.SdkVersion);
        Assert.True(manifest.ShowInIntegrations);
    }

    /// <summary>
    /// The manifest promises the panel and the login capability and lists a well formed server module, as the host
    /// requires.
    /// </summary>
    [Fact]
    public void Manifest_DeclaresThePanelCapabilitiesAndAServerModule()
    {
        var manifest = Load();

        Assert.Equal(
            new[]
            {
                PluginCapabilities.ProvisioningPanel,
                PluginCapabilities.ProvisioningPanelLogin,
                PluginCapabilities.ProvisioningPanelPackages,
            },
            manifest.Capabilities.ToArray());
        Assert.Equal(new[] { "ispconfig" }, manifest.ServerModules.ToArray());
        Assert.Empty(PluginServerModules.Validate(manifest.ServerModules));
    }

    /// <summary>The entry point names the provider class, and that class implements the panel contract.</summary>
    [Fact]
    public void Manifest_EntryPointIsThePanelProvider()
    {
        var type = typeof(IspConfigProvisioningProvider).Assembly.GetType(Load().EntryPoint);

        Assert.Equal(typeof(IspConfigProvisioningProvider), type);
        Assert.True(typeof(IProvisioningPanelPlugin).IsAssignableFrom(type));
        Assert.True(typeof(IProvisioningPanelLoginPlugin).IsAssignableFrom(type));
        Assert.True(typeof(IProvisioningPanelPackagesPlugin).IsAssignableFrom(type));
    }

    /// <summary>
    /// The provider has the one public constructor the host activates, and it takes the configuration the host always
    /// hands over. The constructor that takes a clock is internal, so the host never sees a second one.
    /// </summary>
    [Fact]
    public void Provider_HasOnePublicConstructorThatTakesTheConfiguration()
    {
        var constructor = Assert.Single(typeof(IspConfigProvisioningProvider).GetConstructors());

        Assert.Contains(constructor.GetParameters(), parameter => parameter.ParameterType.Name == "IConfiguration");
        Assert.Contains(constructor.GetParameters(), parameter => parameter.ParameterType == typeof(IPanelTransport));
    }

    /// <summary>
    /// The plugin declares no setting, because everything it needs arrives with the server; so none can be read and
    /// missing.
    /// </summary>
    [Fact]
    public void Manifest_DeclaresNoSettings()
    {
        Assert.Empty(Load().GetSettings());
    }

    /// <summary>
    /// The manifest says so explicitly with an empty <c>settings</c> member, as the other panel plugins do.
    /// </summary>
    [Fact]
    public void Manifest_WritesAnEmptySettingsMember()
    {
        using var document = RepositoryFiles.ReadManifest();

        var settings = document.RootElement.GetProperty("settings");

        Assert.Equal(JsonValueKind.Array, settings.ValueKind);
        Assert.Equal(0, settings.GetArrayLength());
    }

    /// <summary>The manifest version equals the assembly version, so a release cannot ship a stale manifest.</summary>
    [Fact]
    public void Manifest_VersionMatchesTheAssembly()
    {
        var assemblyVersion = typeof(IspConfigProvisioningProvider).Assembly.GetName().Version!;

        var expected = new Version(assemblyVersion.Major, assemblyVersion.Minor, assemblyVersion.Build);
        Assert.Equal(Version.Parse(Load().Version), expected);
    }

    /// <summary>The plugin compiles against the SDK major the host requires.</summary>
    [Fact]
    public void Plugin_IsBuiltAgainstSdkThree()
    {
        var sdk = typeof(IspConfigProvisioningProvider).Assembly
            .GetReferencedAssemblies()
            .Single(name => name.Name == "Hostpanel.Sdk");

        Assert.Equal(3, sdk.Version!.Major);
    }

    /// <summary>
    /// The plugin is built on SDK 3.19.0 (the package listing, the product options and the server password it reads are
    /// all older or equal), so it asks for host 0.12.0, the first release that ships it, and names the SDK in
    /// <c>sdkPackageVersion</c>. An older host would throw a missing type or method error or refuse the manifest.
    /// </summary>
    [Fact]
    public void Manifest_MinHostVersion_IsTheFirstHostThatShipsTheSdkMembersTheCodeCalls()
    {
        var manifest = Load();

        Assert.Equal("0.12.0", manifest.MinHostVersion);
        Assert.Equal("3.19.0", manifest.SdkPackageVersion);
    }
}
