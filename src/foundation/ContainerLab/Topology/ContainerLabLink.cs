// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ContainerLab.Topology;

/// <summary>
/// A point-to-point link between two node interfaces within a <see cref="ContainerLabTopology"/>.
/// </summary>
/// <remarks>
/// <para>
/// Maps to one entry under the <c>topology.links</c> block of a containerlab topology file. Each endpoint is a
/// string in containerlab's own <c>"&lt;node&gt;:&lt;interface&gt;"</c> form (for example <c>"n1:eth1"</c>), naming
/// the node by the key it was added under in the owning <see cref="ContainerLabTopology.Nodes"/> dictionary and the
/// interface to connect on that node. <see cref="ContainerLabTopologyBuilder.AddLink(string, string)"/> is the usual
/// way to construct one with exactly two endpoints; <see cref="ContainerLabTopologyDocumentWriter"/> rejects a link
/// that does not have exactly two.
/// </para>
/// </remarks>
public sealed record ContainerLabLink
{
	/// <summary>Gets the two endpoints the link connects.</summary>
	/// <value>Exactly two <c>"&lt;node&gt;:&lt;interface&gt;"</c> strings.</value>
	public required IReadOnlyList<string> Endpoints { get; init; }
}
