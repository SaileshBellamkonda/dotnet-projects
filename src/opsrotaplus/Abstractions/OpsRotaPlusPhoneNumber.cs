// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

namespace GoldBull.OpsRotaPlus;

/// <summary>The check of a phone number that the SMS and phone call services share.</summary>
public static partial class OpsRotaPlusPhoneNumber
{
	/// <summary>Refuses a phone number that is not in E.164 format: a plus sign and 10 to 15 digits.</summary>
	/// <param name="phoneNumber">The number to check.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="phoneNumber"/> is <see langword="null"/>.</exception>
	/// <exception cref="FormatException">Thrown when <paramref name="phoneNumber"/> is not in E.164 format. The message does not hold the number.</exception>
	public static void ThrowIfNotE164(string phoneNumber)
	{
		ArgumentNullException.ThrowIfNull(phoneNumber);

		if (!E164().IsMatch(phoneNumber))
		{
			throw new FormatException("Phone number must be in E.164 format (e.g., +1234567890).");
		}
	}

	[GeneratedRegex(@"^\+\d{10,15}$")]
	private static partial Regex E164();
}
