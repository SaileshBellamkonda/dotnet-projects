// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Detection;

/// <summary>
/// A clock that moves only when a test moves it: the scripted shell moves it by the length of every wait that ends without data, so a read that waits for the quiet period or for a timeout takes no real time.
/// </summary>
/// <remarks>
/// Only the timestamp and the UTC time are scripted. The timers are those of the base class, which run on the real clock: the session closes with a bounded wait (<c>Task.WaitAsync</c> on this provider, which arms a real timer), so the close timeout of the connection options is
/// kept short, and no assertion depends on a timer firing.
/// </remarks>
internal sealed class SteppedClock : TimeProvider
{
	private static readonly DateTimeOffset _start = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

	private long _ticks;

	/// <summary>Gets the time that has passed on this clock.</summary>
	/// <value>The sum of all steps taken.</value>
	internal TimeSpan Elapsed => new(Interlocked.Read(ref _ticks));

	/// <inheritdoc/>
	public override long TimestampFrequency => TimeSpan.TicksPerSecond;

	/// <inheritdoc/>
	public override long GetTimestamp() => Interlocked.Read(ref _ticks);

	/// <inheritdoc/>
	public override DateTimeOffset GetUtcNow() => _start.AddTicks(Interlocked.Read(ref _ticks));

	/// <summary>Moves the clock forward.</summary>
	/// <param name="by">The length of the step.</param>
	internal void Advance(TimeSpan by) => Interlocked.Add(ref _ticks, by.Ticks);
}
