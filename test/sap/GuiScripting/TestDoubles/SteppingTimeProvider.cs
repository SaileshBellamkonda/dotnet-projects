// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.TestDoubles;

/// <summary>
/// A <see cref="TimeProvider"/> whose clock moves only when a delay is awaited: a timer fires at once and the clock advances by its due time.
/// </summary>
/// <remarks>
/// <para>
/// The library blocks on a timer to sleep, so a provider that fires the timer during <see cref="CreateTimer"/> makes every wait instant and deterministic, and
/// <see cref="Delays"/> records what was slept.
/// </para>
/// </remarks>
internal sealed class SteppingTimeProvider : TimeProvider
{
	private long _ticks;

	/// <summary>Gets the time that has passed on the clock.</summary>
	internal TimeSpan Elapsed => TimeSpan.FromTicks(Interlocked.Read(ref _ticks));

	/// <summary>Gets the delays that were requested, in order.</summary>
	internal List<TimeSpan> Delays { get; } = [];

	/// <inheritdoc />
	public override long TimestampFrequency => TimeSpan.TicksPerSecond;

	/// <inheritdoc />
	public override long GetTimestamp() => Interlocked.Read(ref _ticks);

	/// <inheritdoc />
	public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
	{
		ArgumentNullException.ThrowIfNull(callback);

		if (dueTime > TimeSpan.Zero)
		{
			Delays.Add(dueTime);
			Interlocked.Add(ref _ticks, dueTime.Ticks);
			callback(state);
		}

		return new InertTimer();
	}

	/// <summary>
	/// Moves the clock forward without recording a delay.
	/// </summary>
	/// <param name="by">The amount to advance.</param>
	internal void Advance(TimeSpan by) => Interlocked.Add(ref _ticks, by.Ticks);

	private sealed class InertTimer : ITimer
	{
		public bool Change(TimeSpan dueTime, TimeSpan period) => true;

		public void Dispose()
		{
		}

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}
}
