// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Options of a <see cref="FleetRunner"/> run.
/// </summary>
/// <remarks>
/// <para>
/// The record is immutable; derive a variation with a <see langword="with"/> expression. The options bound the run, not a device: how many sessions one device accepts at the same time is still
/// <see cref="NetTillerOptions.MaxConcurrentSessionsPerDevice"/>, and a target that finds the slots of its device taken waits for them (up to <see cref="NetTillerOptions.SessionAcquireTimeout"/>) while it holds one of the
/// <see cref="MaxDegreeOfParallelism"/> places of the run. The options carry no setting of the session pool: a run never pools its sessions (see <see cref="FleetRunner"/>).
/// </para>
/// </remarks>
public sealed record FleetOptions
{
	/// <summary>The longest <see cref="PerTargetTimeout"/>: what the timers of the platform can count.</summary>
	private static readonly TimeSpan _maxTimeout = TimeSpan.FromMilliseconds(int.MaxValue);

	/// <summary>Gets the most targets that are in flight at the same time.</summary>
	/// <value>At least 1. Defaults to 16.</value>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the value is less than 1.</exception>
	public int MaxDegreeOfParallelism
	{
		get;
		init
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(MaxDegreeOfParallelism));
			field = value;
		}
	} = 16;

	/// <summary>Gets the longest a single target may take.</summary>
	/// <value>A positive <see cref="TimeSpan"/> of at most <c>int.MaxValue</c> milliseconds, or <see langword="null"/> for
	/// no limit, which is the default. The time counts from the start of the call for the target, so it includes waiting
	/// for the slot of the device, connecting and the operation. When it runs out the call is cancelled, and the target
	/// gets <see cref="FleetOutcome.TimedOut"/> when the call has ended: the session is closed and the slot released first,
	/// which takes at most <see cref="NetTillerOptions.SessionCloseTimeout"/> more.</value>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the value is zero or negative, or longer than <c>int.MaxValue</c> milliseconds.</exception>
	public TimeSpan? PerTargetTimeout
	{
		get;
		init
		{
			if (value is { } timeout)
			{
				ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(timeout, TimeSpan.Zero, nameof(PerTargetTimeout));
				ArgumentOutOfRangeException.ThrowIfGreaterThan(timeout, _maxTimeout, nameof(PerTargetTimeout));
			}

			field = value;
		}
	}

	/// <summary>Gets whether the run starts no further target once a target has failed.</summary>
	/// <value><see langword="true"/> to stop starting targets after the first <see cref="FleetOutcome.Failed"/> or
	/// <see cref="FleetOutcome.TimedOut"/> result: no target is started once that result is recorded, so none starts after
	/// a consumer has seen it. The targets that were started before go on to the end (the call of one of them can still
	/// reach the client a moment after the failure became visible), and the others get the outcome
	/// <see cref="FleetOutcome.Skipped"/>. Defaults to <see langword="false"/>: every target is tried.</value>
	public bool StopOnFirstFailure { get; init; }
}
