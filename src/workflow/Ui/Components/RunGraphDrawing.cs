// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Ui.History;

namespace GoldBull.Workflow.Ui.Components;

/// <summary>One node of a drawing and where its top left corner is.</summary>
/// <param name="Node">The node.</param>
/// <param name="Layer">Its layer, from the start node.</param>
/// <param name="X">The horizontal coordinate.</param>
/// <param name="Y">The vertical coordinate.</param>
internal sealed record RunGraphBox(RunGraphNode Node, int Layer, int X, int Y);

/// <summary>One edge of a drawing.</summary>
/// <param name="Source">The earlier node.</param>
/// <param name="Target">The later node.</param>
/// <param name="Data">The data of the SVG path that draws it.</param>
internal sealed record RunGraphLine(RunGraphNode Source, RunGraphNode Target, string Data);

/// <summary>
/// Where a <see cref="RunGraph"/> is drawn: the boxes <see cref="RunGraphLayout"/> places, with a margin around them,
/// and the curves between them.
/// </summary>
/// <remarks>An edge that skips a layer passes below the nodes of the layers it skips, so that it is not read as theirs.</remarks>
internal sealed class RunGraphDrawing
{
	// The room left around the graph.
	private const int MARGIN = 24;

	// How far a curve reaches before it turns.
	private const int BEND = RunGraphLayout.LAYER_GAP / 2;

	private RunGraphDrawing(List<RunGraphBox> boxes, List<RunGraphLine> lines, int width, int height)
	{
		Boxes = boxes;
		Lines = lines;
		Width = width;
		Height = height;
	}

	/// <summary>Gets the nodes, in the order of the graph.</summary>
	public List<RunGraphBox> Boxes { get; }

	/// <summary>Gets the edges.</summary>
	public List<RunGraphLine> Lines { get; }

	/// <summary>Gets the width of the drawing.</summary>
	public int Width { get; }

	/// <summary>Gets the height of the drawing.</summary>
	public int Height { get; }

	/// <summary>Draws a graph.</summary>
	/// <param name="graph">The graph.</param>
	/// <returns>The drawing.</returns>
	public static RunGraphDrawing Create(RunGraph graph)
	{
		IReadOnlyList<RunGraphNodePosition> positions = RunGraphLayout.Compute(graph);

		List<RunGraphBox> boxes = new(positions.Count);
		Dictionary<long, RunGraphBox> byId = new(positions.Count);
		for (int index = 0; index < positions.Count; index++)
		{
			RunGraphNodePosition position = positions[index];
			RunGraphBox box = new(graph.Nodes[index], position.Layer, position.X + MARGIN, position.Y + MARGIN);
			boxes.Add(box);
			byId[position.NodeId] = box;
		}

		int width = boxes.Count == 0 ? 0 : boxes.Max(box => box.X) + RunGraphLayout.NODE_WIDTH;
		int height = boxes.Count == 0 ? 0 : boxes.Max(box => box.Y) + RunGraphLayout.NODE_HEIGHT;

		List<RunGraphLine> lines = new(graph.Edges.Count);
		foreach (RunGraphEdge edge in graph.Edges)
		{
			if (byId.TryGetValue(edge.SourceId, out RunGraphBox? source) && byId.TryGetValue(edge.TargetId, out RunGraphBox? target))
			{
				(string data, int lowest) = Curve(source, target, boxes);
				lines.Add(new RunGraphLine(source.Node, target.Node, data));
				height = Math.Max(height, lowest);
			}
		}

		return new RunGraphDrawing(boxes, lines, width + MARGIN, height + MARGIN);
	}

	// The path from the right of one box to the left of a later one, and the lowest point it reaches.
	private static (string Data, int Lowest) Curve(RunGraphBox source, RunGraphBox target, List<RunGraphBox> boxes)
	{
		int x1 = source.X + RunGraphLayout.NODE_WIDTH;
		int y1 = source.Y + (RunGraphLayout.NODE_HEIGHT / 2);
		int x2 = target.X;
		int y2 = target.Y + (RunGraphLayout.NODE_HEIGHT / 2);

		if (target.Layer - source.Layer <= 1)
		{
			return (string.Create(CultureInfo.InvariantCulture, $"M {x1} {y1} C {x1 + BEND} {y1}, {x2 - BEND} {y2}, {x2} {y2}"), Math.Max(y1, y2));
		}

		int lowestBox = Math.Max(source.Y, target.Y);
		foreach (RunGraphBox box in boxes)
		{
			if (box.Layer > source.Layer && box.Layer < target.Layer)
			{
				lowestBox = Math.Max(lowestBox, box.Y);
			}
		}

		int channel = lowestBox + RunGraphLayout.NODE_HEIGHT + (RunGraphLayout.NODE_GAP / 2);
		int enter = x1 + RunGraphLayout.LAYER_GAP;
		int leave = x2 - RunGraphLayout.LAYER_GAP;
		string data = string.Create(
			CultureInfo.InvariantCulture,
			$"M {x1} {y1} C {x1 + BEND} {y1}, {x1 + BEND} {channel}, {enter} {channel} L {leave} {channel} C {x2 - BEND} {channel}, {x2 - BEND} {y2}, {x2} {y2}");

		return (data, channel);
	}
}
