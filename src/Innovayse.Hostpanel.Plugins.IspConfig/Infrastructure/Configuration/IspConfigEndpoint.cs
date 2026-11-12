using System.Text.Json.Nodes;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.IspConfig.Domain;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Infrastructure.Configuration;

/// <summary>
/// Where one ISPConfig server answers and the remote user the plugin signs in as. The user name is an ISPConfig remote
/// user and the secret is that user's password, which the host keeps in the server's API token. The secret never
/// appears in <see cref="ToString"/>.
/// </summary>
public sealed class IspConfigEndpoint
{
    /// <summary>The path of the JSON server of the remote API.</summary>
    private const string RemotePath = "/remote/json.php";

    /// <summary>The scheme of an address on a server whose saved setting is HTTPS.</summary>
    private const string SecureScheme = "https";

    /// <summary>The scheme of an address on a server whose saved setting is plain HTTP.</summary>
    private const string PlainScheme = "http";

    /// <summary>The remote user's password, kept private so only the sign in arguments can read it.</summary>
    private readonly string _secret;

    /// <summary>Initializes the endpoint.</summary>
    /// <param name="baseAddress">The address of the panel, ending at its root.</param>
    /// <param name="username">The remote user the plugin signs in as.</param>
    /// <param name="secret">The remote user's password.</param>
    private IspConfigEndpoint(Uri baseAddress, string username, string secret)
    {
        BaseAddress = baseAddress;
        Username = username;
        _secret = secret;
    }

    /// <summary>
    /// Gets the address of the panel, ending at its root; it is also the address of the panel's login page.
    /// </summary>
    public Uri BaseAddress { get; }

    /// <summary>Gets the remote user the plugin signs in as.</summary>
    public string Username { get; }

    /// <summary>Builds the endpoint of a server the host saved.</summary>
    /// <param name="server">
    /// The server: host name, optional port, the HTTPS setting, the remote user in the user name and its password in
    /// the API token.
    /// </param>
    /// <returns>
    /// The endpoint, or <see langword="null"/> when the host name, the port, the user or the password cannot be used:
    /// missing, blank, or holding a character that cannot be sent.
    /// </returns>
    public static IspConfigEndpoint? TryCreate(PanelServerConnection server)
    {
        var blank = string.IsNullOrWhiteSpace(server.Username) || string.IsNullOrWhiteSpace(server.ApiToken);
        var unsendable = !IspConfigInputRules.IsSendable(server.Username)
            || !IspConfigInputRules.IsSendable(server.ApiToken);
        if (blank || unsendable)
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(server.Hostname) || Uri.CheckHostName(server.Hostname) == UriHostNameType.Unknown)
        {
            return null;
        }

        var port = server.Port ?? IspConfigConnectionDefaults.Port;
        if (port is < IspConfigConnectionDefaults.MinPort or > IspConfigConnectionDefaults.MaxPort)
        {
            return null;
        }

        var scheme = server.UseSsl ? SecureScheme : PlainScheme;
        var baseAddress = new UriBuilder(scheme, server.Hostname, port).Uri;
        return new IspConfigEndpoint(baseAddress, server.Username, server.ApiToken);
    }

    /// <summary>Builds the address of one remote function.</summary>
    /// <param name="method">The function name, such as <c>client_get</c>.</param>
    /// <returns>The absolute address; the name is its query string, and nothing else is ever in it.</returns>
    public Uri MethodUri(string method)
    {
        return new UriBuilder(BaseAddress) { Path = RemotePath, Query = method }.Uri;
    }

    /// <summary>Builds the arguments of the sign in.</summary>
    /// <returns>The remote user and its password, in the order the <c>login</c> function takes them.</returns>
    public JsonObject CreateLoginArguments()
    {
        return new JsonObject
        {
            [IspConfigFields.Username] = Username,
            [IspConfigFields.Password] = _secret,
        };
    }

    /// <summary>
    /// Describes the endpoint without its secret, so a log line or a failed assertion cannot leak it.
    /// </summary>
    /// <returns>The description.</returns>
    public override string ToString()
    {
        return $"IspConfigEndpoint {{ BaseAddress = {BaseAddress}, Username = {Username}, Secret = *** }}";
    }
}
