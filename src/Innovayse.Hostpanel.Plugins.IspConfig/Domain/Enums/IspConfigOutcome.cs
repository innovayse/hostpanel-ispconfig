namespace Innovayse.Hostpanel.Plugins.IspConfig.Domain.Enums;

/// <summary>How ISPConfig answered a call that names one client. The values start at 1 and 0 is not valid.</summary>
public enum IspConfigOutcome
{
    /// <summary>The panel did what was asked, or found what was asked for.</summary>
    Accepted = 1,

    /// <summary>The panel holds no such client.</summary>
    Absent = 2,

    /// <summary>The panel clearly and finally refused, and the result carries the reason.</summary>
    Refused = 3,
}
