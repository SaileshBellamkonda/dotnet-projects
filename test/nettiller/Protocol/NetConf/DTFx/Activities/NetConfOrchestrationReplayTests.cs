// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DurableTask.Core.Command;
using DurableTask.Core.History;

namespace GoldBull.NetTiller.Protocol.NetConf.DTFx.Activities;

/// <summary>
/// A recorded history of the orchestration gives the same decisions again, whatever the clock says, and the codes of its failures are known ones.
/// </summary>
public sealed class NetConfOrchestrationReplayTests
{
	private static string? RecordedResult(NetConfOrchestrationRun run) => run.History.OfType<ExecutionCompletedEvent>().Single().Result;

	/// <summary>The history of a confirmed apply is replayed with a moved clock: the same completion, and no activity that the history does not hold.</summary>
	/// <param name="days">How far the clock is moved.</param>
	[Theory(Timeout = 90_000)]
	[InlineData(0)]
	[InlineData(-30)]
	[InlineData(30)]
	public async Task Replay_WithAChangedClock_TakesTheSameDecisions(int days)
	{
		await using NetConfOrchestrationHost host = await NetConfOrchestrationHost.StartAsync(TestContext.Current.CancellationToken);
		host.Client.Answer = NetConfOrchestrationTests.Device();
		NetConfOrchestrationRun run = await host.RunAsync(NetConfOrchestrationTests.Apply, TimeSpan.FromDays(days), TestContext.Current.CancellationToken);
		int calls = host.Client.Calls.Count;

		NetConfReplay replay = NetConfOrchestrationHost.Replay(run.History);

		Assert.Equal(days, Math.Round((run.History[0].Timestamp - DateTime.UtcNow).TotalDays));
		Assert.Equal((OrchestrationStatus.Completed, RecordedResult(run)), (replay.Status, replay.Result));
		Assert.Empty(replay.NewActions);
		Assert.Equal(calls, host.Client.Calls.Count);
	}

	/// <summary>A history that ends with the applied change schedules the read-back next, and no second apply.</summary>
	[Fact(Timeout = 90_000)]
	public async Task Replay_OfAHistoryThatHoldsTheApply_SchedulesTheReadBack()
	{
		await using NetConfOrchestrationHost host = await NetConfOrchestrationHost.StartAsync(TestContext.Current.CancellationToken);
		host.Client.Answer = NetConfOrchestrationTests.Device();
		NetConfOrchestrationRun run = await host.RunAsync(NetConfOrchestrationTests.Apply, TimeSpan.Zero, TestContext.Current.CancellationToken);
		int apply = run.History.OfType<TaskScheduledEvent>().First().EventId;
		int cut = run.History.ToList().FindIndex(candidate => candidate is TaskCompletedEvent completed && completed.TaskScheduledId == apply);

		NetConfReplay replay = NetConfOrchestrationHost.Replay([.. run.History.Take(cut + 1)]);

		ScheduleTaskOrchestratorAction missing = Assert.IsType<ScheduleTaskOrchestratorAction>(Assert.Single(replay.NewActions));
		Assert.Equal("NetConf/GetConfig", missing.Name);
		Assert.Null(replay.Status);
	}

	/// <summary>A denied account and an answer out of protocol are read as their own codes, never as unknown.</summary>
	/// <param name="denied">Whether the account is denied.</param>
	/// <param name="expected">The code.</param>
	[Theory(Timeout = 90_000)]
	[InlineData(true, DeviceErrorCodes.AUTHORIZATION_DENIED)]
	[InlineData(false, DeviceErrorCodes.PROTOCOL_ERROR)]
	public async Task Apply_WhenTheDeviceDeniesOrAnswersOutOfProtocol_ParsesTheCode(bool denied, string expected)
	{
		await using NetConfOrchestrationHost host = await NetConfOrchestrationHost.StartAsync(TestContext.Current.CancellationToken);
		Exception failure = denied ? new DeviceAuthorizationException("refused") : new DeviceProtocolException("refused");
		host.Client.Answer = NetConfOrchestrationTests.Device(failing: "apply-confirmed", failure: failure);

		NetConfOrchestrationRun run = await host.RunAsync(NetConfOrchestrationTests.Apply, TimeSpan.Zero, TestContext.Current.CancellationToken);

		TaskFailedEvent failed = Assert.Single(run.History.OfType<TaskFailedEvent>());
		Assert.True(NetTillerFailure.TryParseReason(failed.Reason, out string? parsed));
		Assert.Equal((expected, expected), (parsed, run.Result!.Code));
		Assert.True(DeviceErrorCodes.IsKnown(parsed));
		NetConfReplay replay = NetConfOrchestrationHost.Replay(run.History);
		Assert.Equal((OrchestrationStatus.Completed, RecordedResult(run)), (replay.Status, replay.Result));
	}
}
