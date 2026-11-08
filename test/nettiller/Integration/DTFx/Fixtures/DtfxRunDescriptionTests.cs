// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.DTFx;

/// <summary>
/// Hermetic tests of the account a failed run gives of itself: <see cref="DtfxHistory.Timeline"/> and the failure message of <see cref="DtfxRun{TResult}.Completed"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DtfxRunDescriptionTests
{
	private const string INSTANCE_ID = "nt-it-0123456789abcdef";

	// The shape the server returns: camel-case properties, the event type as text, a time on every event, and the ids that tie a result or a timer to what it answers.
	private const string HISTORY =
		"""
		[
			{"eventType":"OrchestratorStarted","eventId":-1,"isPlayed":true,"timestamp":"2026-12-03T06:12:11.7319297Z"},
			{"eventType":"TaskScheduled","eventId":0,"isPlayed":true,"timestamp":"2026-12-03T06:12:11.7764089Z","name":"NetTiller/Command/SendBatch","version":"V2","input":"[{\"commands\":[\"show hang\"],\"connection\":{\"host\":\"127.0.0.1\"}}]"},
			{"eventType":"TaskFailed","eventId":-1,"isPlayed":true,"timestamp":"2026-12-03T06:12:14.756944Z","taskScheduledId":0,"reason":"[NT:Timeout] 1 seconds went by","failureDetails":{"errorType":"Timeout","errorMessage":"[NT:Timeout]"}},
			{"eventType":"TimerCreated","eventId":1,"isPlayed":false,"timestamp":"2026-12-03T06:12:14.8260528Z","fireAt":"2026-12-03T06:12:15.8204328Z"}
		]
		""";

	/// <summary>
	/// Verifies that the timeline gives one line per event, in history order, with its position, its time, its type and its ids, cuts a long text, and leaves out an object and the played flag.
	/// </summary>
	[Fact]
	public void Timeline_ForAHistory_ListsEveryEventWithItsTimeAndIds()
	{
		// Arrange
		DtfxHistory history = DtfxHistory.Parse(HISTORY);

		// Act
		string[] lines = history.Timeline().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);

		// Assert
		Assert.Equal(4, lines.Length);
		Assert.Equal("#00 2026-12-03T06:12:11.7319297Z OrchestratorStarted eventId=-1", lines[0].Trim());
		Assert.StartsWith("#01 2026-12-03T06:12:11.7764089Z TaskScheduled eventId=0 name=NetTiller/Command/SendBatch version=V2 input=[{\"commands\":[\"show hang\"],\"connection\":{\"host\":\"127.0.0.1", lines[1].Trim(), StringComparison.Ordinal);
		Assert.EndsWith("...", lines[1], StringComparison.Ordinal);
		Assert.Equal("#02 2026-12-03T06:12:14.756944Z TaskFailed eventId=-1 taskScheduledId=0 reason=[NT:Timeout] 1 seconds went by", lines[2].Trim());
		Assert.Equal("#03 2026-12-03T06:12:14.8260528Z TimerCreated eventId=1 fireAt=2026-12-03T06:12:15.8204328Z", lines[3].Trim());
		Assert.DoesNotContain("isPlayed", history.Timeline(), StringComparison.Ordinal);
		Assert.DoesNotContain("failureDetails", history.Timeline(), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the failure of a run that did not complete carries the output of the orchestration, the timeline of its history and the first line of each log entry about it.
	/// </summary>
	[Fact]
	public void Completed_WhenTheRunFailed_CarriesTheOutputTheTimelineAndTheLog()
	{
		// Arrange
		OrchestrationState state = new()
		{
			OrchestrationInstance = new OrchestrationInstance { InstanceId = INSTANCE_ID, ExecutionId = "e1" },
			OrchestrationStatus = OrchestrationStatus.Failed,
			Output = "the orchestration failed",
			CreatedTime = new DateTime(2026, 12, 3, 6, 12, 11, DateTimeKind.Utc),
			CompletedTime = new DateTime(2026, 12, 3, 6, 12, 15, DateTimeKind.Utc),
		};
		string[] log = [$"06:12:14.757 [Information] DurableTask.Core: {INSTANCE_ID}: Task activity failed: FailureSource:{Environment.NewLine}  Details: a stack trace that stays out"];
		DtfxRun<string> run = new(state, null, HISTORY, log);

		// Act
		Xunit.Sdk.XunitException failure = Assert.Throws<Xunit.Sdk.XunitException>(() => run.Completed);

		// Assert
		Assert.Contains($"Orchestration {INSTANCE_ID} ended Failed, not Completed. Output: the orchestration failed", failure.Message, StringComparison.Ordinal);
		Assert.Contains("TimerCreated eventId=1 fireAt=2026-12-03T06:12:15.8204328Z", failure.Message, StringComparison.Ordinal);
		Assert.Contains($"06:12:14.757 [Information] DurableTask.Core: {INSTANCE_ID}: Task activity failed: FailureSource:", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("a stack trace that stays out", failure.Message, StringComparison.Ordinal);
	}
}
