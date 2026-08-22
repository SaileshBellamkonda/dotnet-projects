// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.History;

/// <summary>
/// The flow of one execution, as <see cref="RunGraphBuilder"/> reads it from the execution's history: what ran, in
/// which state it is, and what was scheduled after what.
/// </summary>
/// <remarks>It carries no UI framework type, so any component can draw it.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public sealed record RunGraph
{
	/// <summary>The <see cref="RunGraphNode.Id"/> of the start node.</summary>
	public const long START_NODE_ID = -1;

	/// <summary>
	/// The <see cref="RunGraphNode.Id"/> of the end node, whether its kind is <see cref="RunGraphNodeKind.End"/> or
	/// <see cref="RunGraphNodeKind.ContinuedAsNew"/>.
	/// </summary>
	public const long END_NODE_ID = -2;

	/// <summary>
	/// Gets the nodes: the start node first, the end node last, and between them the others in the order history
	/// records them. Every edge points from an earlier node of this list to a later one.
	/// </summary>
	public required IReadOnlyList<RunGraphNode> Nodes { get; init; }

	/// <summary>Gets the edges.</summary>
	public required IReadOnlyList<RunGraphEdge> Edges { get; init; }

	/// <summary>Gets the attempts of the retried call that a node is one of.</summary>
	/// <param name="nodeId">The <see cref="RunGraphNode.Id"/> of any of the attempts.</param>
	/// <returns>
	/// The attempts, the first one first, following <see cref="RunGraphNode.PreviousAttemptId"/>. It is empty when the
	/// node is not part of a chain of at least two.
	/// </returns>
	public IReadOnlyList<RunGraphNode> AttemptsOf(long nodeId)
	{
		RunGraphNode? first = Nodes.FirstOrDefault(node => node.Id == nodeId);
		while (first?.PreviousAttemptId is { } previousId)
		{
			first = Nodes.FirstOrDefault(node => node.Id == previousId);
		}

		if (first is null)
		{
			return [];
		}

		List<RunGraphNode> attempts = [first];
		while (Nodes.FirstOrDefault(node => node.PreviousAttemptId == attempts[^1].Id) is { } next)
		{
			attempts.Add(next);
		}

		return attempts.Count > 1 ? attempts : [];
	}
}
