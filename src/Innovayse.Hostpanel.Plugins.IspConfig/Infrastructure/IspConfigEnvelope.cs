using System.Text.Json;
using Innovayse.Hostpanel.Plugins.IspConfig.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.IspConfig.Infrastructure;

/// <summary>One answer of the ISPConfig JSON server, read: what its code says and the value it returned.</summary>
/// <param name="Fault">What the answer's code says.</param>
/// <param name="Response">
/// The value the call returned; <see cref="JsonValueKind.Undefined"/> when the answer had none.
/// </param>
internal sealed record IspConfigEnvelope(IspConfigFault Fault, JsonElement Response);
