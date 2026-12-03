namespace Innovayse.Hostpanel.Plugins.IspConfig.Infrastructure.Configuration;

/// <summary>
/// The names of the ISPConfig remote API functions the plugin calls. Each is the query string of the address
/// <c>/remote/json.php</c>.
/// </summary>
public static class IspConfigMethods
{
    /// <summary>Signs a remote user in and answers the session id.</summary>
    public const string Login = "login";

    /// <summary>Ends a session.</summary>
    public const string Logout = "logout";

    /// <summary>Reads the client of a user name.</summary>
    public const string ClientGetByUsername = "client_get_by_username";

    /// <summary>Reads the client of a number.</summary>
    public const string ClientGet = "client_get";

    /// <summary>Lists the numbers of every client.</summary>
    public const string ClientGetAll = "client_get_all";

    /// <summary>Reads the group number a client's records are owned by.</summary>
    public const string ClientGetGroupId = "client_get_groupid";

    /// <summary>Lists the client templates.</summary>
    public const string ClientTemplatesGetAll = "client_templates_get_all";

    /// <summary>Adds a client.</summary>
    public const string ClientAdd = "client_add";

    /// <summary>Changes fields of a client.</summary>
    public const string ClientUpdate = "client_update";

    /// <summary>Deletes a client with every record it owns.</summary>
    public const string ClientDeleteEverything = "client_delete_everything";

    /// <summary>Reads web sites by a filter.</summary>
    public const string SitesWebDomainGet = "sites_web_domain_get";

    /// <summary>Adds a web site.</summary>
    public const string SitesWebDomainAdd = "sites_web_domain_add";

    /// <summary>Reads the disk usage of the web sites of a client, one record per site.</summary>
    public const string QuotaGetByUser = "quota_get_by_user";

    /// <summary>Reads the traffic of the web sites of a client, one record per host name.</summary>
    public const string TrafficQuotaGetByUser = "trafficquota_get_by_user";

    /// <summary>Reads the version of the ISPConfig installation.</summary>
    public const string ServerGetAppVersion = "server_get_app_version";
}
