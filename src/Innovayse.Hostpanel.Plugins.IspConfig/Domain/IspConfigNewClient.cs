using System.Text;
using Hostpanel.Sdk.Plugins.Diagnostics;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Domain;

/// <summary>Everything ISPConfig needs to add a client. The password is a secret and prints masked.</summary>
/// <param name="Username">The new user name; already checked by <see cref="IspConfigUsernames"/>.</param>
/// <param name="Password">The initial password. Secret.</param>
/// <param name="ContactName">The name of the contact person of the client.</param>
/// <param name="Email">The contact address of the client; already checked by <see cref="IspConfigEmails"/>.</param>
/// <param name="PackageId">The number of the main client template the client starts on.</param>
public sealed record IspConfigNewClient(
    string Username,
    string Password,
    string ContactName,
    string Email,
    int PackageId)
{
    /// <summary>Gets the language, theme and reseller of the client; the defaults when the product sets none.</summary>
    public IspConfigSiteOptions Options { get; init; } = IspConfigSiteOptions.Defaults;

    /// <summary>Prints the record without its password, so the generated <c>ToString</c> never reveals it.</summary>
    /// <param name="builder">The builder the generated <c>ToString</c> is assembling.</param>
    /// <returns>Always <see langword="true"/>: members are written.</returns>
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Username = ").Append(Username);
        builder.Append(", Password = ").Append(SecretMask.Text);
        builder.Append(", ContactName = ").Append(ContactName);
        builder.Append(", Email = ").Append(Email);
        builder.Append(", PackageId = ").Append(PackageId);
        return true;
    }
}
