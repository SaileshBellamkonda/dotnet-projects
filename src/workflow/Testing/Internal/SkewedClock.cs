// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Testing.Internal;

/// <summary>The clock of a test environment: the system time plus an offset that only rises.</summary>
/// <remarks>
/// Its timers and timestamps are those of the system, so the polling, lock renewal and attempt timeouts of the engine
/// take their real time however far the clock is moved. Safe for concurrent use.
/// </remarks>
internal sealed class SkewedClock : TimeProvider
{
	private readonly Lock _gate = new();
	private TimeSpan _offset;

	/// <summary>Initializes a new instance of the <see cref="SkewedClock"/> class.</summary>
	/// <param name="startTime">The time the clock shows now, which may lie in the past, or <see langword="null"/> for the system time.</param>
	internal SkewedClock(DateTimeOffset? startTime = null)
		=> _offset = startTime is { } start ? start - System.GetUtcNow() : TimeSpan.Zero;

	/// <inheritdoc/>
	public override DateTimeOffset GetUtcNow()
	{
		lock (_gate)
		{
			return System.GetUtcNow() + _offset;
		}
	}

	/// <summary>Moves the clock forward so that it shows at least the given time.</summary>
	/// <param name="time">The time to reach. One the clock has passed leaves the clock as it is.</param>
	internal void AdvanceTo(DateTimeOffset time)
	{
		lock (_gate)
		{
			TimeSpan offset = time - System.GetUtcNow();
			if (offset > _offset)
			{
				_offset = offset;
			}
		}
	}
}
