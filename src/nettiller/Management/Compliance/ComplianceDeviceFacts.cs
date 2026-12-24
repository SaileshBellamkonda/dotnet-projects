// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance;

/// <summary>
/// What is known about a device besides its configuration.
/// </summary>
public sealed record ComplianceDeviceFacts
{
	/// <summary>Gets the inventory attributes of the device; <c>role</c>, <c>site</c> and <c>tags</c> are read by the rules.</summary>
	/// <value>A map that compares keys exactly; empty by default.</value>
	public IReadOnlyDictionary<string, string> Attributes { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);
}
