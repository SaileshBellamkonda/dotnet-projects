// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance;

/// <summary>
/// The devices a rule is meant for. An empty list does not narrow the choice.
/// </summary>
/// <remarks>Roles, sites and tags are read from the inventory attributes <c>role</c>, <c>site</c> and <c>tags</c> (comma separated); values are compared ignoring case.</remarks>
public sealed class ComplianceAppliesTo
{
	internal ComplianceAppliesTo()
	{
	}

	/// <summary>Gets the device types the rule is meant for.</summary>
	public IReadOnlyList<string> DeviceTypes { get; internal init; } = [];

	/// <summary>Gets the roles the rule is meant for.</summary>
	public IReadOnlyList<string> Roles { get; internal init; } = [];

	/// <summary>Gets the sites the rule is meant for.</summary>
	public IReadOnlyList<string> Sites { get; internal init; } = [];

	/// <summary>Gets the tags of which a device needs one for the rule to apply.</summary>
	public IReadOnlyList<string> Tags { get; internal init; } = [];

	/// <summary>Gets the device keys of the devices the rule leaves out.</summary>
	public IReadOnlyList<string> ExcludedDevices { get; internal init; } = [];
}
