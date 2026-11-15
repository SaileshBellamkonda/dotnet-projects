// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Telnet;

/// <summary>
/// A clock that lets a test act in the gap between the end of the limit of a hold and the moment that a waiting write takes the lock to end the hold: its timers never fire by themselves, and the test decides
/// when each one fires and what happens around it.
/// </summary>
/// <remarks>
/// <para>
/// The time is the time of a <see cref="TelnetManualClock"/>. A write that waits for a hold reads the hold, arms one timer for what is left of the limit and awaits it. The <see cref="TimerCreated"/> handler
/// runs inside the creation of that timer, so it runs after the write read the hold and before the write awaited the timer. A handler that fires the timer and then lets an XON, another write or a new XOFF act
/// reproduces, on the thread of the test and in a fixed order, what a race on a real clock leaves to chance: the timer is due, and the hold is gone or replaced when the write comes to end it.
/// </para>
/// <para>A handler must fire the timer before it acts, or the end of the hold may complete the wait of the write before the timer does.</para>
/// </remarks>
internal sealed class TelnetExpiryWindowClock(TelnetManualClock time) : TimeProvider
{
	/// <summary>Gets or sets the handler that runs when a timer is created. It gets an action that fires the timer.</summary>
	/// <value>The handler, or <see langword="null"/> when a timer is created without anything else happening.</value>
	internal Action<Action>? TimerCreated { get; set; }

	/// <inheritdoc/>
	public override long TimestampFrequency => TimeSpan.TicksPerSecond;

	/// <inheritdoc/>
	public override long GetTimestamp() => time.GetTimestamp();

	/// <inheritdoc/>
	public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
	{
		ArgumentNullException.ThrowIfNull(callback);

		FireOnDemandTimer timer = new(callback, state);
		TimerCreated?.Invoke(timer.Fire);
		return timer;
	}

	private sealed class FireOnDemandTimer(TimerCallback callback, object? state) : ITimer
	{
		public bool Change(TimeSpan dueTime, TimeSpan period) => true;

		public void Dispose()
		{
		}

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;

		internal void Fire() => callback(state);
	}
}
