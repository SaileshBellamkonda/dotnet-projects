// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

/// <summary>
/// Hermetic tests of <see cref="ClabHistory"/> (the parsed history of an orchestration execution) and <see cref="ClabSecretScan"/>. The history sample has the shape the Durable Task server returns, with the property names a
/// real run of <c>NetTillerWorkerHostTests</c> showed (<c>eventType</c>, <c>eventId</c>, <c>taskScheduledId</c>, ...).
/// </summary>
[Collection(ContainerLabCollectionDefinition.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ClabHistoryTests
{
	private const string HISTORY = """
		[
			{"eventType":"OrchestratorStarted","eventId":-1,"isPlayed":false},
			{"eventType":"ExecutionStarted","name":"NetTiller/Port/Down","version":"1.0","input":"{}","eventId":-1,"isPlayed":true},
			{"eventType":"TaskScheduled","name":"NetTiller/Command/SendBatch","version":"","input":"{}","eventId":0},
			{"eventType":"TaskScheduled","name":"lab/NetTiller/Command/SendBatch","version":"","input":"{}","eventId":1},
			{"eventType":"TaskScheduled","name":"NetTiller/Config/Push","version":"","input":"{}","eventId":2},
			{"eventType":"TaskCompleted","taskScheduledId":0,"result":"{\"ok\":true}","eventId":-1},
			{"eventType":"TaskFailed","taskScheduledId":2,"reason":"boom","eventId":-1},
			{"eventType":"TimerCreated","eventId":3},
			{"eventType":"SubOrchestrationInstanceCreated","name":"NetTiller/Config/Push","instanceId":"parent_child1","eventId":4},
			{"eventType":"SubOrchestrationInstanceCreated","name":"NetTiller/Config/Push","instanceId":"parent_child2","eventId":5},
			{"eventType":"SubOrchestrationInstanceCompleted","taskScheduledId":4,"result":"{}","eventId":-1},
			{"eventType":"EventRaised","name":"go","input":"\"x\"","eventId":-1}
		]
		""";

	/// <summary>Verifies the parse: events in order with their type, name, instance id, reason, input and result.</summary>
	[Fact]
	public void Parse_ReadsTheEventsInOrder()
	{
		// Arrange / Act
		ClabHistory history = ClabHistory.Parse(HISTORY);

		// Assert
		Assert.Equal(12, history.Events.Count);
		Assert.Equal("ExecutionStarted", history.Events[1].Type);
		Assert.Equal("NetTiller/Port/Down", history.Events[1].Name);
		Assert.Equal("parent_child1", history.Events[8].InstanceId);
		Assert.Equal("boom", history.Events[6].Reason);
		Assert.Equal("{\"ok\":true}", history.Events[5].Result);
		Assert.Equal(2, history.Events[4].EventId);
		Assert.Equal(0, history.Events[5].TaskScheduledId);
		Assert.Equal(-1, history.Events[0].TaskScheduledId);
		Assert.Equal(HISTORY, history.Json);
	}

	/// <summary>Verifies the counting helpers: scheduled operations match a keyed domain's name too, events are counted by type, and children and completions are matched to their scheduling events by id.</summary>
	[Fact]
	public void CountingHelpers_FollowTheOperationNotJustTheName()
	{
		// Arrange
		ClabHistory history = ClabHistory.Parse(HISTORY);

		// Act / Assert
		Assert.Equal(2, history.Scheduled("NetTiller/Command/SendBatch"));
		Assert.Equal(1, history.Scheduled("NetTiller/Config/Push"));
		Assert.Equal(0, history.Scheduled("NetTiller/Command/Other"));
		Assert.Equal(1, history.Count(ClabHistory.TASK_FAILED));
		Assert.Equal(1, history.Count(ClabHistory.TIMER_CREATED));
		Assert.Equal(1, history.Count(ClabHistory.EVENT_RAISED));
		Assert.Equal(1, history.Completed("NetTiller/Command/SendBatch"));
		Assert.Equal(0, history.Completed("NetTiller/Config/Push"));
		Assert.Equal(["NetTiller/Command/SendBatch", "lab/NetTiller/Command/SendBatch", "NetTiller/Config/Push"], history.ScheduledNames);
		Assert.Equal(["parent_child1", "parent_child2"], history.ChildInstanceIds);
		Assert.Equal(1, history.ChildrenFinished("NetTiller/Config/Push"));
	}

	/// <summary>Verifies that an empty history parses to no events and that the counting helpers reject blank names.</summary>
	[Fact]
	public void Parse_AnEmptyHistory_HasNoEvents()
	{
		// Arrange / Act
		ClabHistory history = ClabHistory.Parse("[]");

		// Assert
		Assert.Empty(history.Events);
		Assert.Empty(history.ChildInstanceIds);
		Assert.Equal(0, history.Scheduled("NetTiller/Command/SendBatch"));
		Assert.Throws<ArgumentException>(() => history.Scheduled(" "));
		Assert.Throws<ArgumentException>(() => history.Count(""));
	}

	/// <summary>Verifies that the secret scan finds exactly the secrets that occur (case-sensitively), ignores empty ones, and reports a leak by position only.</summary>
	[Fact]
	public void SecretScan_FindsOccurringSecretsAndReportsOnlyThePosition()
	{
		// Arrange
		const string Text = "login ok; password is Hunter2 and enable is s3cr3t";

		// Act
		IReadOnlyList<string> found = ClabSecretScan.Find(Text, ["Hunter2", "hunter2", "", "absent", "s3cr3t", "Hunter2"]);
		Exception? failure = Record.Exception(() => ClabSecretScan.AssertClean("the output of x", Text, ["Hunter2"]));
		Exception? clean = Record.Exception(() => ClabSecretScan.AssertClean("the output of x", Text, ["absent"]));

		// Assert
		Assert.Equal(["Hunter2", "s3cr3t"], found);
		Assert.NotNull(failure);
		Assert.Contains("the output of x contains 1 configured secret(s), first at index 22", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("Hunter2", failure.Message, StringComparison.Ordinal);
		Assert.Null(clean);
		Assert.Empty(ClabSecretScan.Find(null, ["x"]));
	}
}
