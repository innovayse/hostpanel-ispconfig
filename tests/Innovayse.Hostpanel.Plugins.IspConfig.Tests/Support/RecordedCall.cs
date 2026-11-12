using System.Text.Json.Nodes;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Tests.Support;

/// <summary>One request the plugin sent to the fake ISPConfig panel, captured for assertions.</summary>
/// <param name="Method">The remote function, which is the query string of the address.</param>
/// <param name="Uri">The full address the request was sent to.</param>
/// <param name="Body">The JSON body, with the members in the order they were written.</param>
internal sealed record RecordedCall(string Method, Uri Uri, JsonObject Body);
