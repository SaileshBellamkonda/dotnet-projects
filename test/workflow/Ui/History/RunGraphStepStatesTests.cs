// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.History;

/// <summary>Covers <see cref="RunGraphStepStates"/> and the attempts of retried steps in a <see cref="RunGraph"/>.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RunGraphStepStatesTests
{
	[Fact]
	public void ScheduledSteps_TakeTheStateOfTheQueue()
	{
		RunGraph graph = RunGraphBuilder.Build(RunGraphFixtures.History(
			RunGraphFixtures.Turn(),
			RunGraphFixtures.Started("{}"),
			RunGraphFixtures.Step(0, "Reserve"),
			RunGraphFixtures.Step(1, "Charge"),
			RunGraphFixtures.Step(2, "Notify")));

		RunGraph shown = RunGraphStepStates.Apply(graph, [Pending(0, "Reserve", "Queued"), Pending(1, "Charge", "Running")]);

		Assert.Equal(
			[RunGraphNodeState.Queued, RunGraphNodeState.Running, RunGraphNodeState.Scheduled],
			shown.Nodes.Where(node => node.Kind == RunGraphNodeKind.Step).Select(node => node.State));
	}

	[Fact]
	public void AnAnswerThatSaysNothingAboutTheGraph_LeavesItAsItIs()
	{
		RunGraph graph = RunGraphBuilder.Build(RunGraphFixtures.Sequential);

		Assert.Same(graph, RunGraphStepStates.Apply(graph, null));
		Assert.Same(graph, RunGraphStepStates.Apply(graph, []));

		// Both steps have finished, so what is still queued for them says nothing.
		Assert.Same(graph, RunGraphStepStates.Apply(graph, [Pending(0, "Reserve", "Running"), Pending(9, "Charge", "Queued")]));
	}

	[Fact]
	public void AStepOfAnotherName_IsNotTakenForTheOneWithItsTaskId()
	{
		RunGraph graph = RunGraphBuilder.Build(RunGraphFixtures.History(
			RunGraphFixtures.Turn(),
			RunGraphFixtures.Started("{}"),
			RunGraphFixtures.Step(0, "Reserve")));

		Assert.Same(graph, RunGraphStepStates.Apply(graph, [Pending(0, "Charge", "Running")]));
	}

	[Fact]
	public void ARetry_IsLinkedToTheAttemptBeforeIt()
	{
		RunGraph graph = RunGraphBuilder.Build(RunGraphFixtures.NumberedRetry);

		Assert.Equal([2L, 8L], graph.AttemptsOf(2).Select(node => node.Id));
		Assert.Equal([2L, 8L], graph.AttemptsOf(8).Select(node => node.Id));
		Assert.Empty(graph.AttemptsOf(5));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void RetriesSideBySide_AreToldApartByTheirInput(bool summary)
	{
		IReadOnlyList<WorkflowHistoryEventResponse> history = RunGraphFixtures.History(
			RunGraphFixtures.Turn(),
			RunGraphFixtures.Started("{}"),
			RunGraphFixtures.Step(0, "Charge", attempt: 1, input: "\"a\""),
			RunGraphFixtures.Step(1, "Charge", attempt: 1, input: "\"b\""),
			RunGraphFixtures.Turn(),
			RunGraphFixtures.StepFailed(0),
			RunGraphFixtures.StepFailed(1),
			RunGraphFixtures.Timer(2),
			RunGraphFixtures.Timer(3),
			RunGraphFixtures.Turn(),
			RunGraphFixtures.TimerFired(2),
			RunGraphFixtures.TimerFired(3),
			RunGraphFixtures.Step(4, "Charge", attempt: 2, input: "\"b\""),
			RunGraphFixtures.Step(5, "Charge", attempt: 2, input: "\"a\""));

		RunGraph graph = RunGraphBuilder.Build(summary ? RunGraphSummaryRows.Of(history) : history);

		Assert.Equal([3L, 12L], graph.AttemptsOf(12).Select(node => node.Id));
		Assert.Equal([2L, 13L], graph.AttemptsOf(13).Select(node => node.Id));
	}

	private static WorkflowPendingStepResponse Pending(int taskId, string name, string state)
		=> new() { TaskId = taskId, Name = name, State = state };
}
