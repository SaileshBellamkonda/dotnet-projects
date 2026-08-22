// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.History;

/// <summary>Where <see cref="RunGraphLayout"/> puts one node.</summary>
public sealed record RunGraphNodePosition
{
	/// <summary>Gets the <see cref="RunGraphNode.Id"/> of the node placed.</summary>
	public required long NodeId { get; init; }

	/// <summary>Gets the zero-based layer, counted from the start node.</summary>
	public required int Layer { get; init; }

	/// <summary>Gets the zero-based position within the layer.</summary>
	public required int Slot { get; init; }

	/// <summary>Gets the horizontal coordinate of the node's left edge, in layout units.</summary>
	public required int X { get; init; }

	/// <summary>Gets the vertical coordinate of the node's top edge, in layout units.</summary>
	public required int Y { get; init; }
}
