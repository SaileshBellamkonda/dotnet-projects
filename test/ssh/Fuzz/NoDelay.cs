// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Fuzz;

/// <summary>
/// A clock whose timers are due at once, so that the pause after a wrong secret, which is there to slow a guesser down,
/// does not slow the run down.
/// </summary>
internal sealed class NoDelay : TimeProvider
{
	public static NoDelay Instance { get; } = new();

	public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
		System.CreateTimer(callback, state, dueTime == Timeout.InfiniteTimeSpan ? dueTime : TimeSpan.Zero, period);
}
