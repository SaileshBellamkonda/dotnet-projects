// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.History;

/// <summary>Covers <see cref="RunGraphPreviews"/>: where the preview of each node comes from.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RunGraphPreviewsTests
{
	[Fact]
	public void ASummary_GivesEachNodeThePreviewAndSizeOfItsOwnRows()
	{
		IReadOnlyList<WorkflowHistoryEventResponse> history = RunGraphSummaryRows.Of(RunGraphFixtures.Sequential);

		IReadOnlyDictionary<long, RunGraphNodePreview> previews = RunGraphPreviews.Build(RunGraphBuilder.Build(history), history);

		Assert.Equal("{\"orderId\":42}", previews[RunGraph.START_NODE_ID].Input?.Preview);
		Assert.Equal("\"Reserve input\"", previews[2].Input?.Preview);
		Assert.Equal(15, previews[2].Input?.Size);
		Assert.Equal("\"done\"", previews[2].Output?.Preview);
		Assert.Equal("\"result\"", previews[RunGraph.END_NODE_ID].Output?.Preview);
	}

	[Fact]
	public void AnEventThatArrivedWithoutAWait_HasItsPayloadAsOutputOnly()
	{
		IReadOnlyList<WorkflowHistoryEventResponse> history = RunGraphSummaryRows.Of(RunGraphFixtures.EventWithoutTimeout);
		RunGraph graph = RunGraphBuilder.Build(history);
		long arrival = graph.Nodes.Single(node => node.Kind == RunGraphNodeKind.EventWait).Id;

		RunGraphNodePreview preview = RunGraphPreviews.Build(graph, history)[arrival];

		Assert.Null(preview.Input);
		Assert.Equal("true", preview.Output?.Preview);
	}

	[Fact]
	public void AHistoryReadInFull_IsCutToThePreviewLength()
	{
		string payload = new('a', RunGraphPreviews.PREVIEW_LENGTH + 10);
		IReadOnlyList<WorkflowHistoryEventResponse> history = RunGraphFixtures.History(RunGraphFixtures.Started(payload));

		RunGraphPayloadSummary? input = RunGraphPreviews.Build(RunGraphBuilder.Build(history), history)[RunGraph.START_NODE_ID].Input;

		Assert.NotNull(input);
		Assert.Equal(RunGraphPreviews.PREVIEW_LENGTH, input.Preview.Length);
		Assert.Equal(payload.Length, input.Size);
		Assert.True(input.IsPartial);
	}

	[Fact]
	public void WithoutHistory_TheStartAndEndTakeWhatTheExecutionHolds()
	{
		RunGraph graph = RunGraphBuilder.Build([], "Completed");

		IReadOnlyDictionary<long, RunGraphNodePreview> previews = RunGraphPreviews.Build(graph, [], "1", "2");

		Assert.Equal("1", previews[RunGraph.START_NODE_ID].Input?.Preview);
		Assert.Equal("2", previews[RunGraph.END_NODE_ID].Output?.Preview);
	}

	[Fact]
	public void AContinuedAsNewNode_ShowsTheInputOfTheNextExecution()
	{
		IReadOnlyList<WorkflowHistoryEventResponse> history = RunGraphSummaryRows.Of(RunGraphFixtures.ContinueAsNew);
		RunGraph graph = RunGraphBuilder.Build(history, "ContinuedAsNew", "e2");

		RunGraphNodePreview preview = RunGraphPreviews.Build(graph, history, "2", "3")[RunGraph.END_NODE_ID];

		Assert.Equal("3", preview.Output?.Preview);
	}

	[Fact]
	public void ANodeWithNeitherPayload_HasNoPreview()
	{
		IReadOnlyList<WorkflowHistoryEventResponse> history = RunGraphSummaryRows.Of(RunGraphFixtures.EntityLocks);
		RunGraph graph = RunGraphBuilder.Build(history);
		long entityLock = graph.Nodes.Single(node => node.Kind == RunGraphNodeKind.EntityLock).Id;

		Assert.False(RunGraphPreviews.Build(graph, history).ContainsKey(entityLock));
	}
}
