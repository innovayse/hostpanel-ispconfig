namespace Innovayse.Hostpanel.Plugins.IspConfig.Infrastructure.Configuration;

/// <summary>
/// The names of the arguments, the record fields and the fixed values of the ISPConfig remote API. The panel's JSON
/// server hands the members of a request to the PHP function by position, so the order in which a call writes its
/// arguments is the order of the function's signature, and the names here are those of its parameters.
/// </summary>
public static class IspConfigFields
{
    /// <summary>The remote user's name in a sign in.</summary>
    public const string Username = "username";

    /// <summary>The password in a sign in, and the password field of a client.</summary>
    public const string Password = "password";

    /// <summary>The argument that carries the session id.</summary>
    public const string SessionId = "session_id";

    /// <summary>The argument and record field that carry a client's number.</summary>
    public const string ClientId = "client_id";

    /// <summary>The argument that names the reseller a client belongs to; zero means none.</summary>
    public const string ResellerId = "reseller_id";

    /// <summary>The argument that carries the fields of a record.</summary>
    public const string Params = "params";

    /// <summary>The argument that asks a write to check its data without storing it.</summary>
    public const string ReadOnly = "readonly";

    /// <summary>The argument that carries the filter of a read.</summary>
    public const string PrimaryId = "primary_id";

    /// <summary>The client field with the contact person's name.</summary>
    public const string ContactName = "contact_name";

    /// <summary>The client field with the contact e-mail address.</summary>
    public const string Email = "email";

    /// <summary>The client field with the language of the panel for the client.</summary>
    public const string Language = "language";

    /// <summary>The client field with the theme of the panel for the client.</summary>
    public const string UserTheme = "usertheme";

    /// <summary>The client field with the number of the main client template.</summary>
    public const string TemplateMaster = "template_master";

    /// <summary>The client field with the numbers of the additional client templates.</summary>
    public const string TemplateAdditional = "template_additional";

    /// <summary>The client field that is <c>y</c> while the client is locked.</summary>
    public const string Locked = "locked";

    /// <summary>The client field with the number of the web server new sites are placed on.</summary>
    public const string DefaultWebServer = "default_webserver";

    /// <summary>The client template field with the template's number.</summary>
    public const string TemplateId = "template_id";

    /// <summary>The client template field with the template's name.</summary>
    public const string TemplateName = "template_name";

    /// <summary>The client template field that tells a main template from an additional one.</summary>
    public const string TemplateType = "template_type";

    /// <summary>The web site field with the server the site is placed on.</summary>
    public const string ServerId = "server_id";

    /// <summary>The web site field with the address the site listens on.</summary>
    public const string IpAddress = "ip_address";

    /// <summary>The web site field with the domain name.</summary>
    public const string Domain = "domain";

    /// <summary>The web site field with the kind of site.</summary>
    public const string Type = "type";

    /// <summary>The web site field with the site a sub domain or alias belongs to.</summary>
    public const string ParentDomainId = "parent_domain_id";

    /// <summary>The web site field with the way the site is told apart from others on one address.</summary>
    public const string VhostType = "vhost_type";

    /// <summary>The web site field with the disk quota.</summary>
    public const string HdQuota = "hd_quota";

    /// <summary>The web site field with the traffic quota.</summary>
    public const string TrafficQuota = "traffic_quota";

    /// <summary>The web site field that switches CGI on or off.</summary>
    public const string Cgi = "cgi";

    /// <summary>The web site field that switches server side includes on or off.</summary>
    public const string Ssi = "ssi";

    /// <summary>The web site field that switches the run as the site's own user on or off.</summary>
    public const string Suexec = "suexec";

    /// <summary>The web site field that switches custom error pages on or off.</summary>
    public const string ErrorDocs = "errordocs";

    /// <summary>The web site field that adds the <c>www</c> host name.</summary>
    public const string IsSubdomainWww = "is_subdomainwww";

    /// <summary>The web site field with the sub domain.</summary>
    public const string Subdomain = "subdomain";

    /// <summary>The web site field that switches PHP on or off.</summary>
    public const string Php = "php";

    /// <summary>The web site field that switches TLS on or off.</summary>
    public const string Ssl = "ssl";

    /// <summary>The web site field that switches the site on or off.</summary>
    public const string Active = "active";

    /// <summary>The web site field with the number of the group that owns the site.</summary>
    public const string GroupId = "sys_groupid";

    /// <summary>The value that switches a flag on.</summary>
    public const string Yes = "y";

    /// <summary>The value that switches a flag off.</summary>
    public const string No = "n";

    /// <summary>
    /// The <see cref="TemplateType"/> of a main client template, which is what the host calls a package.
    /// </summary>
    public const string MainTemplate = "m";

    /// <summary>The <see cref="Type"/> of a primary web site.</summary>
    public const string PrimarySite = "vhost";

    /// <summary>The <see cref="VhostType"/> of a site told apart by its host name.</summary>
    public const string NameBasedSite = "name";

    /// <summary>The <see cref="IpAddress"/> that stands for every address of the server.</summary>
    public const string AnyAddress = "*";

    /// <summary>The <see cref="Subdomain"/> value of the <c>www</c> host name.</summary>
    public const string WwwSubdomain = "www";

    /// <summary>The language a new client gets.</summary>
    public const string DefaultLanguage = "en";

    /// <summary>The theme a new client gets.</summary>
    public const string DefaultTheme = "default";

    /// <summary>The quota value that means no limit of the site's own; the client's template sets the limits.</summary>
    public const int Unlimited = -1;

    /// <summary>The value of a numeric flag that is off, and of "no reseller".</summary>
    public const int Zero = 0;

    /// <summary>The value of a numeric flag that is on.</summary>
    public const int One = 1;
}
