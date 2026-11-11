namespace Innovayse.Hostpanel.Plugins.IspConfig.Tests.Support;

/// <summary>One client template the fake ISPConfig panel holds.</summary>
/// <param name="Id">The template's number.</param>
/// <param name="Name">The template's name.</param>
/// <param name="Type">The template type: <c>m</c> for a main template, <c>a</c> for an additional one.</param>
internal sealed record FakeTemplate(int Id, string Name, string Type);
