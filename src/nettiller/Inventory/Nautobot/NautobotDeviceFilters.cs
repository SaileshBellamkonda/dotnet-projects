// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.Nautobot;

/// <summary>
/// Which devices of a server are listed. Location, role, tag and platform filters are applied by the server; the status filter is applied by the source, so that a device it leaves out is reported as skipped.
/// </summary>
/// <remarks>
/// <para>An empty list filters nothing, except <see cref="Statuses"/>: see there.</para>
/// </remarks>
public sealed class NautobotDeviceFilters
{
	/// <summary>Gets the locations to list.</summary>
	/// <value>Location names or ids; empty by default.</value>
	public IList<string> Locations { get; } = [];

	/// <summary>Gets the device roles to list.</summary>
	/// <value>Role names or ids; empty by default.</value>
	public IList<string> Roles { get; } = [];

	/// <summary>Gets the tags a listed device carries.</summary>
	/// <value>Tag names or ids; empty by default.</value>
	public IList<string> Tags { get; } = [];

	/// <summary>Gets the platforms to list.</summary>
	/// <value>Platform names or ids; empty by default.</value>
	public IList<string> Platforms { get; } = [];

	/// <summary>Gets the statuses to list.</summary>
	/// <value>Status names such as <c>Active</c> or <c>Staged</c>, compared ignoring case. Empty, the default, lists active devices only.</value>
	public IList<string> Statuses { get; } = [];
}
