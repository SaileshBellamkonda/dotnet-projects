// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.QuickStart;

/// <summary>
/// The free seats of an event, which several bookings take at the same time.
/// </summary>
/// <param name="seats">The number of free seats at the start.</param>
internal sealed class SeatMap(int seats)
{
#if !FAULT_RACE
	private readonly Lock _gate = new();
#endif

	/// <summary>
	/// Gets the number of free seats.
	/// </summary>
	/// <value>The number of seats; never negative.</value>
	public int Free { get; private set; } = seats;

	/// <summary>
	/// Takes seats when enough are free.
	/// </summary>
	/// <param name="count">The number of seats; positive.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns whether the seats were taken.</returns>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="count"/> is not positive.</exception>
	public async Task<bool> TryReserveAsync(int count, CancellationToken cancellationToken = default)
	{
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
		cancellationToken.ThrowIfCancellationRequested();

#if FAULT_RACE
		// Another booking can take the seats between the check and the update.
		bool available = Free >= count;
		await Task.Yield();
		if (available)
		{
			Free -= count;
		}

		return available;
#else
		await Task.Yield();
		lock (_gate)
		{
			if (Free < count)
			{
				return false;
			}

			Free -= count;
			return true;
		}
#endif
	}
}
