// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ContainerLab.Topology;

/// <summary>
/// An immutable description of a containerlab network topology: the set of nodes to deploy and the links between
/// them.
/// </summary>
/// <remarks>
/// <para>
/// Produced by <see cref="ContainerLabTopologyBuilder"/> and rendered into the YAML document containerlab reads by
/// <see cref="ContainerLabTopologyDocumentWriter"/>. Maps to the top level of a containerlab topology file:
/// <see cref="Name"/>, <see cref="Prefix"/>, and <see cref="Mgmt"/> are top-level fields; <see cref="Nodes"/> and
/// <see cref="Links"/> are the <c>nodes</c> and <c>links</c> entries of the <c>topology</c> block.
/// </para>
/// <para>
/// <see cref="Nodes"/> is keyed by the node name containerlab uses both as the YAML map key and, prefixed with the
/// lab name, as the deployed container's name (<c>clab-&lt;lab&gt;-&lt;node&gt;</c>). <see cref="Links"/> entries
/// reference node names through that same key, not through a separate identifier.
/// </para>
/// </remarks>
public sealed record ContainerLabTopology
{
	/// <summary>Gets the name of the lab.</summary>
	/// <value>
	/// A non-empty lab name. containerlab uses it to prefix every container and network it creates for the lab
	/// (<c>clab-&lt;name&gt;-&lt;node&gt;</c>).
	/// </value>
	public required string Name { get; init; }

	/// <summary>Gets the prefix containerlab applies to generated container names.</summary>
	/// <value>A prefix string, or <see langword="null"/> to use containerlab's own default (<c>"clab"</c>).</value>
	public string? Prefix { get; init; }

	/// <summary>Gets the management network settings of the lab.</summary>
	/// <value>The management network configuration, or <see langword="null"/> to let containerlab generate one.</value>
	public ContainerLabMgmtNetwork? Mgmt { get; init; }

	/// <summary>Gets the nodes of the topology, keyed by node name.</summary>
	/// <value>A map of node name to its configuration; empty when the topology has no nodes yet.</value>
	public IReadOnlyDictionary<string, ContainerLabNode> Nodes { get; init; } = new Dictionary<string, ContainerLabNode>();

	/// <summary>Gets the links between nodes in the topology.</summary>
	/// <value>A list of point-to-point links; empty when the topology has no links yet.</value>
	public IReadOnlyList<ContainerLabLink> Links { get; init; } = [];
}
