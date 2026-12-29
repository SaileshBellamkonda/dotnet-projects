// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: none (GoldBull design).

namespace GoldBull.Ssh.Tunnels.HttpConnect.Doubles;

/// <summary>
/// A clock moved by hand that says when a timer of one length was set, so that a test moves it only after that.
/// </summary>
internal sealed class WatchedTimeProvider(TimeSpan watched) : TimeProvider
{
	private readonly ManualTimeProvider _clock = new();
	private readonly TaskCompletionSource _set = new(TaskCreationOptions.RunContinuationsAsynchronously);

	/// <summary>Gets a task that completes when a timer of the watched length was set.</summary>
	public Task Set => _set.Task;

	public override long TimestampFrequency => _clock.TimestampFrequency;

	public void Advance(TimeSpan time) => _clock.Advance(time);

	public override long GetTimestamp() => _clock.GetTimestamp();

	public override DateTimeOffset GetUtcNow() => _clock.GetUtcNow();

	public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
	{
		ITimer timer = _clock.CreateTimer(callback, state, dueTime, period);

		if (dueTime == watched)
		{
			_set.TrySetResult();
		}

		return timer;
	}
}
