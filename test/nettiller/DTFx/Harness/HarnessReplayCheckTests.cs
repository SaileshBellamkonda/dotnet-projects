// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DurableTask.Core.Command;
using DurableTask.Core.History;

namespace GoldBull.NetTiller.DTFx.Harness;

/// <summary>
/// Proves that the replay check of <see cref="NetTillerOrchestrationHarness"/> covers every kind of final execution, not only the ones that completed: an execution that failed or
/// continued as new must replay to the same status and the same result, or the run fails, and an execution that was terminated from outside passes. Each probe orchestration is
/// deliberately non-deterministic (a per-instance counter that only differs on replay) or deliberately deterministic, so the tests say what the check must catch and what it must let through.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HarnessReplayCheckTests
{
	private const string VERSION = "V2";
	private const string FAIL_CHANGING_NAME = "Test/ReplayCheck/FailChangingMessage";
	private const string FAIL_STABLE_NAME = "Test/ReplayCheck/FailStableMessage";
	private const string FAIL_THEN_COMPLETE_NAME = "Test/ReplayCheck/FailLiveCompleteOnReplay";
	private const string CAN_CHANGING_NAME = "Test/ReplayCheck/ContinueChangingInput";
	private const string CAN_STABLE_NAME = "Test/ReplayCheck/ContinueStableInput";
	private const string WAIT_NAME = "Test/ReplayCheck/WaitForever";

	private static async Task<NetTillerOrchestrationHarness> StartAsync(Type type) => await NetTillerOrchestrationHarness.StartAsync(new HarnessOptions { OrchestrationTypes = [type], RunTimeout = TimeSpan.FromSeconds(30) }, TestContext.Current.CancellationToken);

	#region Failed executions

	/// <summary>
	/// Verifies that a failed execution whose failure message differs on replay is detected: the bug this guards against compared results only for completed executions, so a body
	/// that took another decision on the failing path passed.
	/// </summary>
	[Fact]
	public async Task RunAsync_FailedExecutionWhoseMessageChangesOnReplay_IsDetected()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await StartAsync(typeof(FailChangingMessageOrchestration));

		// Act
		InvalidOperationException failure = await Assert.ThrowsAsync<InvalidOperationException>(
			() => harness.RunAsync<ProbeResult>(FAIL_CHANGING_NAME, VERSION, new ProbeInput(), TestContext.Current.CancellationToken));

		// Assert
		Assert.Contains("different result than the live run", failure.Message, StringComparison.Ordinal);
		Assert.Contains("Failed", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an execution that failed on the live run but completes on replay is detected by its status, even though no result is compared for a failed execution.
	/// </summary>
	[Fact]
	public async Task RunAsync_ExecutionThatFailedLiveButCompletesOnReplay_IsDetected()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await StartAsync(typeof(FailLiveCompleteOnReplayOrchestration));

		// Act
		InvalidOperationException failure = await Assert.ThrowsAsync<InvalidOperationException>(
			() => harness.RunAsync<ProbeResult>(FAIL_THEN_COMPLETE_NAME, VERSION, new ProbeInput(), TestContext.Current.CancellationToken));

		// Assert
		Assert.Contains("ended as Completed, but the live run ended as Failed", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a failure that is the same on every replay passes the check: the check must not reject a deterministic failing path (its serialized exception carries a stack
	/// trace that differs between the live and the replay path, which is why only the message is compared).
	/// </summary>
	[Fact]
	public async Task RunAsync_FailedExecutionThatReplaysIdentically_PassesTheReplayCheck()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await StartAsync(typeof(FailStableMessageOrchestration));

		// Act
		HarnessRun<ProbeResult> run = await harness.RunAsync<ProbeResult>(FAIL_STABLE_NAME, VERSION, new ProbeInput(), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(OrchestrationStatus.Failed, run.State.OrchestrationStatus);
		Assert.Contains("the device list is empty", run.State.Output, StringComparison.Ordinal);
	}

	#endregion

	#region Continue as new

	/// <summary>
	/// Verifies that an execution that continued as new with an input that differs on replay is detected: what is carried into the next execution is the result of the execution
	/// that continued, and the check did not compare it.
	/// </summary>
	[Fact]
	public async Task RunAsync_ExecutionThatContinuesAsNewWithAnInputThatChangesOnReplay_IsDetected()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await StartAsync(typeof(ContinueChangingInputOrchestration));

		// Act
		InvalidOperationException failure = await Assert.ThrowsAsync<InvalidOperationException>(
			() => harness.RunAsync<ProbeResult>(CAN_CHANGING_NAME, VERSION, new ContinueInput(), TestContext.Current.CancellationToken));

		// Assert
		Assert.Contains("different result than the live run", failure.Message, StringComparison.Ordinal);
		Assert.Contains("ContinuedAsNew", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a chain that continues as new with the same input on every replay passes the check, and that the chain really has two executions.
	/// </summary>
	[Fact]
	public async Task RunAsync_ContinueAsNewChainThatReplaysIdentically_PassesTheReplayCheck()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await StartAsync(typeof(ContinueStableInputOrchestration));

		// Act
		HarnessRun<ProbeResult> run = await harness.RunAsync<ProbeResult>(CAN_STABLE_NAME, VERSION, new ContinueInput(), TestContext.Current.CancellationToken);
		IReadOnlyList<OrchestrationState> executions = await harness.GetExecutionsAsync(run.Instance.InstanceId);

		// Assert
		Assert.Equal([OrchestrationStatus.ContinuedAsNew, OrchestrationStatus.Completed], executions.Select(static state => state.OrchestrationStatus));
		Assert.Equal("round 1", run.Result.Text);
	}

	#endregion

	#region Terminated executions

	/// <summary>
	/// Verifies that an execution that was terminated from outside passes the replay check. Nothing else under test terminates an orchestration, so this pins the harness's handling of
	/// the one final status that the body does not decide: the run ends as <see cref="OrchestrationStatus.Terminated"/> without a result, and its replay is accepted.
	/// </summary>
	[Fact]
	public async Task RunAsync_ExecutionTerminatedFromOutside_PassesTheReplayCheck()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await StartAsync(typeof(WaitForeverOrchestration));

		// Act
		HarnessRun<ProbeResult> run = await harness.TerminateAsync<ProbeResult>(WAIT_NAME, VERSION, new ProbeInput(), "stopped by the test", TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(OrchestrationStatus.Terminated, run.State.OrchestrationStatus);
		Assert.Null(run.Output);
	}

	/// <summary>
	/// Verifies what the harness relies on when it replays a terminated execution: the replay of its history does produce a completion (the engine's executor completes the replayed
	/// execution with the status the history recorded), so the check that a replay must complete holds for a termination too and needs no exception for it.
	/// </summary>
	[Fact]
	public async Task Replay_HistoryOfATerminatedExecution_CompletesAsTerminated()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(new HarnessOptions { OrchestrationTypes = [typeof(WaitForeverOrchestration)], RunTimeout = TimeSpan.FromSeconds(30), ReplayAfterRun = false }, TestContext.Current.CancellationToken);
		HarnessRun<ProbeResult> run = await harness.TerminateAsync<ProbeResult>(WAIT_NAME, VERSION, new ProbeInput(), "stopped by the test", TestContext.Current.CancellationToken);
		IReadOnlyList<HistoryEvent> history = await harness.GetHistoryAsync(run.Instance);

		// Act
		OrchestrationCompleteOrchestratorAction? completion = NetTillerOrchestrationHarness.Replay(new WaitForeverOrchestration(), history);

		// Assert
		Assert.Equal(OrchestrationStatus.Terminated, run.State.OrchestrationStatus);
		Assert.NotNull(completion);
		Assert.Equal(OrchestrationStatus.Terminated, completion.OrchestrationStatus);
	}

	#endregion

	private sealed record ProbeInput : BaseInput;

	private sealed record ContinueInput : BaseInput
	{
		public int Round { get; init; }

		public string? Token { get; init; }
	}

	private sealed record ProbeResult(string Text) : BaseResult;

	/// <summary>Fails with a message that carries how often the body has started for the instance, so live and replay disagree.</summary>
	[Orchestration(Name = FAIL_CHANGING_NAME, Version = VERSION)]
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "This class is instantiated via reflection by the DTFx runtime, so it is not actually unused.")]
	private sealed class FailChangingMessageOrchestration : OrchestrationBase<ProbeInput, ProbeResult>
	{
		private static readonly ConcurrentDictionary<string, int> _starts = new();

		protected override Task<ProbeResult> ExecuteAsync(EOrchestrationContext context, ProbeInput input)
		{
			int start = _starts.AddOrUpdate(context.OrchestrationInstance.InstanceId, 1, static (_, count) => count + 1);
			throw new InvalidOperationException($"failed on start {start}");
		}
	}

	/// <summary>Fails with the same message every time.</summary>
	[Orchestration(Name = FAIL_STABLE_NAME, Version = VERSION)]
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "This class is instantiated via reflection by the DTFx runtime, so it is not actually unused.")]
	private sealed class FailStableMessageOrchestration : OrchestrationBase<ProbeInput, ProbeResult>
	{
		protected override Task<ProbeResult> ExecuteAsync(EOrchestrationContext context, ProbeInput input)
			=> throw new InvalidOperationException("the device list is empty");
	}

	/// <summary>Fails on its first start and completes on every later one, so the replay of the failed execution completes.</summary>
	[Orchestration(Name = FAIL_THEN_COMPLETE_NAME, Version = VERSION)]
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "This class is instantiated via reflection by the DTFx runtime, so it is not actually unused.")]
	private sealed class FailLiveCompleteOnReplayOrchestration : OrchestrationBase<ProbeInput, ProbeResult>
	{
		private static readonly ConcurrentDictionary<string, int> _starts = new();

		protected override Task<ProbeResult> ExecuteAsync(EOrchestrationContext context, ProbeInput input)
		{
			int start = _starts.AddOrUpdate(context.OrchestrationInstance.InstanceId, 1, static (_, count) => count + 1);
			return start == 1 ? throw new InvalidOperationException("failed on the first start") : Task.FromResult(new ProbeResult("completed on replay"));
		}
	}

	/// <summary>Continues as new once, with an input that carries how often the body has started for the instance, so live and replay disagree.</summary>
	[Orchestration(Name = CAN_CHANGING_NAME, Version = VERSION)]
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "This class is instantiated via reflection by the DTFx runtime, so it is not actually unused.")]
	private sealed class ContinueChangingInputOrchestration : OrchestrationBase<ContinueInput, ProbeResult>
	{
		private static readonly ConcurrentDictionary<string, int> _starts = new();

		protected override Task<ProbeResult> ExecuteAsync(EOrchestrationContext context, ContinueInput input)
		{
			int start = _starts.AddOrUpdate(context.OrchestrationInstance.InstanceId, 1, static (_, count) => count + 1);
			if (input.Round == 0)
			{
				context.ContinueAsNew(input with { Round = 1, Token = $"start {start}" });
			}

			return Task.FromResult(new ProbeResult($"round {input.Round}"));
		}
	}

	/// <summary>Waits on a timer that is a day away, so it is still running when it is terminated.</summary>
	[Orchestration(Name = WAIT_NAME, Version = VERSION)]
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "This class is instantiated via reflection by the DTFx runtime, so it is not actually unused.")]
	private sealed class WaitForeverOrchestration : OrchestrationBase<ProbeInput, ProbeResult>
	{
		protected override async Task<ProbeResult> ExecuteAsync(EOrchestrationContext context, ProbeInput input)
		{
			await context.CreateTimer(context.CurrentUtcDateTime.AddDays(1), true).ConfigureAwait(true);
			return new ProbeResult("woke up");
		}
	}

	/// <summary>Continues as new once, with the same input every time.</summary>
	[Orchestration(Name = CAN_STABLE_NAME, Version = VERSION)]
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "This class is instantiated via reflection by the DTFx runtime, so it is not actually unused.")]
	private sealed class ContinueStableInputOrchestration : OrchestrationBase<ContinueInput, ProbeResult>
	{
		protected override Task<ProbeResult> ExecuteAsync(EOrchestrationContext context, ContinueInput input)
		{
			if (input.Round == 0)
			{
				context.ContinueAsNew(input with { Round = 1, Token = "round 1" });
			}

			return Task.FromResult(new ProbeResult($"round {input.Round}"));
		}
	}
}
