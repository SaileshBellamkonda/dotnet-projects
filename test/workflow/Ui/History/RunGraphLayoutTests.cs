// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.History;

/// <summary>Proves the layered placement over the same histories the graph itself is proved against.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class RunGraphLayoutTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void NullGraph_Throws()
		=> Assert.Throws<ArgumentNullException>(() => RunGraphLayout.Compute(null!));

	[Theory]
	[InlineData(nameof(RunGraphFixtures.Sequential))]
	[InlineData(nameof(RunGraphFixtures.FanOutFanIn))]
	[InlineData(nameof(RunGraphFixtures.WhenAny))]
	[InlineData(nameof(RunGraphFixtures.DurableRetry))]
	[InlineData(nameof(RunGraphFixtures.SubWorkflow))]
	[InlineData(nameof(RunGraphFixtures.EventWaitWithTimeout))]
	[InlineData(nameof(RunGraphFixtures.EventWithoutTimeout))]
	[InlineData(nameof(RunGraphFixtures.DeadlineBadge))]
	[InlineData(nameof(RunGraphFixtures.EntityLocks))]
	[InlineData(nameof(RunGraphFixtures.ContinueAsNew))]
	[InlineData(nameof(RunGraphFixtures.HistoryState))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void EveryHistory_IsLaidOutInLayersWithoutOverlap(string fixture)
	{
		RunGraph graph = RunGraphBuilder.Build(RunGraphFixtures.Get(fixture));

		IReadOnlyList<RunGraphNodePosition> positions = RunGraphLayout.Compute(graph);

		Assert.Equal(graph.Nodes.Select(node => node.Id), positions.Select(position => position.NodeId));

		for (int first = 0; first < positions.Count; first++)
		{
			for (int second = first + 1; second < positions.Count; second++)
			{
				Assert.True(
					Math.Abs(positions[first].X - positions[second].X) >= RunGraphLayout.NODE_WIDTH
					|| Math.Abs(positions[first].Y - positions[second].Y) >= RunGraphLayout.NODE_HEIGHT,
					$"Nodes {positions[first].NodeId} and {positions[second].NodeId} overlap.");
			}
		}

		Dictionary<long, int> layers = positions.ToDictionary(position => position.NodeId, position => position.Layer);
		Assert.All(graph.Edges, edge => Assert.True(layers[edge.SourceId] < layers[edge.TargetId]));
		Assert.All(positions.SkipLast(1), position => Assert.True(position.Layer < layers[RunGraph.END_NODE_ID]));

		Assert.Equal(positions, RunGraphLayout.Compute(RunGraphBuilder.Build(RunGraphFixtures.Get(fixture))));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ParallelSteps_ShareALayerAndTheRestIsCentred()
	{
		IReadOnlyList<RunGraphNodePosition> positions = RunGraphLayout.Compute(RunGraphBuilder.Build(RunGraphFixtures.FanOutFanIn));

		Assert.Equal("start:0:0 2:1:0 3:1:1 4:1:2 11:2:0 end:3:0", Placement(positions));

		int column = RunGraphLayout.NODE_WIDTH + RunGraphLayout.LAYER_GAP;
		int row = RunGraphLayout.NODE_HEIGHT + RunGraphLayout.NODE_GAP;
		Assert.All(positions, position => Assert.Equal(position.Layer * column, position.X));
		Assert.Equal(row, positions[0].Y);
		Assert.Equal(0, positions[1].Y);
		Assert.Equal(row, positions[2].Y);
		Assert.Equal(2 * row, positions[3].Y);
		Assert.Equal(row, positions[4].Y);
		Assert.Equal(row, positions[5].Y);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Children_AreOrderedByWhereTheirParentsSit()
	{
		RunGraph graph = RunGraphBuilder.Build(RunGraphFixtures.History(
			RunGraphFixtures.Turn(),
			RunGraphFixtures.Started("{}"),
			RunGraphFixtures.Step(0, "A"),
			RunGraphFixtures.Step(1, "B"),
			RunGraphFixtures.Turn(),
			RunGraphFixtures.StepCompleted(1),
			RunGraphFixtures.Step(2, "AfterB"),
			RunGraphFixtures.Turn(),
			RunGraphFixtures.StepCompleted(0),
			RunGraphFixtures.Step(3, "AfterA")));

		Assert.Equal("start:0:0 2:1:0 3:1:1 6:2:1 9:2:0 end:3:0", Placement(RunGraphLayout.Compute(graph)));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void UnlinkedEnd_StillHasTheLastLayer()
	{
		RunGraph graph = RunGraphBuilder.Build([.. RunGraphFixtures.WhenAny.Take(7)]);

		Assert.Equal("start:0:0 2:1:0 3:1:1 6:2:0 end:3:0", Placement(RunGraphLayout.Compute(graph)));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ContinuedAsNewNode_HasTheLastLayerToItself()
	{
		RunGraph graph = RunGraphBuilder.Build(RunGraphFixtures.ContinueAsNew, "ContinuedAsNew");

		Assert.Equal("start:0:0 2:1:0 3:2:0 end:3:0", Placement(RunGraphLayout.Compute(graph)));
	}

	private static string Placement(IReadOnlyList<RunGraphNodePosition> positions)
		=> string.Join(' ', positions.Select(position => $"{Key(position.NodeId)}:{position.Layer}:{position.Slot}"));

	private static string Key(long id) => id switch
	{
		RunGraph.START_NODE_ID => "start",
		RunGraph.END_NODE_ID => "end",
		_ => id.ToString(CultureInfo.InvariantCulture),
	};
}
