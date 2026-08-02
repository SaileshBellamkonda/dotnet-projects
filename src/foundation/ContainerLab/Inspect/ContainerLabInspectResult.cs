// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ContainerLab.Inspect;

/// <summary>
/// The parsed result of a <c>containerlab inspect --format json</c> run, normalized to a flat list of nodes.
/// </summary>
/// <remarks>
/// <para>
/// This type is this library's own normalized shape, not a claim about the raw wire JSON. A real sample captured during this
/// library's own Docker-gated testing confirmed the raw shape is an object keyed by lab name whose value is an array
/// of nodes (<c>Dictionary&lt;string, List&lt;ContainerLabNodeStatus&gt;&gt;</c>) — see <see cref="ContainerLabNodeStatus"/>.
/// <see cref="ContainerLabJsonContext"/> also still registers the flat-array alternative
/// (<c>List&lt;ContainerLabNodeStatus&gt;</c>), kept as a defensive fallback though never actually observed.
/// <c>ContainerLabEnvironment.ParseInspectNodes</c> (a later piece, not part of this layer) tries both and flattens
/// whichever one matches into <see cref="Nodes"/>.
/// </para>
/// </remarks>
/// <seealso cref="ContainerLabNodeStatus"/>
/// <seealso cref="ContainerLabJsonContext"/>
public sealed record ContainerLabInspectResult
{
	/// <summary>Gets the inspected nodes.</summary>
	/// <value>One entry per node <c>inspect --format json</c> reported; empty when the lab has no nodes.</value>
	public required IReadOnlyList<ContainerLabNodeStatus> Nodes { get; init; }
}
