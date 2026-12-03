using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.IspConfig.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.IspConfig.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Tests.Infrastructure;

/// <summary>
/// Where the plugin sends its calls, which credentials it signs in with, and what the endpoint reveals when it is
/// printed.
/// </summary>
public sealed class IspConfigEndpointTests
{
    /// <summary>Builds a saved server.</summary>
    /// <param name="hostname">The host name.</param>
    /// <param name="port">The port, or <see langword="null"/> for the default.</param>
    /// <param name="useSsl">The HTTPS setting.</param>
    /// <param name="username">The remote user.</param>
    /// <param name="secret">The remote user's password.</param>
    /// <returns>The server.</returns>
    private static PanelServerConnection Saved(
        string hostname = "isp.example.test",
        int? port = null,
        bool useSsl = true,
        string? username = "remote-admin",
        string? secret = "secret-7731")
    {
        return new PanelServerConnection(7, "server-one", hostname, "192.0.2.10", port, useSsl, username, null, secret);
    }

    /// <summary>A server with the HTTPS setting and no port is reached over HTTPS on port 8080.</summary>
    [Fact]
    public void TryCreate_NoPort_UsesTheDefaultPort()
    {
        var endpoint = IspConfigEndpoint.TryCreate(Saved());

        Assert.NotNull(endpoint);
        Assert.Equal("https://isp.example.test:8080/", endpoint.BaseAddress.ToString());
        Assert.Equal("remote-admin", endpoint.Username);
    }

    /// <summary>The HTTPS setting off gives HTTP, and a saved port wins over the default.</summary>
    [Fact]
    public void TryCreate_PlainHttpAndPort_AreHonoured()
    {
        var endpoint = IspConfigEndpoint.TryCreate(Saved(port: 9090, useSsl: false));

        Assert.NotNull(endpoint);
        Assert.Equal("http://isp.example.test:9090/", endpoint.BaseAddress.ToString());
    }

    /// <summary>An IPv6 literal is written in brackets, the way the SDK builds the address of a server.</summary>
    [Fact]
    public void TryCreate_Ipv6Host_IsBracketed()
    {
        var endpoint = IspConfigEndpoint.TryCreate(Saved(hostname: "2001:db8::1"));

        Assert.NotNull(endpoint);
        Assert.Equal("https://[2001:db8::1]:8080/", endpoint.BaseAddress.ToString());
    }

    /// <summary>
    /// An address of a function holds the path of the JSON server and the function name as its only query, and nothing
    /// else.
    /// </summary>
    [Fact]
    public void MethodUri_HoldsOnlyThePathAndTheFunctionName()
    {
        var endpoint = IspConfigEndpoint.TryCreate(Saved());

        Assert.NotNull(endpoint);
        var expected = "https://isp.example.test:8080/remote/json.php?client_add";
        Assert.Equal(expected, endpoint.MethodUri("client_add").ToString());
    }

    /// <summary>The sign in arguments are the remote user and its password, in that order.</summary>
    [Fact]
    public void CreateLoginArguments_AreUserThenPassword()
    {
        var endpoint = IspConfigEndpoint.TryCreate(Saved());

        Assert.NotNull(endpoint);
        var expected = "{\"username\":\"remote-admin\",\"password\":\"secret-7731\"}";
        Assert.Equal(expected, endpoint.CreateLoginArguments().ToJsonString());
    }

    /// <summary>
    /// A server the plugin cannot call gives no endpoint: no user, no password, a user or password it cannot write, a
    /// bad host or a port out of range.
    /// </summary>
    /// <param name="hostname">The host name.</param>
    /// <param name="port">The port.</param>
    /// <param name="username">The remote user.</param>
    /// <param name="secret">The remote user's password.</param>
    [Theory]
    [InlineData("isp.example.test", null, null, "secret")]
    [InlineData("isp.example.test", null, "   ", "secret")]
    [InlineData("isp.example.test", null, "user", null)]
    [InlineData("isp.example.test", null, "user", "")]
    [InlineData("isp.example.test", null, "user", "   ")]
    [InlineData("isp.example.test", null, "us\u0001er", "secret")]
    [InlineData("isp.example.test", null, "user", "sec\uFFFFret")]
    [InlineData("", null, "user", "secret")]
    [InlineData("bad host", null, "user", "secret")]
    [InlineData("isp.example.test\t", null, "user", "secret")]
    [InlineData("isp.example.test%2e", null, "user", "secret")]
    [InlineData("isp.example.test%20", null, "user", "secret")]
    [InlineData("isp.example.test/path", null, "user", "secret")]
    [InlineData("user@isp.example.test", null, "user", "secret")]
    [InlineData("isp.example.test?x=1", null, "user", "secret")]
    [InlineData("isp.example.test", 0, "user", "secret")]
    [InlineData("isp.example.test", 65536, "user", "secret")]
    public void TryCreate_UnusableServer_GivesNothing(string hostname, int? port, string? username, string? secret)
    {
        Assert.Null(IspConfigEndpoint.TryCreate(Saved(hostname, port, true, username, secret)));
    }

    /// <summary>
    /// A password with a lone surrogate cannot be written into the sign in, so the server is not usable.
    /// </summary>
    [Fact]
    public void TryCreate_PasswordWithALoneSurrogate_GivesNothing()
    {
        Assert.Null(IspConfigEndpoint.TryCreate(Saved(secret: "sec" + UnwritableText.LoneHigh + "ret")));
    }

    /// <summary>The printed form of the endpoint holds the address and the user but never the password.</summary>
    [Fact]
    public void ToString_NeverRevealsThePassword()
    {
        var endpoint = IspConfigEndpoint.TryCreate(Saved(secret: ProviderHarness.SamplePassword));

        Assert.NotNull(endpoint);
        var text = endpoint.ToString();
        Assert.DoesNotContain(ProviderHarness.SamplePassword, text, StringComparison.Ordinal);
        Assert.Contains("remote-admin", text, StringComparison.Ordinal);
    }

    /// <summary>The password member of the server is the remote user's password, and wins over the API token.</summary>
    [Fact]
    public void TryCreate_PasswordMember_IsTheSecret()
    {
        var server = new PanelServerConnection(
            7, "server-one", "isp.example.test", null, null, true, "remote-admin", null, "old-token-1", Password: "member-secret-2");

        var endpoint = IspConfigEndpoint.TryCreate(server);

        Assert.NotNull(endpoint);
        Assert.Equal("member-secret-2", endpoint.CreateLoginArguments()["password"]!.GetValue<string>());
    }

    /// <summary>A server saved with the password in the API token keeps working, and an empty password member does not hide it.</summary>
    [Fact]
    public void TryCreate_NoPasswordMember_FallsBackToTheApiToken()
    {
        var server = new PanelServerConnection(
            7, "server-one", "isp.example.test", null, null, true, "remote-admin", null, "token-secret-3", Password: " ");

        var endpoint = IspConfigEndpoint.TryCreate(server);

        Assert.NotNull(endpoint);
        Assert.Equal("token-secret-3", endpoint.CreateLoginArguments()["password"]!.GetValue<string>());
    }

    /// <summary>A server with neither a password nor a token is not configured.</summary>
    [Fact]
    public void TryCreate_NoSecretAtAll_IsNull()
    {
        var server = new PanelServerConnection(
            7, "server-one", "isp.example.test", null, null, true, "remote-admin", null, null, Password: null);

        Assert.Null(IspConfigEndpoint.TryCreate(server));
    }
}
