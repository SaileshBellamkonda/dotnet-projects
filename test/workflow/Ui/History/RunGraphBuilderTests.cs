// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.History;

/// <summary>
/// Proves the nodes, states and edges read from each kind of history. A node is written <c>key:kind:state</c> and an
/// edge <c>source>target</c>, where a key is <c>start</c>, <c>end</c> or the sequence number of a history row.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class RunGraphBuilderTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void NullHistory_Throws()
		=> Assert.Throws<ArgumentNullException>(() => RunGraphBuilder.Build(null!));

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void EmptyHistory_HasAPendingStartAndEnd()
	{
		RunGraph graph = RunGraphBuilder.Build([]);

		Assert.Equal("start:Start:Pending end:End:Pending", Nodes(graph));
		Assert.Empty(graph.Edges);
	}

	// The engine stores nothing of the turn that continued an execution, so one that continued at once has no history.
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void EmptyHistoryOfAContinuedExecution_HasAStartThatRan()
	{
		RunGraph graph = RunGraphBuilder.Build([], "ContinuedAsNew", "e2");

		Assert.Equal("start:Start:Completed end:ContinuedAsNew:ContinuedAsNew", Nodes(graph));
		Assert.Equal("start>end", Edges(graph));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Sequential_ChainsEveryStepFromStartToEnd()
	{
		RunGraph graph = RunGraphBuilder.Build(RunGraphFixtures.Sequential);

		Assert.Equal("start:Start:Completed 2:Step:Completed 5:Step:Completed end:End:Completed", Nodes(graph));
		Assert.Equal("start>2 2>5 5>end", Edges(graph));

		Assert.Equal("""{"orderId":42}""", graph.Nodes[0].Input);
		Assert.Equal("\"result\"", graph.Nodes[^1].Output);

		RunGraphNode reserve = graph.Nodes[1];
		Assert.Equal("Reserve", reserve.Name);
		Assert.Equal("\"Reserve input\"", reserve.Input);
		Assert.Equal("\"done\"", reserve.Output);
		Assert.Equal(2, reserve.SequenceNumber);
		Assert.Equal(4, reserve.OutcomeSequenceNumber);
		Assert.Equal(new DateTimeOffset(2026, 1, 2, 3, 0, 2, TimeSpan.Zero), reserve.StartedAt);
		Assert.Equal(new DateTimeOffset(2026, 1, 2, 3, 0, 4, TimeSpan.Zero), reserve.EndedAt);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RowsOutOfOrder_AreReadBySequenceNumber()
	{
		RunGraph graph = RunGraphBuilder.Build([.. RunGraphFixtures.Sequential.Reverse()]);

		Assert.Equal("start>2 2>5 5>end", Edges(graph));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void FanOutFanIn_JoinsEveryBranch()
	{
		RunGraph graph = RunGraphBuilder.Build(RunGraphFixtures.FanOutFanIn);

		Assert.Equal("start:Start:Completed 2:Step:Completed 3:Step:Completed 4:Step:Completed 11:Step:Completed end:End:Completed", Nodes(graph));
		Assert.Equal("start>2 start>3 start>4 3>11 2>11 4>11 11>end", Edges(graph));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WhenAny_LinksWorkOnlyFromWhatHadFinished()
	{
		RunGraph graph = RunGraphBuilder.Build(RunGraphFixtures.WhenAny);

		Assert.Equal("start:Start:Completed 2:Step:Completed 3:Step:Completed 6:Step:Completed end:End:Completed", Nodes(graph));
		Assert.Equal("start>2 start>3 2>6 3>end 6>end", Edges(graph));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RunningExecution_HasAnUnlinkedPendingEnd()
	{
		RunGraph graph = RunGraphBuilder.Build([.. RunGraphFixtures.WhenAny.Take(7)], "Running");

		Assert.Equal("start:Start:Completed 2:Step:Completed 3:Step:Scheduled 6:Step:Scheduled end:End:Pending", Nodes(graph));
		Assert.Equal("start>2 start>3 2>6", Edges(graph));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void DurableRetry_ShowsEachAttemptAndTheBackOffTimer()
	{
		RunGraph graph = RunGraphBuilder.Build(RunGraphFixtures.DurableRetry);

		Assert.Equal("start:Start:Completed 2:Step:Failed 5:Timer:Completed 8:Step:Completed end:End:Completed", Nodes(graph));
		Assert.Equal("start>2 2>5 5>8 8>end", Edges(graph));

		RunGraphFailure failure = Assert.IsType<RunGraphFailure>(graph.Nodes[1].Failure);
		Assert.Equal("boom", failure.Reason);
		Assert.Equal("System.TimeoutException", failure.ErrorType);
		Assert.Equal("The call timed out.", failure.ErrorMessage);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void SubWorkflows_CarryTheChildInstanceAndOutcome()
	{
		RunGraph graph = RunGraphBuilder.Build(RunGraphFixtures.SubWorkflow);

		Assert.Equal("start:Start:Completed 2:SubWorkflow:Completed 5:SubWorkflow:Failed end:End:Failed", Nodes(graph));
		Assert.Equal("start>2 2>5 5>end", Edges(graph));
		Assert.Equal("order-42:0", graph.Nodes[1].TargetInstanceId);
		Assert.Equal("no stock", graph.Nodes[2].Failure?.Reason);
		Assert.Equal("System.InvalidOperationException", graph.Nodes[^1].Failure?.ErrorType);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void EventWaitsWithTimeout_ReceiveTheirEventOrTimeOut()
	{
		RunGraph graph = RunGraphBuilder.Build(RunGraphFixtures.EventWaitWithTimeout);

		Assert.Equal("start:Start:Completed 2:EventWait:Completed 5:EventWait:TimedOut 8:Step:Completed end:End:Completed", Nodes(graph));
		Assert.Equal("start>2 2>5 5>8 8>end", Edges(graph));
		Assert.Equal("Approval", graph.Nodes[1].Name);
		Assert.Equal("\"yes\"", graph.Nodes[1].Output);
		Assert.Equal(new DateTimeOffset(2026, 1, 2, 4, 0, 0, TimeSpan.Zero), graph.Nodes[1].DueAt);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void EventWithoutTimeout_StandsBetweenTheWorkBeforeAndAfterIt()
	{
		RunGraph graph = RunGraphBuilder.Build(RunGraphFixtures.EventWithoutTimeout);

		Assert.Equal("start:Start:Completed 2:Step:Completed 6:EventWait:Completed 7:Step:Completed end:End:Completed", Nodes(graph));
		Assert.Equal("start>2 2>6 6>7 7>end", Edges(graph));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void EventsAwaitedTogether_StandSideBySide()
	{
		RunGraph graph = RunGraphBuilder.Build(RunGraphFixtures.History(
			RunGraphFixtures.Turn(),
			RunGraphFixtures.Started("{}"),
			RunGraphFixtures.Step(0, "Prepare"),
			RunGraphFixtures.Turn(),
			RunGraphFixtures.StepCompleted(0),
			RunGraphFixtures.Turn(),
			RunGraphFixtures.EventRaised("a", "1"),
			RunGraphFixtures.Turn(),
			RunGraphFixtures.EventRaised("b", "2"),
			RunGraphFixtures.Step(1, "Apply")));

		Assert.Equal("start>2 2>6 2>8 6>9 8>9", Edges(graph));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void EventDuringARunningStep_ForksBesideIt()
	{
		RunGraph graph = RunGraphBuilder.Build(RunGraphFixtures.History(
			RunGraphFixtures.Turn(),
			RunGraphFixtures.Started("{}"),
			RunGraphFixtures.Step(0, "Long"),
			RunGraphFixtures.Turn(),
			RunGraphFixtures.EventRaised("cancel", "true"),
			RunGraphFixtures.Step(1, "Stop")));

		Assert.Equal("start>2 start>4 4>5", Edges(graph));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExecutionDeadline_DecoratesTheStartInsteadOfAddingATimer()
	{
		RunGraph graph = RunGraphBuilder.Build(RunGraphFixtures.DeadlineBadge);

		Assert.Equal("start:Start:Completed 3:Step:NotRecorded end:End:Failed", Nodes(graph));
		Assert.Equal("start>3 start>end", Edges(graph));

		RunGraphDeadline deadline = Assert.IsType<RunGraphDeadline>(graph.Nodes[0].Deadline);
		Assert.Equal(new DateTimeOffset(2026, 1, 2, 4, 0, 0, TimeSpan.Zero), deadline.DueAt);
		Assert.True(deadline.IsExceeded);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void PendingExecutionDeadline_IsNotExceeded()
	{
		RunGraph graph = RunGraphBuilder.Build([.. RunGraphFixtures.DeadlineBadge.Take(4)]);

		Assert.False(graph.Nodes[0].Deadline?.IsExceeded);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void EntityLock_IsOneNodeFromRequestToRelease()
	{
		RunGraph graph = RunGraphBuilder.Build(RunGraphFixtures.EntityLocks);

		Assert.Equal("start:Start:Completed 2:EntityLock:Completed 5:Step:Completed 9:EntityCall:Completed end:End:Completed", Nodes(graph));
		Assert.Equal("start>2 2>5 5>9 9>end", Edges(graph));

		RunGraphNode entityLock = graph.Nodes[1];
		Assert.Equal(2, entityLock.LockSet.Count);
		Assert.Equal(4, entityLock.OutcomeSequenceNumber);
		Assert.Equal(new DateTimeOffset(2026, 1, 2, 3, 0, 8, TimeSpan.Zero), entityLock.EndedAt);
		Assert.Equal("@account@main", graph.Nodes[3].TargetInstanceId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void GrantedEntityLock_IsHeld()
	{
		RunGraph graph = RunGraphBuilder.Build([.. RunGraphFixtures.EntityLocks.Take(5)]);

		Assert.Equal("start:Start:Completed 2:EntityLock:Held end:End:Pending", Nodes(graph));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RefusedEntityLock_IsFailed()
	{
		RunGraph graph = RunGraphBuilder.Build(RunGraphFixtures.History(
			RunGraphFixtures.Turn(),
			RunGraphFixtures.Started("{}"),
			RunGraphFixtures.LockRequested(0),
			RunGraphFixtures.Turn(),
			RunGraphFixtures.EntityCallFailed(0)));

		Assert.Equal("start:Start:Completed 2:EntityLock:Failed end:End:Pending", Nodes(graph));
		Assert.Equal("not registered", graph.Nodes[1].Failure?.Reason);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ContinuedExecution_WithoutItsStatus_LooksUnfinished()
	{
		RunGraph graph = RunGraphBuilder.Build(RunGraphFixtures.ContinueAsNew);

		Assert.Equal("start:Start:Completed 2:EventWait:Completed 3:Step:Scheduled end:End:Pending", Nodes(graph));
		Assert.Equal("start>2 2>3", Edges(graph));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ContinuedExecution_WithItsStatus_EndsInAContinuedAsNewNode()
	{
		RunGraph graph = RunGraphBuilder.Build(RunGraphFixtures.ContinueAsNew, "ContinuedAsNew");

		Assert.Equal("start:Start:Completed 2:EventWait:Completed 3:Step:NotRecorded end:ContinuedAsNew:ContinuedAsNew", Nodes(graph));
		Assert.Equal("start>2 2>3 2>end", Edges(graph));
		Assert.Null(graph.Nodes[2].Failure);
		Assert.Null(graph.Nodes[^1].NextExecutionId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ContinuedAsNewNode_CarriesTheNextExecutionIdSupplied()
	{
		RunGraph graph = RunGraphBuilder.Build(RunGraphFixtures.ContinueAsNew, "ContinuedAsNew", "e2");

		Assert.Equal("e2", graph.Nodes[^1].NextExecutionId);
		Assert.All(graph.Nodes.SkipLast(1), node => Assert.Null(node.NextExecutionId));
	}

	[Theory]
	[InlineData(nameof(RunGraphFixtures.Sequential))]
	[InlineData(nameof(RunGraphFixtures.HistoryState))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ContinuedExecution_NeverEndsAsCompleted(string fixture)
	{
		RunGraph graph = RunGraphBuilder.Build(RunGraphFixtures.Get(fixture), "ContinuedAsNew", "e2");

		RunGraphNode end = graph.Nodes[^1];
		Assert.Equal(RunGraphNodeKind.ContinuedAsNew, end.Kind);
		Assert.Equal(RunGraphNodeState.ContinuedAsNew, end.State);
		Assert.Equal("e2", end.NextExecutionId);
		Assert.DoesNotContain(graph.Nodes, node => node.Kind == RunGraphNodeKind.End);
	}

	// A rewind supersedes a failed execution, which the store then reports as continued as new.
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RecordedFailureOfASupersededExecution_IsKept()
	{
		RunGraph graph = RunGraphBuilder.Build(RunGraphFixtures.SubWorkflow, "ContinuedAsNew", "e2");

		RunGraphNode end = graph.Nodes[^1];
		Assert.Equal(RunGraphNodeKind.End, end.Kind);
		Assert.Equal(RunGraphNodeState.Failed, end.State);
		Assert.Null(end.NextExecutionId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void NextExecutionIdOfAnExecutionThatDidNotContinue_IsIgnored()
	{
		RunGraph graph = RunGraphBuilder.Build(RunGraphFixtures.Sequential, "Completed", "e2");

		Assert.Equal(RunGraphNodeKind.End, graph.Nodes[^1].Kind);
		Assert.All(graph.Nodes, node => Assert.Null(node.NextExecutionId));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TerminationAfterAContinueAsNewRecord_EndsAsTerminated()
	{
		RunGraph graph = RunGraphBuilder.Build(RunGraphFixtures.History(
			RunGraphFixtures.Turn(),
			RunGraphFixtures.Started("1"),
			RunGraphFixtures.ContinuedAsNew(0, "2"),
			RunGraphFixtures.Ended(1, "Terminated")), nextExecutionId: "e2");

		Assert.Equal("start:Start:Completed end:End:Terminated", Nodes(graph));
		Assert.Null(graph.Nodes[^1].NextExecutionId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ContinueAsNewRecord_EndsTheExecutionWithTheNextInput()
	{
		RunGraph graph = RunGraphBuilder.Build(RunGraphFixtures.History(
			RunGraphFixtures.Turn(),
			RunGraphFixtures.Started("1"),
			RunGraphFixtures.Step(0, "Poll"),
			RunGraphFixtures.Turn(),
			RunGraphFixtures.StepCompleted(0),
			RunGraphFixtures.ContinuedAsNew(1, "2")));

		Assert.Equal("start:Start:Completed 2:Step:Completed end:ContinuedAsNew:ContinuedAsNew", Nodes(graph));
		Assert.Equal("start>2 2>end", Edges(graph));
		Assert.Equal("2", graph.Nodes[^1].Output);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void HistoryState_SettlesTheEndAndAddsNoNode()
	{
		RunGraph graph = RunGraphBuilder.Build(RunGraphFixtures.HistoryState);

		Assert.Equal("start:Start:Completed 2:Step:Completed end:End:Completed", Nodes(graph));
		Assert.Equal("start>2 2>end", Edges(graph));
		Assert.Equal("{}", graph.Nodes[0].Input);
		Assert.Equal("snapshot output", graph.Nodes[^1].Output);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void HistoryStateAlone_DescribesTheStartAndEnd()
	{
		RunGraph graph = RunGraphBuilder.Build(RunGraphFixtures.History(RunGraphFixtures.Snapshot("Completed")));

		Assert.Equal("start:Start:Completed end:End:Completed", Nodes(graph));
		Assert.Equal("start>end", Edges(graph));
		Assert.Equal("snapshot input", graph.Nodes[0].Input);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void PayloadThatIsNotJson_IsCarriedAsStored()
	{
		const string PAYLOAD = "<order id=\"42\"/>";

		RunGraph graph = RunGraphBuilder.Build(RunGraphFixtures.History(RunGraphFixtures.Turn(), RunGraphFixtures.Started(PAYLOAD)));

		Assert.Equal(PAYLOAD, graph.Nodes[0].Input);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void UnreadableOrUncorrelatedRows_AreSkipped()
	{
		IReadOnlyList<WorkflowHistoryEventResponse> history =
		[
			.. RunGraphFixtures.History(
				RunGraphFixtures.Turn(),
				RunGraphFixtures.Started("{}"),
				RunGraphFixtures.Step(0, "A"),
				RunGraphFixtures.StepCompleted(99)),
			new WorkflowHistoryEventResponse { SequenceNumber = 4 },
			new WorkflowHistoryEventResponse { SequenceNumber = 5, EventType = "StepCompleted" },
		];

		RunGraph graph = RunGraphBuilder.Build(history);

		Assert.Equal("start:Start:Completed 2:Step:Scheduled end:End:Pending", Nodes(graph));
		Assert.Equal("start>2", Edges(graph));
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
