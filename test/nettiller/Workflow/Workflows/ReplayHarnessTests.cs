// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Workflow.Harness;

namespace GoldBull.NetTiller.Workflow.Workflows;

/// <summary>
/// Proves that the harness is sensitive to non-determinism, the same guarantee the <c>ReplayHarnessTests</c> of the Durable Task layer proved
/// against a real Durable Task engine's offline replay.
/// </summary>
/// <remarks>
/// <para>
/// The Durable Task layer needed two things this file no longer does. First, a separate "replay this finished history offline" step
/// (<c>NetTillerOrchestrationHarness.Replay</c>) to compare a live run against: <see cref="NetTillerWorkflowHarness"/>
/// has no equivalent method because it needs none — every turn beyond the first already replays the instance's
/// entire past history from scratch through a fresh <see cref="WorkflowReplayExecutor"/>
/// (<see cref="NetTillerWorkflowHarness"/>'s own remarks explain why), so a body that decided differently on a later
/// turn than an earlier one is caught the moment it happens, not in a second pass afterward. Second, a way to
/// observe <c>IsReplaying</c>/<c>NewGuid</c>/<c>CurrentUtcDateTime</c> from a single "live" vantage point distinct
/// from "replayed": in this harness a workflow body is re-invoked from the top on every turn of its own execution,
/// so by the time it returns a result, that very return statement was itself reached while replaying every turn
/// before the last — there is no "live, never replayed" observation to make separately from a "replayed" one, and
/// no call this file's tests could make would tell them apart. What still matters — that <c>NewGuid</c> and
/// <c>CurrentUtcDateTime</c> are genuinely stable across that repeated replay — is exactly what makes every other
/// NetTiller workflow test in this project pass at all (a fleet workflow's per-device sub-workflow ids, an unstable
/// backoff schedule, would each show up as spurious failures elsewhere); it is not re-proven narrowly here.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ReplayHarnessTests
{
	private const string NONDETERMINISTIC_NAME = "Test/Nondeterministic";
	private const string VERSION = "V2";

	/// <summary>
	/// Verifies that a body that takes a different path on its second turn than its first is detected: the harness's
	/// every-turn replay must fail the workflow rather than let the divergence slip through silently.
	/// </summary>
	[Fact]
	public async Task RunAsync_BodyThatChangesItsDecisionAcrossTurns_FailsAsNonDeterministic()
	{
		// Arrange
		HarnessOptions options = new() { WorkflowTypes = [typeof(NondeterministicProbeWorkflow)] };
		NetTillerWorkflowHarness harness = NetTillerWorkflowHarness.Start(options);
		harness.Fleet.Device("r1");

		// Act
		HarnessRun<ProbeResultV2> run = await harness.RunAsync<ProbeResultV2>(NONDETERMINISTIC_NAME, VERSION, new ProbeInputV2(), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(WorkflowStatus.Failed, run.Status);
	}

	/// <summary>
	/// The input of the probe workflow.
	/// </summary>
	private sealed record ProbeInputV2 : BaseInput;

	/// <summary>
	/// The result of the probe workflow (unreached by the non-deterministic path — the run always fails first).
	/// </summary>
	private sealed record ProbeResultV2 : BaseResult;

	/// <summary>
	/// Deliberately non-deterministic: it waits on a durable timer the first time its body runs (turn 1) and calls a
	/// step instead the second time (turn 2's full replay of the same body) — the divergence
	/// <see cref="ReplayWorkflowRunContext.HandleTimerCreatedEvent"/> is built to catch.
	/// </summary>
	/// <remarks>
	/// An instance field, not the static/<see cref="System.Collections.Concurrent.ConcurrentDictionary{TKey,TValue}"/>
	/// the equivalent of the Durable Task layer needed: <see cref="NetTillerWorkflowHarness"/> constructs one <see cref="WorkflowDefinition"/>
	/// instance per execution generation and reuses it for every turn of that generation, so an instance field
	/// already survives exactly as long as its static dictionary (keyed by instance id) did, with none of its
	/// cross-instance leakage risk.
	/// </remarks>
	[Workflow(Name = NONDETERMINISTIC_NAME, Version = VERSION)]
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "This class is instantiated via reflection by the workflow engine, so it is not actually unused.")]
	private sealed class NondeterministicProbeWorkflow : WorkflowBase<ProbeInputV2, ProbeResultV2>
	{
		private int _invocations;

		protected override async Task<ProbeResultV2> ExecuteAsync(WorkflowRunContext context, ProbeInputV2 input)
		{
			if (++_invocations == 1)
			{
				await context.CreateTimer(context.CurrentUtcDateTime.AddMilliseconds(20), true).ConfigureAwait(true);
			}
			else
			{
				_ = await context.CreateClient<INetTillerConfigSteps>().GetConfigV2Async(new DeviceGetConfigRequestV2(new DeviceConnectionOverrideV2("r1"))).ConfigureAwait(true);
			}

			return new ProbeResultV2();
		}
	}
}
