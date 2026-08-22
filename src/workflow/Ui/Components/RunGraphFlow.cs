// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Ui.History;

namespace GoldBull.Workflow.Ui.Components;

/// <summary>
/// A <see cref="RunGraph"/> as the nodes and edges of the flow canvas, placed where <see cref="RunGraphDrawing"/> puts
/// them, so that the screen and the exported picture agree.
/// </summary>
/// <remarks>
/// <para>
/// The canvas routes its edges itself: unlike the exported picture, an edge that skips a layer is not led below the nodes
/// of the layers it skips.
/// </para>
/// </remarks>
internal static class RunGraphFlow
{
	/// <summary>Maps a graph.</summary>
	/// <param name="graph">The graph.</param>
	/// <returns>
	/// The nodes, in the order of the graph, each carrying its <see cref="RunGraphNode"/> as data, and the edges. Nothing
	/// of them can be dragged, connected or deleted.
	/// </returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="graph"/> is <see langword="null"/>.</exception>
	public static (IReadOnlyList<FlowNode> Nodes, IReadOnlyList<FlowEdge> Edges) Create(RunGraph graph)
	{
		ArgumentNullException.ThrowIfNull(graph);

		RunGraphDrawing drawing = RunGraphDrawing.Create(graph);

		List<FlowNode> nodes =
		[
			.. drawing.Boxes.Select(static box => new FlowNode(
				Id(box.Node.Id),
				box.X,
				box.Y,
				Data: box.Node,
				Width: RunGraphLayout.NODE_WIDTH,
				Height: RunGraphLayout.NODE_HEIGHT,
				Draggable: false,
				Connectable: false,
				Deletable: false)),
		];

		List<FlowEdge> edges =
		[
			.. drawing.Lines.Select(static line => new FlowEdge(
				$"{Id(line.Source.Id)}_{Id(line.Target.Id)}",
				Id(line.Source.Id),
				Id(line.Target.Id),
				Deletable: false,
				MarkerEnd: "arrow")),
		];

		return (nodes, edges);
	}

	/// <summary>Writes the id of a node as the canvas names it.</summary>
	/// <param name="nodeId">The <see cref="RunGraphNode.Id"/>.</param>
	/// <returns>The id as text.</returns>
	public static string Id(long nodeId) => nodeId.ToString(CultureInfo.InvariantCulture);
}
