namespace Innovayse.Hostpanel.Plugins.IspConfig.Domain;

/// <summary>A main client template of ISPConfig, which is what the host calls a package.</summary>
/// <param name="Id">The panel's number for the template.</param>
/// <param name="Name">The template's name, which is the package name the host sends.</param>
public sealed record IspConfigPackage(int Id, string Name);
