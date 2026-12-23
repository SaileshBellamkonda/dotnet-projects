// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

namespace GoldBull.Json.Pointer.Internal;

/// <summary>
/// The text forms of a JSON Pointer: the string form of RFC 6901 and its URI fragment form.
/// </summary>
internal static class PointerSyntax
{
	// RFC 3986 section 3.5: the characters a fragment holds without percent-encoding.
	private static readonly SearchValues<char> FragmentCharacters =
		SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-._~!$&'()*+,;=:@/?");

	private static readonly UTF8Encoding StrictUtf8 = new(false, true);

	/// <summary>
	/// Checks the pointer text and splits it into unescaped reference tokens.
	/// </summary>
	internal static string[] Split(string text)
	{
		if (text.Length == 0)
		{
			return [];
		}

		if (text.Length > JsonPointer.MaxLength)
		{
			throw TooLong();
		}

		if (text[0] != '/')
		{
			throw new JsonPointerException("A JSON Pointer is empty or starts with '/'.") { Position = 0 };
		}

		for (int index = 0; index < text.Length; index++)
		{
			if (text[index] == '~' && (index + 1 == text.Length || text[index + 1] is not ('0' or '1')))
			{
				throw new JsonPointerException("'~' is followed by '0' or '1'.") { Position = index };
			}
		}

		int unpaired = IndexOfUnpairedSurrogate(text);
		if (unpaired >= 0)
		{
			throw UnpairedSurrogate(unpaired);
		}

		string[] segments = text[1..].Split('/');
		for (int index = 0; index < segments.Length; index++)
		{
			// RFC 6901 section 4: "~1" first, so that "~01" gives "~1".
			segments[index] = segments[index].Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal);
		}

		return segments;
	}

	/// <summary>
	/// Checks one more reference token and returns the length of the pointer text with it.
	/// </summary>
	internal static int Extend(int length, string segment)
	{
		int room = JsonPointer.MaxLength - length - 1;

		// The token is not read when it is too long even before it is escaped.
		if (segment.Length > room || segment.Length + segment.AsSpan().Count('~') + segment.AsSpan().Count('/') > room)
		{
			throw TooLong();
		}

		// No position: there is no pointer text that one could be in.
		if (IndexOfUnpairedSurrogate(segment) >= 0)
		{
			throw UnpairedSurrogate(null);
		}

		return length + 1 + segment.Length + segment.AsSpan().Count('~') + segment.AsSpan().Count('/');
	}

	/// <summary>
	/// Escapes one reference token.
	/// </summary>
	internal static string Escape(string segment)
		=> segment.Replace("~", "~0", StringComparison.Ordinal).Replace("/", "~1", StringComparison.Ordinal);

	/// <summary>
	/// Builds the URI fragment form of a pointer text that holds no unpaired surrogate.
	/// </summary>
	internal static string ToFragment(string text)
	{
		StringBuilder fragment = new("#", text.Length + 1);
		foreach (byte value in Encoding.UTF8.GetBytes(text))
		{
			char character = (char)value;
			if (FragmentCharacters.Contains(character))
			{
				fragment.Append(character);
			}
			else
			{
				fragment.Append('%').Append(value.ToString("X2", CultureInfo.InvariantCulture));
			}
		}

		return fragment.ToString();
	}

	/// <summary>
	/// Decodes a URI fragment into the pointer text it stands for.
	/// </summary>
	internal static string FromFragment(string fragment)
	{
		// One character of a pointer takes at most nine in a fragment, so a longer one is refused before it is decoded.
		if (fragment.Length > 1 + (9 * JsonPointer.MaxLength))
		{
			throw TooLong();
		}

		if (!fragment.StartsWith('#'))
		{
			throw new JsonPointerException("A URI fragment starts with '#'.");
		}

		StringBuilder text = new();
		byte[] bytes = new byte[fragment.Length / 3];
		int count = 0;
		int index = 1;
		while (index < fragment.Length)
		{
			if (fragment[index] != '%')
			{
				AppendDecoded(text, bytes, ref count);
				text.Append(fragment[index]);
				index++;
				continue;
			}

			if (index + 2 >= fragment.Length || !char.IsAsciiHexDigit(fragment[index + 1]) || !char.IsAsciiHexDigit(fragment[index + 2]))
			{
				throw new JsonPointerException("'%' is followed by two hexadecimal digits.");
			}

			bytes[count++] = byte.Parse(fragment.AsSpan(index + 1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
			index += 3;
		}

		AppendDecoded(text, bytes, ref count);
		return text.ToString();
	}

	private static void AppendDecoded(StringBuilder text, byte[] bytes, ref int count)
	{
		if (count == 0)
		{
			return;
		}

		try
		{
			text.Append(StrictUtf8.GetString(bytes, 0, count));
		}
		catch (DecoderFallbackException exception)
		{
			throw new JsonPointerException("The percent-encoded bytes are not UTF-8.", exception);
		}

		count = 0;
	}

	private static int IndexOfUnpairedSurrogate(string text)
	{
		for (int index = 0; index < text.Length; index++)
		{
			if (!char.IsSurrogate(text[index]))
			{
				continue;
			}

			if (index + 1 == text.Length || !char.IsSurrogatePair(text[index], text[index + 1]))
			{
				return index;
			}

			index++;
		}

		return -1;
	}

	private static JsonPointerException UnpairedSurrogate(int? position)
		=> new("A JSON Pointer holds no unpaired surrogate.") { Position = position };

	private static JsonPointerException TooLong()
		=> new($"A JSON Pointer is at most {JsonPointer.MaxLength.ToString(CultureInfo.InvariantCulture)} characters long.");
}
