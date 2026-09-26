// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Planning;

/// <summary>
/// Builds and merges the bounded summary that a fleet orchestration carries through <c>ContinueAsNew</c>.
/// </summary>
/// <remarks>
/// <para>
/// A summary holds one small entry per processed device, in input order, plus counts. Because the input list is capped at
/// <see cref="NetTillerWorkflowConstants.MAX_FLEET_TARGETS"/> and each device is processed once, the summary can never grow
/// beyond that many entries, however many times the orchestration continues as new. All methods are pure and return a new
/// summary.
/// </para>
/// </remarks>
internal static class FleetSummary
{
	/// <summary>The longest abort reason that is kept, in characters.</summary>
	internal const int MAX_REASON_LENGTH = 512;

	/// <summary>
	/// Starts a summary, or resumes the one carried over from a previous execution.
	/// </summary>
	/// <param name="total">The number of devices in the input list.</param>
	/// <param name="carried">The carried-over summary, or <see langword="null"/> on the first execution.</param>
	/// <returns>The summary to continue from.</returns>
	/// <exception cref="InvalidOperationException">The carried summary describes a different number of devices.</exception>
	public static FleetSummaryV2 Start(int total, FleetSummaryV2? carried)
	{
		if (carried is null)
		{
			return new FleetSummaryV2(total, []);
		}

		if (carried.Total != total || carried.Devices.Count > total)
		{
			throw new InvalidOperationException("The carried-over progress does not match the target list.");
		}

		return carried;
	}

	/// <summary>
	/// Adds the entries of a completed wave.
	/// </summary>
	/// <param name="summary">The summary so far.</param>
	/// <param name="entries">The entries of the wave, in input order.</param>
	/// <param name="regularWave"><see langword="true"/> when the wave was not a canary wave, so the wave counter advances.</param>
	/// <returns>The merged summary with updated counts.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="summary"/> or <paramref name="entries"/> is <see langword="null"/>.</exception>
	public static FleetSummaryV2 Append(FleetSummaryV2 summary, IReadOnlyList<FleetDeviceEntryV2> entries, bool regularWave)
	{
		ArgumentNullException.ThrowIfNull(summary);
		ArgumentNullException.ThrowIfNull(entries);

		List<FleetDeviceEntryV2> devices = [.. summary.Devices, .. entries];
		int failed = devices.Count(static entry => entry.Failed);
		return summary with
		{
			Devices = devices,
			Failed = failed,
			Succeeded = devices.Count - failed,
			WavesCompleted = summary.WavesCompleted + (regularWave ? 1 : 0),
		};
	}

	/// <summary>
	/// Marks the run as stopped early.
	/// </summary>
	/// <param name="summary">The summary so far.</param>
	/// <param name="reason">Why the run stopped.</param>
	/// <returns>The summary with <see cref="FleetSummaryV2.Aborted"/> set and the unattempted devices counted.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="summary"/> is <see langword="null"/>.</exception>
	public static FleetSummaryV2 Abort(FleetSummaryV2 summary, string? reason)
	{
		ArgumentNullException.ThrowIfNull(summary);
		string? bounded = reason is { Length: > MAX_REASON_LENGTH } ? reason[..MAX_REASON_LENGTH] : reason;
		return summary with { Aborted = true, AbortReason = bounded, NotAttempted = summary.Total - summary.Devices.Count };
	}

	/// <summary>
	/// Finishes a run that processed every device it was going to.
	/// </summary>
	/// <param name="summary">The summary so far.</param>
	/// <returns>The summary with <see cref="FleetSummaryV2.NotAttempted"/> set.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="summary"/> is <see langword="null"/>.</exception>
	public static FleetSummaryV2 Complete(FleetSummaryV2 summary)
	{
		ArgumentNullException.ThrowIfNull(summary);
		return summary with { NotAttempted = summary.Total - summary.Devices.Count };
	}
}
