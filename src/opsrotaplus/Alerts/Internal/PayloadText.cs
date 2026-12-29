// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Text;

namespace GoldBull.OpsRotaPlus.Alerts.Internal;

// Payload text is untrusted: it loses its control characters and is cut to a length before anything else reads it.
internal static class PayloadText
{
	public const int MAX_KEY_LENGTH = 1024;

	private const int HASH_LENGTH = 64;

	public static string Clean(string value)
	{
		if (!value.Any(char.IsControl))
		{
			return value;
		}

		StringBuilder result = new(value.Length);
		foreach (char character in value.Replace("\r\n", "\n", StringComparison.Ordinal))
		{
			if (character is '\r' or '\n' or '\t')
			{
				result.Append(' ');
			}
			else if (!char.IsControl(character))
			{
				result.Append(character);
			}
		}

		return result.ToString();
	}

	public static string Cut(string value, int length, ref bool trimmed)
	{
		if (value.Length <= length)
		{
			return value;
		}

		trimmed = true;

		// Half a surrogate pair is not text.
		return value[..(length > 0 && char.IsHighSurrogate(value[length - 1]) ? length - 1 : length)];
	}

	// A key that is only cut would merge two problems that differ at its end.
	public static string Key(string value, ref bool trimmed)
	{
		if (value.Length <= MAX_KEY_LENGTH)
		{
			return value;
		}

		return Cut(value, MAX_KEY_LENGTH - HASH_LENGTH - 1, ref trimmed) + "#" + Hash(value);
	}

	public static string Hash(string value)
		=> Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
