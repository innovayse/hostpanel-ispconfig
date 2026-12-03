using System.Text.Json.Nodes;
namespace Innovayse.Hostpanel.Plugins.IspConfig.Tests.Support;

/// <summary>One client the fake ISPConfig panel holds, with its web sites.</summary>
internal sealed class FakeClient
{
    /// <summary>Gets or sets the client's number.</summary>
    public int Id { get; set; }

    /// <summary>Gets or sets the client's user name.</summary>
    public string Username { get; set; } = string.Empty;

    /// <summary>Gets or sets the client's password; synthetic.</summary>
    public string Password { get; set; } = string.Empty;

    /// <summary>Gets or sets a value indicating whether the client is locked.</summary>
    public bool Locked { get; set; }

    /// <summary>Gets or sets the number of the main client template the client is on.</summary>
    public int PackageId { get; set; }

    /// <summary>Gets or sets the number of the web server new sites are placed on.</summary>
    public int WebServerId { get; set; }

    /// <summary>Gets or sets the number of the group that owns the client's records.</summary>
    public int GroupId { get; set; }

    /// <summary>Gets the domain names of the client's web sites.</summary>
    public List<string> Domains { get; } = [];

    /// <summary>Gets or sets the number of the reseller the client was added under.</summary>
    public int ResellerId { get; set; }

    /// <summary>Gets or sets the fields the client was added with, as the plugin sent them.</summary>
    public JsonObject? ClientFields { get; set; }

    /// <summary>Gets the fields of every web site added to the client, as the plugin sent them.</summary>
    public List<JsonObject> SiteFields { get; } = [];

    /// <summary>Gets or sets the disk space the panel's monitor reports for the client's site in kilobytes, or <see langword="null"/> when it has not measured yet.</summary>
    public long? DiskUsedKb { get; set; }

    /// <summary>Gets or sets the disk quota of the client's site in megabytes; <c>-1</c> is unlimited.</summary>
    public long DiskQuotaMb { get; set; } = -1;

    /// <summary>Gets or sets the monthly traffic quota of the client's site in megabytes; <c>-1</c> is unlimited.</summary>
    public long TrafficQuotaMb { get; set; } = -1;

    /// <summary>Gets or sets the bytes the client's site sent this month, or <see langword="null"/> for no traffic row.</summary>
    public long? TrafficBytes { get; set; }
}
