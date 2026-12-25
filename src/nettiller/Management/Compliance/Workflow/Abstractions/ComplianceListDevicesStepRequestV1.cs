// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.Workflow;

/// <summary>
/// Asks for the devices of an inventory source.
/// </summary>
/// <param name="Source">The name of the registered inventory source.</param>
/// <remarks>
/// A device is listed when it passes every filter that is not empty. Sites and roles are read from the inventory
/// attributes <c>site</c> and <c>role</c>, tags from the comma separated attribute <c>tags</c>, all compared without
/// regard to case.
/// </remarks>
public sealed record ComplianceListDevicesStepRequestV1(string Source) : BaseInput
{
	/// <summary>Gets the sites of which a device has to have one; empty for every site.</summary>
	public IReadOnlyList<string> Sites { get; init; } = [];

	/// <summary>Gets the roles of which a device has to have one; empty for every role.</summary>
	public IReadOnlyList<string> Roles { get; init; } = [];

	/// <summary>Gets the tags of which a device has to carry one; empty for every device.</summary>
	public IReadOnlyList<string> Tags { get; init; } = [];
}
