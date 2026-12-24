// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.NetBox;

/// <summary>
/// Which devices of a server are listed. Site, role, tag and platform filters are applied by the server; the status filter is applied by the source, so that a device it leaves out is reported as skipped.
/// </summary>
/// <remarks>
/// <para>An empty list filters nothing, except <see cref="Statuses"/>: see there.</para>
/// </remarks>
public sealed class NetBoxDeviceFilters
{
	/// <summary>Gets the sites to list.</summary>
	/// <value>Site slugs; empty by default.</value>
	public IList<string> Sites { get; } = [];

	/// <summary>Gets the device roles to list.</summary>
	/// <value>Role slugs; empty by default.</value>
	public IList<string> Roles { get; } = [];

	/// <summary>Gets the tags a listed device carries.</summary>
	/// <value>Tag slugs; empty by default.</value>
	public IList<string> Tags { get; } = [];

	/// <summary>Gets the platforms to list.</summary>
	/// <value>Platform slugs; empty by default.</value>
	public IList<string> Platforms { get; } = [];

	/// <summary>Gets the statuses to list.</summary>
	/// <value>Status values such as <c>active</c> or <c>staged</c>. Empty, the default, lists active devices only.</value>
	public IList<string> Statuses { get; } = [];
}
