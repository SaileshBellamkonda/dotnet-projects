// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// The system clock moved forward by as much as a test asks, so that hours pass at once. Its timers still wait in real
/// time.
/// </summary>
internal sealed class SteppedTimeProvider : TimeProvider
{
	private long _ahead;

	/// <summary>Moves the clock forward.</summary>
	/// <param name="by">How far.</param>
	public void Advance(TimeSpan by) => Interlocked.Add(ref _ahead, by.Ticks);

	/// <inheritdoc/>
	public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + TimeSpan.FromTicks(Interlocked.Read(ref _ahead));
}
