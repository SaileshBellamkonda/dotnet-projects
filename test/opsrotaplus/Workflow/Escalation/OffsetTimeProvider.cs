// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow.Escalation;

/// <summary>
/// The system clock moved forward by what a test asks for, so that a durable timer falls due without waiting for it.
/// </summary>
/// <remarks>
/// Timers of the host stay real, so the worker keeps polling while the test moves the clock.
/// </remarks>
internal sealed class OffsetTimeProvider : TimeProvider
{
	private long _offsetTicks;

	/// <inheritdoc/>
	public override DateTimeOffset GetUtcNow() => System.GetUtcNow().AddTicks(Interlocked.Read(ref _offsetTicks));

	/// <summary>Moves the clock forward.</summary>
	/// <param name="by">How far to move.</param>
	public void Advance(TimeSpan by) => Interlocked.Add(ref _offsetTicks, by.Ticks);
}
