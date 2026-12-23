// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Internal;

/// <summary>
/// Reads a result node as a value of one type, without converting from another.
/// </summary>
/// <remarks>
/// <para>
/// A node is read as the JSON it writes, so it does not matter whether it came from parsed text or holds a CLR value such
/// as a <see cref="float"/> or a <see cref="DateTime"/>. A value the serializer refuses, such as
/// <see cref="double.NaN"/>, is of no type. An exception thrown by a converter of the caller's own passes through.
/// </para>
/// <para>
/// Numbers are judged from their digit text, so a huge exponent costs nothing: no number is ever written out in full.
/// </para>
/// </remarks>
internal static class ResultReader
{
	// Beyond this an exponent only says "too large" or "too small" for every type that is read.
	private const long EXPONENT_CAP = 1_000_000_000_000;

	// decimal holds up to 29 digits, with up to 28 of them behind the point.
	private const int DECIMAL_DIGITS = 29;
	private const int DECIMAL_SCALE = 28;

	internal static bool TryReadString(JsonNode? node, [NotNullWhen(true)] out string? value)
	{
		value = null;
		if (node is not JsonValue scalar)
		{
			return false;
		}

		if (scalar.TryGetValue(out value))
		{
			return true;
		}

		// A char, a date and the like are strings in JSON only.
		if (!TryWrite(scalar, JsonValueKind.String, out string? text))
		{
			return false;
		}

		using JsonDocument document = JsonDocument.Parse(text);
		value = document.RootElement.GetString()!;
		return true;
	}

	internal static bool TryReadBoolean(JsonNode? node, out bool value)
	{
		JsonValueKind kind = node is JsonValue scalar ? KindOf(scalar) : JsonValueKind.Undefined;
		value = kind == JsonValueKind.True;
		return kind is JsonValueKind.True or JsonValueKind.False;
	}

	internal static bool TryReadInt32(JsonNode? node, out int value)
	{
		bool read = TryReadInt64(node, out long number) && number is >= int.MinValue and <= int.MaxValue;
		value = read ? (int)number : 0;
		return read;
	}

	internal static bool TryReadInt64(JsonNode? node, out long value)
	{
		value = 0;
		if (!TryReadNumber(node, out Number number))
		{
			return false;
		}

		if (number.Digits.Length == 0)
		{
			return true;
		}

		// More digits than the scale is a fraction, and long.MaxValue has 19 digits.
		return number.Digits.Length <= number.Scale && number.Scale <= 19
			&& long.TryParse(number.Sign + number.Digits.PadRight((int)number.Scale, '0'), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);
	}

	internal static bool TryReadDouble(JsonNode? node, out double value)
	{
		value = 0;
		if (!TryReadNumber(node, out Number number))
		{
			return false;
		}

		if (number.Digits.Length == 0)
		{
			value = number.Sign.Length == 0 ? 0d : -0d;
			return true;
		}

		bool read = double.TryParse(number.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed) && double.IsFinite(parsed);
		value = read ? parsed : 0;
		return read;
	}

	internal static bool TryReadDecimal(JsonNode? node, out decimal value)
	{
		value = 0;
		if (!TryReadNumber(node, out Number number))
		{
			return false;
		}

		if (number.Digits.Length == 0)
		{
			return true;
		}

		if (number.Digits.Length > DECIMAL_DIGITS || number.Scale is < -DECIMAL_SCALE or > DECIMAL_DIGITS)
		{
			return false;
		}

		// Parsing rounds without saying so: the value is taken only when it has the digits of the text.
		bool read = decimal.TryParse(number.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out decimal parsed)
			&& Split(parsed.ToString(CultureInfo.InvariantCulture)) == number;
		value = read ? parsed : 0;
		return read;
	}

	private static bool TryReadNumber(JsonNode? node, out Number number)
	{
		number = default;
		if (node is not JsonValue scalar || !TryWrite(scalar, JsonValueKind.Number, out string? text))
		{
			return false;
		}

		number = Split(text);
		return true;
	}

	// The kind and the text of a value that holds a CLR object come from serializing it, which can fail.
	private static JsonValueKind KindOf(JsonValue value)
	{
		try
		{
			return value.GetValueKind();
		}
		catch (Exception exception) when (IsUnwritable(exception))
		{
			return JsonValueKind.Undefined;
		}
	}

	private static bool TryWrite(JsonValue value, JsonValueKind kind, [NotNullWhen(true)] out string? text)
	{
		text = null;
		if (KindOf(value) != kind)
		{
			return false;
		}

		try
		{
			text = value.ToJsonString();
			return true;
		}
		catch (Exception exception) when (IsUnwritable(exception))
		{
			return false;
		}
	}

	private static bool IsUnwritable(Exception exception)
		=> exception is ArgumentException or InvalidOperationException or NotSupportedException or JsonException;

	// The text is a JSON number.
	private static Number Split(string text)
	{
		int start = text.StartsWith('-') ? 1 : 0;
		int end = text.AsSpan().IndexOfAny('e', 'E');
		long exponent = 0;
		if (end < 0)
		{
			end = text.Length;
		}
		else
		{
			ReadOnlySpan<char> written = text.AsSpan(end + 1);
			foreach (char digit in written.TrimStart("+-"))
			{
				exponent = Math.Min((exponent * 10) + (digit - '0'), EXPONENT_CAP);
			}

			exponent = written[0] == '-' ? -exponent : exponent;
		}

		string mantissa = text[start..end];
		int point = mantissa.IndexOf('.', StringComparison.Ordinal);
		int integerLength = point < 0 ? mantissa.Length : point;
		string digits = point < 0 ? mantissa : mantissa.Remove(point, 1);
		string significant = digits.TrimStart('0');
		int leadingZeros = digits.Length - significant.Length;
		significant = significant.TrimEnd('0');
		return significant.Length == 0
			? new(text[..start], string.Empty, 0)
			: new(text[..start], significant, integerLength - leadingZeros + exponent);
	}

	// A number as sign 0.Digits times ten to the power Scale; Digits neither starts nor ends with a zero and is empty for zero, which
	// keeps its sign.
	private readonly record struct Number(string Sign, string Digits, long Scale)
	{
		// The exponent stays short enough for the BCL parsers, which do not read every long one rightly.
		public override string ToString()
			=> string.Create(CultureInfo.InvariantCulture, $"{Sign}0.{Digits}E{Math.Clamp(Scale, -100_000, 100_000)}");
	}
}
