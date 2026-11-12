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
}
