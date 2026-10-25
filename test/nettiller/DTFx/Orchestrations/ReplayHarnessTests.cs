// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DurableTask.Core.Command;
using DurableTask.Core.History;

using GoldBull.NetTiller.DTFx.Harness;

namespace GoldBull.NetTiller.DTFx.Orchestrations;

/// <summary>
/// Proves that the orchestration harness really replays histories and is sensitive to non-determinism, and records the
/// facts about the replay-related context members (<c>IsReplaying</c>, <c>NewGuid</c>, <c>CurrentUtcDateTime</c>) that the
/// orchestrations rely on.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ReplayHarnessTests
{
	private const string PROBE_NAME = "Test/ReplayProbe";
	private const string NONDETERMINISTIC_NAME = "Test/Nondeterministic";
	private const string VERSION = "V2";

	private static HarnessOptions ProbeOptions(params IReadOnlyList<Type> types) => new() { OrchestrationTypes = [.. types], ReplayAfterRun = false };

	/// <summary>
	/// Verifies that the context reports <c>IsReplaying</c> as false on a live pass and as true when the whole history is replayed, and that <c>NewGuid</c> and <c>CurrentUtcDateTime</c> are identical on replay.
	/// </summary>
	[Fact]
	public async Task Replay_ContextMembers_AreStableAndReportReplaying()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(ProbeOptions(typeof(ReplayProbeOrchestration)), TestContext.Current.CancellationToken);

		// Act
		HarnessRun<ProbeResult> live = await harness.RunAsync<ProbeResult>(PROBE_NAME, VERSION, new ProbeInput(), TestContext.Current.CancellationToken);
		OrchestrationCompleteOrchestratorAction? completion = NetTillerOrchestrationHarness.Replay(new ReplayProbeOrchestration(), await harness.GetHistoryAsync(live.Instance));
		ProbeResult replayed = new TypelessJsonDataConverter().Deserialize<ProbeResult>(completion!.Result);

		// Assert
		Assert.False(live.Result.ReplayingAtStart);
		Assert.False(live.Result.ReplayingAfterTimer);
		Assert.True(replayed.ReplayingAtStart);
		Assert.True(replayed.ReplayingAfterTimer);
		Assert.NotEqual(live.Result.FirstGuid, live.Result.SecondGuid);
		Assert.Equal(live.Result.FirstGuid, replayed.FirstGuid);
		Assert.Equal(live.Result.SecondGuid, replayed.SecondGuid);
		Assert.Equal(live.Result.Started, replayed.Started);
	}

	/// <summary>
	/// Verifies that a body that takes a different path on replay is detected: the harness must not pass a non-deterministic orchestration.
	/// </summary>
	[Fact]
	public async Task Replay_BodyThatChangesItsDecisionsOnReplay_IsDetected()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(ProbeOptions(typeof(NondeterministicProbeOrchestration)), TestContext.Current.CancellationToken);
		HarnessRun<ProbeResult> live = await harness.RunAsync<ProbeResult>(NONDETERMINISTIC_NAME, VERSION, new ProbeInput(), TestContext.Current.CancellationToken);
		IReadOnlyList<HistoryEvent> history = await harness.GetHistoryAsync(live.Instance);

		// Act
		OrchestrationCompleteOrchestratorAction? completion = null;
		Exception? failure = Record.Exception(() => completion = NetTillerOrchestrationHarness.Replay(new NondeterministicProbeOrchestration(), history));

		// Assert
		Assert.Equal(OrchestrationStatus.Completed, live.State.OrchestrationStatus);
		Assert.True(
			failure is NonDeterministicOrchestrationException || completion?.OrchestrationStatus == OrchestrationStatus.Failed,
			$"The replay of a non-deterministic body must fail, but it ended with '{completion?.OrchestrationStatus}' and {failure?.GetType().Name ?? "no exception"}.");
	}

	/// <summary>
	/// Verifies that the harness's own replay check (enabled by default) fails a run of a non-deterministic orchestration, so a regression in an orchestration cannot slip through the orchestration tests.
	/// </summary>
	[Fact]
	public async Task RunAsync_WithReplayEnabled_FailsForANonDeterministicBody()
	{
		// Arrange
		HarnessOptions options = new() { OrchestrationTypes = [typeof(NondeterministicProbeOrchestration)] };
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(options, TestContext.Current.CancellationToken);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => harness.RunAsync<ProbeResult>(NONDETERMINISTIC_NAME, VERSION, new ProbeInput(), TestContext.Current.CancellationToken));

		// Assert
		Assert.NotNull(failure);
	}

	/// <summary>
	/// The input of the probe orchestrations.
	/// </summary>
	private sealed record ProbeInput : BaseInput;

	/// <summary>
	/// The result of the probe orchestrations.
	/// </summary>
	private sealed record ProbeResult(bool ReplayingAtStart, bool ReplayingAfterTimer, Guid FirstGuid, Guid SecondGuid, DateTime Started) : BaseResult;

	/// <summary>
	/// Reports what the context says at two points, plus the values that must be replay-stable.
	/// </summary>
	[Orchestration(Name = PROBE_NAME, Version = VERSION)]
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "This class is instantiated via reflection by the DTFx runtime, so it is not actually unused.")]
	private sealed class ReplayProbeOrchestration : OrchestrationBase<ProbeInput, ProbeResult>
	{
		protected override async Task<ProbeResult> ExecuteAsync(EOrchestrationContext context, ProbeInput input)
		{
			bool atStart = context.IsReplaying;
			Guid first = context.NewGuid();
			Guid second = context.NewGuid();
			DateTime started = context.CurrentUtcDateTime;
			await context.CreateTimer(context.CurrentUtcDateTime.AddMilliseconds(20), true).ConfigureAwait(true);
			return new ProbeResult(atStart, context.IsReplaying, first, second, started);
		}
	}

	/// <summary>
	/// Deliberately non-deterministic: it waits on a timer the first time it runs and calls an activity the second time.
	/// </summary>
	[Orchestration(Name = NONDETERMINISTIC_NAME, Version = VERSION)]
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "This class is instantiated via reflection by the DTFx runtime, so it is not actually unused.")]
	private sealed class NondeterministicProbeOrchestration : OrchestrationBase<ProbeInput, ProbeResult>
	{
		private static readonly ConcurrentDictionary<string, int> _executions = new();

		protected override async Task<ProbeResult> ExecuteAsync(EOrchestrationContext context, ProbeInput input)
		{
			int execution = _executions.AddOrUpdate(context.OrchestrationInstance.InstanceId, 1, static (_, count) => count + 1);
			if (execution == 1)
			{
				await context.CreateTimer(context.CurrentUtcDateTime.AddMilliseconds(20), true).ConfigureAwait(true);
			}
			else
			{
				_ = await context.CreateClient<INetTillerConfigActivities>().GetConfigV2Async(new DeviceGetConfigRequestV2(new DeviceConnectionOverrideV2("r1"))).ConfigureAwait(true);
			}

			return new ProbeResult(false, false, Guid.Empty, Guid.Empty, context.CurrentUtcDateTime);
		}
	}
}
