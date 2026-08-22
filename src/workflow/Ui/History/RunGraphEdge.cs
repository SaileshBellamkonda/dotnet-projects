// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.History;

/// <summary>
/// States that the target node was scheduled after the source node had finished. It says nothing about data: history
/// does not record whether the target used anything the source produced.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public sealed record RunGraphEdge
{
	/// <summary>What an edge means, for labelling it.</summary>
	public const string LABEL = "scheduled after";

	/// <summary>Gets the <see cref="RunGraphNode.Id"/> of the earlier node.</summary>
	public required long SourceId { get; init; }

	/// <summary>Gets the <see cref="RunGraphNode.Id"/> of the later node.</summary>
	public required long TargetId { get; init; }
}
