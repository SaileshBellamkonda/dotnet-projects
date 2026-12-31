// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Model;

/// <content>
/// The values of the standard tags, and the formats that only a tag argument has.
/// </content>
internal static partial class StandardTags
{
	/// <summary>Makes the value of a standard tag from its argument.</summary>
	/// <param name="name">The name of a standard tag.</param>
	/// <param name="argument">The string argument.</param>
	/// <param name="value">The value.</param>
	/// <returns><see langword="false"/> when the argument does not have the format of the tag.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="name"/> is no standard tag.</exception>
	internal static bool TryCreate(string name, string argument, [NotNullWhen(true)] out LodeNode? value)
	{
		value = name switch
		{
			"duration" => ParseDuration(argument, out TimeSpan duration) == LiteralStatus.Valid ? new LodeDuration(duration) : null,
			"datetime" => ParseTimestamp(argument, out DateTimeOffset timestamp) == LiteralStatus.Valid ? new LodeTimestamp(timestamp) : null,
			"date" => ParseDate(argument, out DateOnly date) == LiteralStatus.Valid ? new LodeDate(date) : null,
			"time" => ParseTime(argument, out TimeOnly time) == LiteralStatus.Valid ? new LodeTime(time) : null,
			"decimal" => TryNormalizeNumber(argument, out string? number) ? new LodeNumber(number) : null,
			"uuid" => TryParseUuid(argument, out Guid uuid) ? new LodeUuid(uuid) : null,
			"ip" => TryParseIpAddress(argument, out IPAddress? address) ? new LodeIpAddress(address) : null,
			"uri" => IsUriReference(argument) ? new LodeUri(argument) : null,
			"hex" => TryParseHex(argument, out byte[]? hex) ? new LodeBytes(hex) : null,
			"b64" => TryParseBase64(argument, out byte[]? base64) ? new LodeBytes(base64) : null,
			"f64" => argument switch
			{
				"nan" => new LodeFloat(double.NaN),
				"inf" => new LodeFloat(double.PositiveInfinity),
				"-inf" => new LodeFloat(double.NegativeInfinity),
				_ => null,
			},
			_ => throw new ArgumentException("The name is no standard tag.", nameof(name)),
		};
		return value is not null;
	}

	/// <summary>Parses 8-4-4-4-12 hexadecimal digits, either case.</summary>
	/// <param name="text">The text.</param>
	/// <param name="value">The identifier.</param>
	/// <returns><see langword="true"/> when the text has the form.</returns>
	internal static bool TryParseUuid(ReadOnlySpan<char> text, out Guid value)
	{
		value = default;
		if (text.Length != 36)
		{
			return false;
		}

		for (int index = 0; index < text.Length; index++)
		{
			if (index is 8 or 13 or 18 or 23 ? text[index] != '-' : !char.IsAsciiHexDigit(text[index]))
			{
				return false;
			}
		}

		return Guid.TryParseExact(text, "D", out value);
	}

	/// <summary>Parses an even number of hexadecimal digits, either case.</summary>
	/// <param name="text">The text.</param>
	/// <param name="value">The octets.</param>
	/// <returns><see langword="true"/> when the text has the form.</returns>
	internal static bool TryParseHex(string text, [NotNullWhen(true)] out byte[]? value)
	{
		value = text.Length % 2 == 0 && text.All(char.IsAsciiHexDigit) ? Convert.FromHexString(text) : null;
		return value is not null;
	}

	/// <summary>Parses base64 of RFC 4648 section 4 with padding and without whitespace.</summary>
	/// <param name="text">The text.</param>
	/// <param name="value">The octets.</param>
	/// <returns><see langword="true"/> when the text has the form.</returns>
	internal static bool TryParseBase64(string text, [NotNullWhen(true)] out byte[]? value)
	{
		value = null;
		if (text.Length % 4 != 0)
		{
			return false;
		}

		int padding = text.EndsWith("==", StringComparison.Ordinal) ? 2 : text.EndsWith('=') ? 1 : 0;
		if (!text.Take(text.Length - padding).All(static digit => char.IsAsciiLetterOrDigit(digit) || digit is '+' or '/'))
		{
			return false;
		}

		value = Convert.FromBase64String(text);
		return true;
	}
}
