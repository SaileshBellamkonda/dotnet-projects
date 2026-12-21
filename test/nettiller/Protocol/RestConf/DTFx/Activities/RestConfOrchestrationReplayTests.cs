// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DurableTask.Core.Command;
using DurableTask.Core.History;

namespace GoldBull.NetTiller.Protocol.RestConf.DTFx.Activities;

/// <summary>
/// Tests that an orchestration which uses the RESTCONF activities is replay safe: it decides only from its input, from the outputs that the history stores and from the closed codes in the reasons of failures, so a worker that replays its history after a restart,
/// on another day, takes the decisions that the history records and does not run a write again.
/// </summary>
/// <remarks>
/// <para>
/// The orchestrations are written for the tests (the package ships none) and run on a real, in-process Durable Task engine with the activities of the satellite, registered by its verb, behind a fake RESTCONF client. A live run keeps its body in memory and never replays it,
/// so each test feeds the recorded history to a fresh executor, as a worker does after a restart, and compares what it decides with what the live run recorded. The same replay is the check that can fail: <see cref="Replay_OfAnOrchestrationThatDecidesOnReplaying_IsRefused"/>
/// shows it on an orchestration that is not deterministic.
/// </para>
/// </remarks>
public sealed class RestConfOrchestrationReplayTests
{
	private const string OLD = "{\"ietf-interfaces:interface\":{\"name\":\"eth0\",\"enabled\":false}}";

	private const string NEW = "{\"ietf-interfaces:interface\":{\"name\":\"eth0\",\"enabled\":true}}";

	private const string PATH = "data/ietf-interfaces:interfaces/interface=eth0";

	private static ApplyInput Apply(string verb = "Put") => new(verb, PATH, NEW);

	/// <summary>Gets the days that the clock of a replay is moved: none, a month into the past and a month into the future.</summary>
	/// <value>The days.</value>
	public static TheoryData<int> ClockShifts => [0, -30, 30];

	/// <summary>Gets what a write that was answered with a failure status reaches an orchestration as (see the shared failure cases of the two layers).</summary>
	/// <value>The write, the status of the answer, the code, whether a retry policy must not repeat it and whether it carries the rollback token.</value>
	public static TheoryData<string, string, string, bool, bool> WriteFailures => RestConfParityCases.WriteFailures;

	/// <summary>Gets the kinds of failure that the client raises for a read, with the code that the activity reports.</summary>
	/// <value>The kind and the code.</value>
	public static TheoryData<string, string> ReadFailures
	{
		get
		{
			TheoryData<string, string> rows = [];
			foreach (object?[] row in RestConfParityCases.ErrorTable.Select(static data => ((ITheoryDataRow)data).GetData()).Where(static row => (string?)row[0] == FakeRestConfClient.GET))
			{
				rows.Add((string)row[1]!, (string)row[2]!);
			}

			return rows;
		}
	}

	private static string? RecordedResult(RestConfOrchestrationRun run) => run.History.OfType<ExecutionCompletedEvent>().Single().Result;

	private static string[] Scheduled(RestConfOrchestrationRun run) => [.. run.History.OfType<TaskScheduledEvent>().Select(static scheduled => scheduled.Name!)];

	private static string[] Calls(RestConfOrchestrationHost host) => [.. host.Client.Calls.Select(static call => call.Verb)];

	// The replay has to end in the completion that the live run recorded, without a decision that the history does not hold.
	private static void AssertReplayTakesTheRecordedDecisions(RestConfOrchestrationRun run, string name = RestConfTestOrchestrationNames.APPLY)
	{
		RestConfReplay replay = RestConfOrchestrationHost.Replay(name, run.History);

		Assert.Equal(OrchestrationStatus.Completed, replay.Status);
		Assert.Equal(RecordedResult(run), replay.Result);
		Assert.Empty(replay.NewActions);
	}

	#region Decisions

