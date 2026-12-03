namespace Innovayse.Hostpanel.Plugins.IspConfig.Tests.Support;

/// <summary>One client template the fake ISPConfig panel holds.</summary>
/// <param name="Id">The template's number.</param>
/// <param name="Name">The template's name.</param>
/// <param name="Type">The template type: <c>m</c> for a main template, <c>a</c> for an additional one.</param>
internal sealed record FakeTemplate(int Id, string Name, string Type)
{
    /// <summary>Gets the disk quota in megabytes; <c>-1</c> is unlimited.</summary>
    public long WebQuotaMb { get; init; } = -1;

    /// <summary>Gets the monthly traffic quota in megabytes; <c>-1</c> is unlimited.</summary>
    public long TrafficQuotaMb { get; init; } = -1;

    /// <summary>Gets the number of mailboxes; <c>-1</c> is unlimited.</summary>
    public int Mailboxes { get; init; } = -1;

    /// <summary>Gets the number of databases; <c>-1</c> is unlimited.</summary>
    public int Databases { get; init; } = -1;

    /// <summary>Gets the number of web sites; <c>-1</c> is unlimited.</summary>
    public int WebDomains { get; init; } = -1;
}
