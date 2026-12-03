namespace Innovayse.Hostpanel.Plugins.IspConfig.Domain;

/// <summary>
/// A main client template of ISPConfig, which is what the host calls a package. The limits are the template's own; a
/// limit the panel reports as unlimited or does not report is <see langword="null"/>.
/// </summary>
/// <param name="Id">The panel's number for the template.</param>
/// <param name="Name">The template's name, which is the package name the host sends.</param>
public sealed record IspConfigPackage(int Id, string Name)
{
    /// <summary>Gets the disk quota in megabytes, or <see langword="null"/>.</summary>
    public long? DiskLimitMb { get; init; }

    /// <summary>Gets the monthly traffic quota in megabytes, or <see langword="null"/>.</summary>
    public long? TrafficLimitMb { get; init; }

    /// <summary>Gets the number of mailboxes, or <see langword="null"/>.</summary>
    public int? MailboxesLimit { get; init; }

    /// <summary>Gets the number of databases, or <see langword="null"/>.</summary>
    public int? DatabasesLimit { get; init; }

    /// <summary>Gets the number of web sites, or <see langword="null"/>.</summary>
    public int? DomainsLimit { get; init; }
}
