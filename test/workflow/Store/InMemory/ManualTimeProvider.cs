// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>A clock that stands still until the test moves it.</summary>
internal sealed class ManualTimeProvider : TimeProvider
{
	private DateTimeOffset _now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

	/// <summary>Gets the time of the clock, in UTC.</summary>
	internal DateTime Now => _now.UtcDateTime;

	/// <summary>Moves the clock forward.</summary>
	/// <param name="by">How far to move it.</param>
	internal void Advance(TimeSpan by) => _now += by;

	/// <inheritdoc />
	public override DateTimeOffset GetUtcNow() => _now;
}
