// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.Workflow.Ui.History.RunGraphFixtures;

namespace GoldBull.Workflow.Ui.History;

/// <summary>
/// Proves the approval node read from history: pending, approved, denied, timed out and withdrawn, and that an approval
/// which was asked again or left behind by an ended execution never reads as pending.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RunGraphApprovalTests
{
	[Fact]
	public void AnUndecidedApproval_IsWaiting()
	{
		RunGraph graph = RunGraphBuilder.Build(RunGraphFixtures.History(Turn(), Started("{}"), ApprovalRequested(0, "a1")), "Running");

		RunGraphNode approval = graph.Nodes[1];
		Assert.Equal(RunGraphNodeKind.Approval, approval.Kind);
		Assert.Equal(RunGraphNodeState.Waiting, approval.State);
		Assert.Equal("finance", approval.Name);
		Assert.Equal("a1", approval.ApprovalId);
		Assert.Equal("Pay invoice 42?", approval.Description);
		Assert.Equal(new DateTimeOffset(2026, 1, 3, 3, 0, 0, TimeSpan.Zero), approval.DueAt);
		Assert.Null(approval.EndedAt);
		Assert.Equal("start>2", Edges(graph));
	}

	[Theory]
	[InlineData("Approve", RunGraphNodeState.Approved)]
	[InlineData("Deny", RunGraphNodeState.Denied)]
	[InlineData("TimeOut", RunGraphNodeState.TimedOut)]
	public void ADecision_SettlesTheApprovalAndWhatFollowsIsScheduledAfterIt(string decision, RunGraphNodeState expected)
	{
		RunGraph graph = RunGraphBuilder.Build(RunGraphFixtures.History(
			Turn(),
			Started("{}"),
			ApprovalRequested(0, "a1"),
			Turn(),
			ApprovalResolved(0, "a1", decision),
			Step(1, "Pay"),
			Turn(),
			StepCompleted(1),
			Ended(2, "Completed")));

		Assert.Equal($"start:Start:Completed 2:Approval:{expected} 5:Step:Completed end:End:Completed", Nodes(graph));
		Assert.Equal("start>2 2>5 5>end", Edges(graph));
		Assert.Equal(4, graph.Nodes[1].OutcomeSequenceNumber);
		Assert.NotNull(graph.Nodes[1].EndedAt);
	}

	[Fact]
	public void ADenial_KeepsItsReasonAndWhoDecided()
	{
		RunGraph graph = RunGraphBuilder.Build(RunGraphFixtures.History(
			Turn(),
			Started("{}"),
			ApprovalRequested(0, "a1"),
			Turn(),
			ApprovalResolved(0, "a1", "Deny", reason: "Over budget", decidedBy: "alice"),
			Ended(1, "Completed")));

		Assert.Equal("Over budget", graph.Nodes[1].DecisionReason);
		Assert.Equal("alice", graph.Nodes[1].DecidedBy);
	}

	[Fact]
	public void AWithdrawnApproval_IsCanceledAndNothingIsDrawnAsFollowingIt()
	{
		RunGraph graph = RunGraphBuilder.Build(RunGraphFixtures.History(
			Turn(),
			Started("{}"),
			ApprovalRequested(0, "a1"),
			Step(1, "Escalate"),
			Turn(),
			StepCompleted(1),
			ApprovalCanceled(2, 0, "a1"),
			Step(3, "Archive")), "Running");

		Assert.Equal("start:Start:Completed 2:Approval:Canceled 3:Step:Completed 7:Step:Scheduled end:End:Pending", Nodes(graph));
		Assert.Equal("start>2 start>3 3>7", Edges(graph));
		Assert.Equal(6, graph.Nodes[1].OutcomeSequenceNumber);
	}

	// A rewind or a re-run asks again under a new id, and a decision made about the replaced request answers nothing.
	[Fact]
	public void ADecisionForAReplacedApproval_LeavesTheNewOnePending()
	{
		RunGraph graph = RunGraphBuilder.Build(RunGraphFixtures.History(
			Turn(),
			Started("{}"),
			ApprovalRequested(0, "a2"),
			Turn(),
			ApprovalResolved(0, "a1", "Approve"),
			ApprovalCanceled(1, 0, "a1")), "Running");

		Assert.Equal(RunGraphNodeState.Waiting, graph.Nodes[1].State);
		Assert.Null(graph.Nodes[1].DecisionReason);
	}

	[Theory]
	[InlineData("Terminated")]
	[InlineData("Failed")]
	[InlineData("Canceled")]
	public void AnApprovalLeftOpenByAnEndedExecution_IsCanceled(string status)
	{
		RunGraph graph = RunGraphBuilder.Build(RunGraphFixtures.History(Turn(), Started("{}"), ApprovalRequested(0, "a1")), status);

		Assert.Equal(RunGraphNodeState.Canceled, graph.Nodes[1].State);
	}

	// A rewound execution is reported as continued as new, but its history records that it failed.
	[Fact]
	public void AnApprovalLeftOpenByARewoundExecution_IsCanceled()
	{
		RunGraph graph = RunGraphBuilder.Build(
			RunGraphFixtures.History(Turn(), Started("{}"), ApprovalRequested(0, "a1"), Turn(), Ended(1, "Failed")),
			"ContinuedAsNew",
			"e2");

		Assert.Equal(RunGraphNodeState.Canceled, graph.Nodes[1].State);
	}

	// The turn that continues an execution is not stored, and the decision may have arrived in it.
	[Fact]
	public void AnApprovalWithoutARecordedDecisionInAContinuedExecution_IsNotRecorded()
	{
		RunGraph graph = RunGraphBuilder.Build(RunGraphFixtures.History(Turn(), Started("{}"), ApprovalRequested(0, "a1")), "ContinuedAsNew", "e2");

		Assert.Equal(RunGraphNodeState.NotRecorded, graph.Nodes[1].State);
	}

	private static string Nodes(RunGraph graph)
		=> string.Join(' ', graph.Nodes.Select(node => $"{Key(node.Id)}:{node.Kind}:{node.State}"));

	private static string Edges(RunGraph graph)
		=> string.Join(' ', graph.Edges.Select(edge => $"{Key(edge.SourceId)}>{Key(edge.TargetId)}"));

	private static string Key(long id) => id switch
	{
		RunGraph.START_NODE_ID => "start",
		RunGraph.END_NODE_ID => "end",
		_ => id.ToString(CultureInfo.InvariantCulture),
	};
}
