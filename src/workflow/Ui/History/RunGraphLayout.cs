// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.History;

/// <summary>Places the nodes of a <see cref="RunGraph"/> in layers that read from left to right.</summary>
/// <remarks>
/// A node's layer is one past the deepest node it follows, so work scheduled together shares a layer and every edge
/// points to a later one. The end node always has the last layer to itself. Within a layer, nodes are ordered by the
/// average height of the nodes they follow, which keeps edges from crossing needlessly, and each layer is centred on
/// the tallest one. The result depends on nothing but the graph. An edge that skips a layer is not routed around the
/// nodes of that layer.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public static class RunGraphLayout
{
	/// <summary>The width of a node, in layout units.</summary>
	public const int NODE_WIDTH = 192;

	/// <summary>The height of a node, in layout units.</summary>
	public const int NODE_HEIGHT = 56;

	/// <summary>The space between two layers, in layout units.</summary>
	public const int LAYER_GAP = 64;

	/// <summary>The space between two nodes of one layer, in layout units.</summary>
	public const int NODE_GAP = 24;

	private const int COLUMN_PITCH = NODE_WIDTH + LAYER_GAP;
	private const int ROW_PITCH = NODE_HEIGHT + NODE_GAP;

	/// <summary>Computes the position of every node.</summary>
	/// <param name="graph">The graph; an edge that does not point to a later node of <see cref="RunGraph.Nodes"/> is ignored.</param>
	/// <returns>One position per node, in the order of <see cref="RunGraph.Nodes"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="graph"/> is <see langword="null"/>.</exception>
	public static IReadOnlyList<RunGraphNodePosition> Compute(RunGraph graph)
	{
		ArgumentNullException.ThrowIfNull(graph);

		IReadOnlyList<RunGraphNode> nodes = graph.Nodes;
		if (nodes.Count == 0)
		{
			return [];
		}

		List<int>[] predecessors = Predecessors(graph);
		int[] layers = Layers(nodes, predecessors);

		List<(int Layer, List<int> Members)> columns =
		[
			.. Enumerable.Range(0, nodes.Count)
				.GroupBy(index => layers[index])
				.OrderBy(group => group.Key)
				.Select(group => (group.Key, group.ToList())),
		];
		int tallest = columns.Max(column => column.Members.Count);

		RunGraphNodePosition[] positions = new RunGraphNodePosition[nodes.Count];
		foreach ((int layer, List<int> members) in columns)
		{
			int top = (tallest - members.Count) * (ROW_PITCH / 2);
			int slot = 0;

			// Only earlier layers are read while sorting, and they are already placed.
			foreach (int index in members.OrderBy(member => Barycenter(predecessors[member], positions)).ThenBy(member => member))
			{
				positions[index] = new RunGraphNodePosition
				{
					NodeId = nodes[index].Id,
					Layer = layer,
					Slot = slot,
					X = layer * COLUMN_PITCH,
					Y = top + (slot * ROW_PITCH),
				};
				slot++;
			}
		}

		return positions;
	}

	private static List<int>[] Predecessors(RunGraph graph)
	{
		Dictionary<long, int> indexes = new(graph.Nodes.Count);
		List<int>[] predecessors = new List<int>[graph.Nodes.Count];
		for (int index = 0; index < predecessors.Length; index++)
		{
			indexes[graph.Nodes[index].Id] = index;
			predecessors[index] = [];
		}

		foreach (RunGraphEdge edge in graph.Edges)
		{
			if (indexes.TryGetValue(edge.SourceId, out int source) && indexes.TryGetValue(edge.TargetId, out int target) && source < target)
			{
				predecessors[target].Add(source);
			}
		}

		return predecessors;
	}

	private static int[] Layers(IReadOnlyList<RunGraphNode> nodes, List<int>[] predecessors)
	{
		int[] layers = new int[nodes.Count];
		int deepest = -1;
		int end = -1;

		for (int index = 0; index < nodes.Count; index++)
		{
			if (nodes[index].Id == RunGraph.END_NODE_ID)
			{
				end = index;
				continue;
			}

			layers[index] = predecessors[index].Count == 0 ? 0 : predecessors[index].Max(source => layers[source]) + 1;
			deepest = Math.Max(deepest, layers[index]);
		}

		if (end >= 0)
		{
			layers[end] = deepest + 1;
		}

		return layers;
	}

	private static double Barycenter(List<int> predecessors, RunGraphNodePosition[] positions)
		=> predecessors.Count == 0 ? 0 : predecessors.Average(source => positions[source].Y);
}
