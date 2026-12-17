// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DurableTask.Core.Exceptions;

using GoldBull.NetTiller.DTFx.Planning;

namespace GoldBull.NetTiller.DTFx.Orchestrations;

/// <summary>
/// Carries the numbers that drive a fleet loop.
/// </summary>
/// <param name="Targets">The input target list, in rollout order.</param>
/// <param name="Progress">The progress carried over from a previous execution, or <see langword="null"/>.</param>
/// <param name="WaveSize">The number of devices in a regular wave.</param>
/// <param name="CanaryCount">The number of leading devices processed one at a time.</param>
/// <param name="Pause">The wait before each regular wave after the first.</param>
/// <param name="Budget">The failure budget checked after every wave.</param>
/// <param name="ContinueAsNewEvery">The number of devices processed before the orchestration continues as new.</param>
internal readonly record struct FleetRunPlan(
	IReadOnlyList<DeviceTargetV2> Targets,
	FleetSummaryV2? Progress,
	int WaveSize,
	int CanaryCount,
	TimeSpan Pause,
	FailureBudget Budget,
	int ContinueAsNewEvery);

/// <summary>
/// Reports how a fleet loop ended.
/// </summary>
/// <param name="Summary">The summary so far (complete unless <paramref name="Continued"/>).</param>
/// <param name="Continued"><see langword="true"/> when the orchestration continued as new and must return at once.</param>
/// <param name="CanaryHalted"><see langword="true"/> when a canary device failed and the rollout stopped.</param>
internal readonly record struct FleetRunOutcome(FleetSummaryV2 Summary, bool Continued, bool CanaryHalted);

/// <summary>
/// Runs the wave loop shared by the fleet orchestrations: canary devices one by one, then waves with a pause between
/// them, a failure budget after every wave, and <c>ContinueAsNew</c> to keep the history bounded.
/// </summary>
/// <remarks>
/// <para>
/// All decisions come from the pure planners (<see cref="FleetWavePlanner"/>, <see cref="FailureBudget"/>,
/// <see cref="FleetSummary"/>); this class only schedules and awaits. The per-device work is a delegate that starts a
/// child orchestration and always returns an entry, so a failed device never faults the fleet.
/// </para>
/// </remarks>
internal static class FleetExecutor
{
	/// <summary>
	/// Runs the loop.
	/// </summary>
	/// <param name="context">The orchestration context.</param>
	/// <param name="plan">The numbers that drive the loop.</param>
	/// <param name="runDevice">Starts the work for the device at a given index of the target list and returns its entry; must not throw for a device failure.</param>
	/// <param name="continuation">Builds the input of the next execution from the summary so far.</param>
	/// <returns>How the loop ended.</returns>
	public static async Task<FleetRunOutcome> RunAsync(
		EOrchestrationContext context,
		FleetRunPlan plan,
		Func<int, Task<FleetDeviceEntryV2>> runDevice,
		Func<FleetSummaryV2, object> continuation)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(runDevice);
		ArgumentNullException.ThrowIfNull(continuation);

		int total = plan.Targets.Count;
		FleetSummaryV2 summary = FleetSummary.Start(total, plan.Progress);
		int processedHere = 0;

		while (FleetWavePlanner.NextWave(total, summary.Devices.Count, plan.CanaryCount, plan.WaveSize) is { } wave)
		{
			if (processedHere >= plan.ContinueAsNewEvery)
			{
				context.ContinueAsNew(continuation(summary));
				return new FleetRunOutcome(summary, Continued: true, CanaryHalted: false);
			}

			if (plan.Pause > TimeSpan.Zero && FleetWavePlanner.ShouldPauseBefore(wave))
			{
				await context.CreateTimer(context.CurrentUtcDateTime + plan.Pause, true).ConfigureAwait(true);
			}

			FleetDeviceEntryV2[] entries = await Task.WhenAll(Enumerable.Range(wave.Start, wave.Count).Select(runDevice)).ConfigureAwait(true);
			summary = FleetSummary.Append(summary, entries, regularWave: !wave.IsCanary);
			processedHere += wave.Count;

			if (wave.IsCanary && entries[0].Failed)
			{
				string reason = string.Create(CultureInfo.InvariantCulture, $"Canary device '{entries[0].Name}' failed with {entries[0].ErrorCode ?? entries[0].Outcome}.");
				return new FleetRunOutcome(FleetSummary.Abort(summary, reason), Continued: false, CanaryHalted: true);
			}

			if (plan.Budget.IsExceeded(total, summary.Failed))
			{
				return new FleetRunOutcome(FleetSummary.Abort(summary, plan.Budget.Describe(total, summary.Failed)), Continued: false, CanaryHalted: false);
			}
		}

		return new FleetRunOutcome(FleetSummary.Complete(summary), Continued: false, CanaryHalted: false);
	}

	/// <summary>
	/// Builds the entry for a device whose child orchestration faulted.
	/// </summary>
	/// <param name="name">The device name.</param>
	/// <param name="outcome">The outcome name to record, for example <c>Failed</c>.</param>
	/// <param name="exception">The child failure.</param>
	/// <returns>
	/// A failed entry carrying the failure's error code, marked <see cref="FleetDeviceEntryV2.Uncertain"/> when the code is <see cref="DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN"/> or the reason
	/// says the device may hold part of the change.
	/// </returns>
	public static FleetDeviceEntryV2 FailedEntry(string name, string outcome, SubOrchestrationFailedException exception)
	{
		ArgumentNullException.ThrowIfNull(exception);
		string code = NetTillerOrchestrationSupport.CodeOf(exception);
		return new FleetDeviceEntryV2(name, outcome, Failed: true)
		{
			ErrorCode = code,
			Uncertain = code == DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN || NetTillerFailure.IsPartiallyApplied(exception),
		};
	}
}