	/// <summary>
	/// Verifies that the orchestration reads the resource, writes it with the <c>RestConf/Put</c> activity and reads it back, in that order, that it ends as applied, and that the history holds one activity for each call and the device holds the new value.
	/// </summary>
	[Fact(Timeout = 60_000)]
	public async Task Apply_WhenTheValueDiffers_ReadsWritesAndReadsBack()
	{
		// Arrange
		await using RestConfOrchestrationHost host = await RestConfOrchestrationHost.StartAsync(TestContext.Current.CancellationToken);
		host.Device.Seed(PATH, OLD);

		// Act
		RestConfOrchestrationRun run = await host.RunAsync(RestConfTestOrchestrationNames.APPLY, Apply(), TimeSpan.Zero, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal("Applied", run.Result!.Outcome);
		Assert.Equal([FakeRestConfClient.GET, FakeRestConfClient.PUT, FakeRestConfClient.GET], Calls(host));
		Assert.Equal(["RestConf/Get", "RestConf/Put", "RestConf/Get"], Scheduled(run));
		Assert.Equal(NEW, host.Device.Data[PATH]);
		AssertReplayTakesTheRecordedDecisions(run);
	}

	/// <summary>
	/// Verifies that the orchestration decides from the stored output of the first read and not from the device: a resource that already holds the value is not written, and the replay takes the same decision.
	/// </summary>
	[Fact(Timeout = 60_000)]
	public async Task Apply_WhenTheDeviceHoldsTheValue_WritesNothing()
	{
		// Arrange
		await using RestConfOrchestrationHost host = await RestConfOrchestrationHost.StartAsync(TestContext.Current.CancellationToken);
		host.Device.Seed(PATH, NEW);

		// Act
		RestConfOrchestrationRun run = await host.RunAsync(RestConfTestOrchestrationNames.APPLY, Apply(), TimeSpan.Zero, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal("Unchanged", run.Result!.Outcome);
		Assert.Equal([FakeRestConfClient.GET], Calls(host));
		AssertReplayTakesTheRecordedDecisions(run);
	}

	#endregion

	#region Replay

	/// <summary>
	/// Verifies that the replay of a recorded history takes the decisions that the live run recorded when the clock of the replay is not the clock of the run: every timestamp of the history is moved by a month into the past and into the future, and the replay still ends in the same
	/// result, the elapsed time that the orchestration reads included, with no activity to schedule and no timer to create.
	/// </summary>
	/// <param name="days">How many days the clock of the replay is moved.</param>
	[Theory(Timeout = 60_000)]
	[MemberData(nameof(ClockShifts))]
	public async Task Replay_WithAChangedClock_TakesTheSameDecisions(int days)
	{
		// Arrange
		await using RestConfOrchestrationHost host = await RestConfOrchestrationHost.StartAsync(TestContext.Current.CancellationToken);
		host.Device.Seed(PATH, OLD);
		RestConfOrchestrationRun run = await host.RunAsync(RestConfTestOrchestrationNames.APPLY, Apply(), TimeSpan.FromDays(days), TestContext.Current.CancellationToken);

		// Act
		RestConfReplay replay = RestConfOrchestrationHost.Replay(RestConfTestOrchestrationNames.APPLY, run.History);

		// Assert
		Assert.Equal(days, Math.Round((run.History[0].Timestamp - DateTime.UtcNow).TotalDays));
		Assert.Equal(OrchestrationStatus.Completed, replay.Status);
		Assert.Equal(RecordedResult(run), replay.Result);
		Assert.Empty(replay.NewActions);
		Assert.Equal("Applied", run.Result!.Outcome);
	}

	/// <summary>
	/// Verifies that a history that holds a write is not run again by the engine: the history is cut after the write was recorded and before the read-back was scheduled, as a worker that stopped in between leaves it, and the replay asks for the read-back only, never for the
	/// write.
	/// </summary>
	[Fact(Timeout = 60_000)]
	public async Task Replay_OfAHistoryThatHoldsTheWrite_SchedulesOnlyWhatIsMissing()
	{
		// Arrange
		await using RestConfOrchestrationHost host = await RestConfOrchestrationHost.StartAsync(TestContext.Current.CancellationToken);
		host.Device.Seed(PATH, OLD);
		RestConfOrchestrationRun run = await host.RunAsync(RestConfTestOrchestrationNames.APPLY, Apply(), TimeSpan.Zero, TestContext.Current.CancellationToken);
		int write = run.History.OfType<TaskScheduledEvent>().Single(static scheduled => scheduled.Name == "RestConf/Put").EventId;
		int cut = run.History.ToList().FindIndex(candidate => candidate is TaskCompletedEvent completed && completed.TaskScheduledId == write);
		IReadOnlyList<HistoryEvent> stopped = [.. run.History.Take(cut + 1)];
		int callsBefore = host.Client.Calls.Count;

		// Act
		RestConfReplay replay = RestConfOrchestrationHost.Replay(RestConfTestOrchestrationNames.APPLY, stopped);

		// Assert
		ScheduleTaskOrchestratorAction missing = Assert.IsType<ScheduleTaskOrchestratorAction>(Assert.Single(replay.NewActions));
		Assert.Equal("RestConf/Get", missing.Name);
		Assert.Null(replay.Status);
		Assert.Equal(callsBefore, host.Client.Calls.Count);
	}

	/// <summary>
	/// Verifies that the replay check can fail: an orchestration that takes the write only while the engine is not replaying produces, on the replay of its own history, a body that does not schedule the write that the history holds, and the executor ends the replay as failed with the reason of a non-deterministic body, which the comparison with the recorded result refuses.
	/// </summary>
	[Fact(Timeout = 60_000)]
	public async Task Replay_OfAnOrchestrationThatDecidesOnReplaying_IsRefused()
	{
		// Arrange
		await using RestConfOrchestrationHost host = await RestConfOrchestrationHost.StartAsync(TestContext.Current.CancellationToken);
		host.Device.Seed(PATH, OLD);
		RestConfOrchestrationRun run = await host.RunAsync(RestConfTestOrchestrationNames.APPLY_NONDETERMINISTIC, Apply(), TimeSpan.Zero, TestContext.Current.CancellationToken);

		// Act
		RestConfReplay replay = RestConfOrchestrationHost.Replay(RestConfTestOrchestrationNames.APPLY_NONDETERMINISTIC, run.History);

		// Assert
		Assert.Equal(["RestConf/Get", "RestConf/Put"], Scheduled(run));
		Assert.Equal(OrchestrationStatus.Failed, replay.Status);
		Assert.Contains("Non-Deterministic workflow detected", replay.Result, StringComparison.Ordinal);
		Assert.Contains("RestConf/Put", replay.Result, StringComparison.Ordinal);
		_ = Assert.Throws<Xunit.Sdk.EqualException>(() => AssertReplayTakesTheRecordedDecisions(run, RestConfTestOrchestrationNames.APPLY_NONDETERMINISTIC));
	}

	#endregion

	#region Failures

	/// <summary>
	/// Verifies, for every write that fails after it was sent, that the orchestration reads the code of the failure from its reason and decides from that code only: the code is the one of the shared failure cases and one of the codes that NetTiller defines, the orchestration
	/// sees the rollback token when the reason carries it, a retry policy built on <c>NetTillerFailure.IsNonRetriable</c> repeats exactly the codes that the cases say it may, the write is sent once because the orchestration never retries a write, and the replay takes the same decision.
	/// </summary>
	/// <param name="verb">The write.</param>
	/// <param name="status">The answer to the write, which names the exception that the client raises.</param>
	/// <param name="code">The code that the activity reports.</param>
	/// <param name="notRetriable">Whether a retry policy must not repeat the failure.</param>
	/// <param name="token">Whether the reason carries the rollback token.</param>
	[Theory(Timeout = 60_000)]
	[MemberData(nameof(WriteFailures))]
	public async Task Apply_WhenTheWriteFails_ReadsTheCodeOfTheFailureAndSendsTheWriteOnce(string verb, string status, string code, bool notRetriable, bool token)
	{
		// Arrange
		await using RestConfOrchestrationHost host = await RestConfOrchestrationHost.StartAsync(TestContext.Current.CancellationToken);
		host.Client.Handler = (call, _) => call.Verb == FakeRestConfClient.GET
			? Task.FromResult(new RestConfResponse { StatusCode = 200, Found = true, Payload = new RestConfPayload { Encoding = RestConfEncoding.Json, Content = OLD } })
			: Task.FromException<RestConfResponse>(RestConfParityCases.AfterWrite(status));

		// Act
		RestConfOrchestrationRun run = await host.RunAsync(RestConfTestOrchestrationNames.APPLY, Apply(verb), TimeSpan.Zero, TestContext.Current.CancellationToken);

		// Assert
		ApplyResult result = run.Result!;
		Assert.Equal("WriteFailed", result.Outcome);
		Assert.Equal(code, result.Code);
		Assert.True(DeviceErrorCodes.IsKnown(result.Code));
		Assert.Equal(!notRetriable, result.Retriable);
		Assert.Equal(token ? "Unknown" : "NotNeeded", result.Rollback);
		Assert.Equal(1, host.Client.Calls.Count(call => call.Verb == verb));
		Assert.Equal([FakeRestConfClient.GET, verb], Calls(host));
		AssertReplayTakesTheRecordedDecisions(run);
	}

	/// <summary>
	/// Verifies, for every failure of a read, that the orchestration reads the code from the reason, that the code is one that NetTiller defines, and that the client of the orchestration which retries repeats the read exactly when a policy built on <c>NetTillerFailure.IsNonRetriable</c>
	/// may repeat the code: once for a code that is not retriable and the whole policy of three attempts for any other, and that no write follows a failed read.
	/// </summary>
	/// <param name="kind">The kind of failure that the client raises.</param>
	/// <param name="code">The code that the activity reports.</param>
	[Theory(Timeout = 60_000)]
	[MemberData(nameof(ReadFailures))]
	public async Task Apply_WhenTheReadFails_RetriesOnlyWhatThePolicyMayRetry(string kind, string code)
	{
		// Arrange
		await using RestConfOrchestrationHost host = await RestConfOrchestrationHost.StartAsync(TestContext.Current.CancellationToken);
		host.Client.Handler = (_, _) => Task.FromException<RestConfResponse>(RestConfParityCases.Failure(kind));

		// Act
		RestConfOrchestrationRun run = await host.RunAsync(RestConfTestOrchestrationNames.APPLY, Apply(), TimeSpan.Zero, TestContext.Current.CancellationToken);

		// Assert
		ApplyResult result = run.Result!;
		bool retriable = !NetTillerFailure.IsNonRetriableCode(code);
		Assert.Equal("ReadFailed", result.Outcome);
		Assert.Equal(code, result.Code);
		Assert.True(DeviceErrorCodes.IsKnown(result.Code));
		Assert.Equal(retriable, result.Retriable);
		Assert.Equal(retriable ? 3 : 1, host.Client.Calls.Count);
		Assert.All(host.Client.Calls, static call => Assert.Equal(FakeRestConfClient.GET, call.Verb));
		AssertReplayTakesTheRecordedDecisions(run);
	}

	/// <summary>
	/// Verifies that a read which fails on a retriable code and then succeeds is repeated by the retrying client, that the orchestration goes on with the output of the repeat, and that the history holds the failed and the successful activity, so the replay takes the decisions
	/// from the stored outputs and the retry does not run again.
	/// </summary>
	[Fact(Timeout = 60_000)]
	public async Task Apply_WhenTheFirstReadIsRefusedAsBusy_RepeatsTheReadAndGoesOn()
	{
		// Arrange
		await using RestConfOrchestrationHost host = await RestConfOrchestrationHost.StartAsync(TestContext.Current.CancellationToken);
		host.Device.Seed(PATH, OLD);
		Func<FakeRestConfClient.Call, CancellationToken, Task<RestConfResponse>> device = host.Client.Handler;
		int reads = 0;
		host.Client.Handler = (call, token) => call.Verb == FakeRestConfClient.GET && Interlocked.Increment(ref reads) == 1
			? Task.FromException<RestConfResponse>(RestConfParityCases.Failure("busy"))
			: device(call, token);

		// Act
		RestConfOrchestrationRun run = await host.RunAsync(RestConfTestOrchestrationNames.APPLY, Apply(), TimeSpan.Zero, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal("Applied", run.Result!.Outcome);
		Assert.Equal([FakeRestConfClient.GET, FakeRestConfClient.GET, FakeRestConfClient.PUT, FakeRestConfClient.GET], Calls(host));
		Assert.Single(run.History.OfType<TaskFailedEvent>());
		AssertReplayTakesTheRecordedDecisions(run);
	}

	/// <summary>
	/// Verifies that the two codes that were appended to the closed set, <c>AuthorizationDenied</c> and <c>ProtocolError</c>, are parsed from the reason that the history records as the codes they are, are known to NetTiller and are not retriable, so an orchestration that branches on
	/// the code sees them and never takes them for an unknown failure.
	/// </summary>
	/// <param name="kind">The kind of failure that the client raises.</param>
	/// <param name="expected">The code.</param>
	[Theory(Timeout = 60_000)]
	[InlineData("forbidden", DeviceErrorCodes.AUTHORIZATION_DENIED)]
	[InlineData("protocol", DeviceErrorCodes.PROTOCOL_ERROR)]
	public async Task Apply_WhenTheDeviceDeniesOrAnswersOutOfProtocol_ParsesTheAppendedCodes(string kind, string expected)
	{
		// Arrange
		await using RestConfOrchestrationHost host = await RestConfOrchestrationHost.StartAsync(TestContext.Current.CancellationToken);
		host.Client.Handler = (_, _) => Task.FromException<RestConfResponse>(RestConfParityCases.Failure(kind));

		// Act
		RestConfOrchestrationRun run = await host.RunAsync(RestConfTestOrchestrationNames.APPLY, Apply(), TimeSpan.Zero, TestContext.Current.CancellationToken);

		// Assert
		TaskFailedEvent failed = Assert.Single(run.History.OfType<TaskFailedEvent>());
		Assert.True(NetTillerFailure.TryParseReason(failed.Reason, out string? parsed));
		Assert.Equal(expected, parsed);
		Assert.NotEqual(DeviceErrorCodes.UNKNOWN, parsed);
		Assert.True(DeviceErrorCodes.IsKnown(parsed));
		Assert.True(NetTillerFailure.IsNonRetriableCode(parsed));
		Assert.Equal(expected, run.Result!.Code);
		_ = Assert.Single(host.Client.Calls);
	}

	#endregion
}
