// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract;

/// <summary>
/// Shared checks of option values; the methods that receive options call them before doing any work.
/// </summary>
internal static class OptionValidation
{
	/// <summary>
	/// The largest valid match timeout in ticks: 2,147,483,646 milliseconds, the maximum of the platform.
	/// </summary>
	internal const long MAX_TIMEOUT_TICKS = TimeSpan.TicksPerMillisecond * 2_147_483_646L;

	/// <summary>
	/// Throws when a regex match timeout is outside the valid range.
	/// </summary>
	/// <param name="timeout">The timeout to check.</param>
	/// <param name="propertyName">The name of the property that holds the timeout.</param>
	/// <exception cref="ArgumentOutOfRangeException">
	/// Thrown when <paramref name="timeout"/> is not greater than zero (an infinite timeout included) or is greater than
	/// 2,147,483,646 milliseconds.
	/// </exception>
	internal static void ThrowIfInvalidTimeout(TimeSpan timeout, string propertyName)
	{
		if (timeout.Ticks <= 0 || timeout.Ticks > MAX_TIMEOUT_TICKS)
		{
			throw new ArgumentOutOfRangeException(
				propertyName,
				timeout,
				"The match timeout must be greater than zero and at most 2,147,483,646 milliseconds.");
		}
	}
}
