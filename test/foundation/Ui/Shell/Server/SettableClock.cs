// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui.Shell.Server;

/// <summary>
/// A clock that stands still until a test moves it, so that the time of a stored sign-in passes at once. Its timers are the
/// real ones.
/// </summary>
internal sealed class SettableClock(DateTimeOffset start) : TimeProvider
{
	private long _now = start.UtcTicks;

	/// <summary>Moves the clock.</summary>
	/// <param name="by">How far; a negative value sets the clock back.</param>
	public void Advance(TimeSpan by) => Interlocked.Add(ref _now, by.Ticks);

	/// <inheritdoc/>
	public override DateTimeOffset GetUtcNow() => new(Interlocked.Read(ref _now), TimeSpan.Zero);
}
