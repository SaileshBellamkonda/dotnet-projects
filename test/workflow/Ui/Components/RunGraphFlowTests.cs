// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Ui.History;

namespace GoldBull.Workflow.Ui.Components;

/// <summary>Covers <see cref="RunGraphFlow"/>: the nodes and edges the flow canvas is given for a run.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RunGraphFlowTests
{
	[Fact]
	public void EveryNodeAndEdge_IsMappedUnderItsIdWhereTheDrawingPutsIt()
	{
		RunGraph graph = Graph(
			[Node(RunGraph.START_NODE_ID, RunGraphNodeKind.Start), Node(2, RunGraphNodeKind.Step), Node(RunGraph.END_NODE_ID, RunGraphNodeKind.End)],
			[(RunGraph.START_NODE_ID, 2), (2, RunGraph.END_NODE_ID)]);
		RunGraphDrawing drawing = RunGraphDrawing.Create(graph);

		(IReadOnlyList<FlowNode> nodes, IReadOnlyList<FlowEdge> edges) = RunGraphFlow.Create(graph);

		Assert.Equal(["-1", "2", "-2"], nodes.Select(static node => node.Id));
		Assert.Equal(drawing.Boxes.Select(static box => ((double)box.X, (double)box.Y)), nodes.Select(static node => (node.X, node.Y)));
		Assert.Equal(graph.Nodes, nodes.Select(static node => Assert.IsType<RunGraphNode>(node.Data)));
		Assert.All(nodes, static node => Assert.Equal((RunGraphLayout.NODE_WIDTH, RunGraphLayout.NODE_HEIGHT), (node.Width, node.Height)));
		Assert.All(nodes, static node => Assert.False(node.Draggable || node.Connectable || node.Deletable));
		Assert.Equal([("-1", "2"), ("2", "-2")], edges.Select(static edge => (edge.Source, edge.Target)));
		Assert.Equal(edges.Count, edges.Select(static edge => edge.Id).Distinct(StringComparer.Ordinal).Count());
		Assert.All(edges, static edge => Assert.False(edge.Deletable));
	}

	[Fact]
	public void SubWorkflowApprovalAndTimerNodes_KeepTheirKind()
	{
		RunGraph graph = Graph(
			[
				Node(RunGraph.START_NODE_ID, RunGraphNodeKind.Start),
				Node(1, RunGraphNodeKind.SubWorkflow),
				Node(2, RunGraphNodeKind.Approval),
				Node(3, RunGraphNodeKind.Timer),
			],
			[(RunGraph.START_NODE_ID, 1), (RunGraph.START_NODE_ID, 2), (RunGraph.START_NODE_ID, 3)]);

		(IReadOnlyList<FlowNode> nodes, IReadOnlyList<FlowEdge> edges) = RunGraphFlow.Create(graph);

		Assert.Equal(
			[RunGraphNodeKind.Start, RunGraphNodeKind.SubWorkflow, RunGraphNodeKind.Approval, RunGraphNodeKind.Timer],
			nodes.Select(static node => ((RunGraphNode)node.Data!).Kind));
		Assert.Equal(3, edges.Count);
		Assert.Single(nodes.Skip(1).Select(static node => node.X).Distinct());
	}

	[Fact]
	public void AnEmptyGraph_HasNothing()
	{
		(IReadOnlyList<FlowNode> nodes, IReadOnlyList<FlowEdge> edges) = RunGraphFlow.Create(Graph([], []));

		Assert.Empty(nodes);
		Assert.Empty(edges);
	}

	private static RunGraphNode Node(long id, RunGraphNodeKind kind) => new() { Id = id, Kind = kind, State = RunGraphNodeState.Completed };

	private static RunGraph Graph(RunGraphNode[] nodes, (long Source, long Target)[] edges) => new()
	{
		Nodes = nodes,
		Edges = [.. edges.Select(static edge => new RunGraphEdge { SourceId = edge.Source, TargetId = edge.Target })],
	};
}
