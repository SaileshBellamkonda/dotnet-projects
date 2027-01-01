// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.QuickStart;

/// <summary>
/// Splits a price between the members of a group.
/// </summary>
internal static class PriceSplit
{
	/// <summary>
	/// Splits an amount into shares that add up to it and differ by at most one cent.
	/// </summary>
	/// <param name="totalCents">The amount in cents; not negative.</param>
	/// <param name="parts">The number of shares; positive.</param>
	/// <returns>The shares in cents.</returns>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when an argument is out of range.</exception>
	[Effects(EffectKinds.None)]
	public static int[] Split(int totalCents, int parts)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(totalCents);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(parts);

#if FAULT_COMPILEERROR
		int count = "parts";
#elif FAULT_EFFECT
		// The clock is an effect that the declaration above does not list.
		_ = DateTime.UtcNow;
#endif

		int[] shares = new int[parts];
		for (int index = 0; index < parts; index++)
		{
#if FAULT_PROPERTY
			// The cents that do not divide evenly are lost.
			shares[index] = totalCents / parts;
#else
			shares[index] = (totalCents / parts) + (index < totalCents % parts ? 1 : 0);
#endif
		}

		return shares;
	}
}
