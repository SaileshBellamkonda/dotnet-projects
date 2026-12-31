// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Buffers.Text;
using System.Net.Sockets;
using System.Numerics;

using GoldBull.Lode.Diagnostics;
using GoldBull.Lode.Model;
using GoldBull.Lode.Reading;

namespace GoldBull.Lode.Writing;

/// <content>The canonical text of scalars, keys and tag names.</content>
internal sealed partial class CanonicalText
{
	// Writes a value without a map, list or payload to open; false when it has no text.
	private bool Scalar(LodeNode node, int depth)
		=> format == CanonicalFormat.Json ? JsonScalar(node) : LodeScalar(node, depth);

	// JSON has numbers, strings and no tags; the other kinds are strings.
	private bool JsonScalar(LodeNode node)
		=> node switch
		{
			LodeNull => Literal("null"),
			LodeBoolean boolean => Literal(boolean.Value ? "true" : "false"),
			LodeInteger integer => Integer(integer.Value),
			LodeNumber number => Bounded(number.Text),
			LodeFloat real => Quoted(double.IsNaN(real.Value) ? "NaN" : JsonInfinity(real.Value)),
			LodeString text => Quoted(text.Value),
			LodeBytes bytes => Bytes(bytes.Value.Span, "\"", "\""),
			LodeTimestamp timestamp => Quoted(timestamp.Value.ToString("yyyy-MM-dd'T'HH:mm:ss.FFFFFFFzzz", CultureInfo.InvariantCulture)),
			LodeDate date => Quoted(date.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
			LodeTime time => Quoted(time.Value.ToString("HH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture)),
			LodeDuration duration => Quoted(duration.Value.ToString("c", CultureInfo.InvariantCulture)),
			LodeUuid uuid => Quoted(uuid.Value.ToString("D")),
			LodeIpAddress address => Quoted(Address(address.Value)),
			LodeUri uri => Quoted(uri.Text),
			LodeMap => Literal("{}"),
			LodeList => Literal("[]"),
			_ => throw new InvalidOperationException("The kind of the value has no JSON form."),
		};

	private static string JsonInfinity(double value)
		=> value > 0 ? "Infinity" : "-Infinity";

	private bool Quoted(string value)
		=> Quoted(value, limits.MaxStringBytes, DiagnosticCodes.GBLD0013);

	private bool LodeScalar(LodeNode node, int depth)
		=> node switch
		{
			LodeNull => Literal("null"),
			LodeBoolean boolean => Literal(boolean.Value ? "true" : "false"),
			LodeInteger integer => Integer(integer.Value),
			LodeNumber number => Number(number.Text, depth),
			LodeFloat real => Tag("f64", NonFinite(real.Value), depth),
			LodeString text => Quoted(text.Value),
			LodeBytes bytes => Bytes(bytes.Value.Span, "b\"", "\""),
			LodeTimestamp timestamp => Literal(Timestamp(timestamp.Value)),
			LodeDate date => Literal(date.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
			LodeTime time => Literal(time.Value.ToString("HH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture)),
			LodeDuration duration => Bounded(Duration(duration.Value.Ticks)),
			LodeUuid uuid => Tag("uuid", uuid.Value.ToString("D"), depth),
			LodeIpAddress address => Tag("ip", Address(address.Value), depth),
			LodeUri uri => Tag("uri", uri.Text, depth),
			LodeMap => Literal("{}"),
			LodeList => Literal("[]"),
			LodeTagged tagged => TagName(tagged.Name),
			_ => throw new InvalidOperationException("The kind of the value has no text."),
		};

	private static string NonFinite(double value)
	{
		if (double.IsNaN(value))
		{
			return "nan";
		}

		return value > 0 ? "inf" : "-inf";
	}

	// IPAddress also dots the last four bytes of some addresses that RFC 5952 writes in hexadecimal; only an IPv4-mapped
	// or IPv4-translated address keeps them.
	internal static string Address(IPAddress address)
	{
		string text = address.ToString();
		if (address.AddressFamily != AddressFamily.InterNetworkV6 || !text.Contains('.', StringComparison.Ordinal) || address.IsIPv4MappedToIPv6)
		{
			return text;
		}

		ReadOnlySpan<byte> bytes = address.GetAddressBytes();
		bool translated = !bytes[..8].ContainsAnyExcept((byte)0) && bytes[8] == 0xFF && bytes[9] == 0xFF && bytes[10] == 0 && bytes[11] == 0;
		return translated ? text : Hexadecimal(bytes);
	}

	// The eight groups in lower case, with the first of the longest runs of two or more zero groups as "::".
	private static string Hexadecimal(ReadOnlySpan<byte> bytes)
	{
		Span<int> groups = stackalloc int[8];
		for (int index = 0; index < groups.Length; index++)
		{
			groups[index] = BinaryPrimitives.ReadUInt16BigEndian(bytes[(2 * index)..]);
		}

		int start = 0;
		int longest = 0;
		for (int index = 0, run = 0; index < groups.Length; index++)
		{
			run = groups[index] == 0 ? run + 1 : 0;
			if (run > longest)
			{
				longest = run;
				start = index - run + 1;
			}
		}

		StringBuilder text = new();
		for (int index = 0; index < groups.Length; index++)
		{
			if (longest > 1 && index == start)
			{
				text.Append("::");
				index += longest - 1;
				continue;
			}

			if (text.Length > 0 && text[^1] != ':')
			{
				text.Append(':');
			}

			text.Append(CultureInfo.InvariantCulture, $"{groups[index]:x}");
		}

		return text.ToString();
	}

	private bool Literal(string text)
	{
		Append(text);
		return true;
	}

	// A number or duration, whose length a reader limits.
	private bool Bounded(string text)
		=> text.Length <= limits.MaxNumberChars
			? Literal(text)
			: Fail(DiagnosticCodes.GBLD0015, DiagnosticFactory.Text(limits.MaxNumberChars));

	// Four bits are more than one digit, so a longer value is refused before its digits are made.
	private bool Integer(BigInteger value)
		=> value.GetBitLength() <= 4L * limits.MaxNumberChars
			? Bounded(value.ToString(CultureInfo.InvariantCulture))
			: Fail(DiagnosticCodes.GBLD0015, DiagnosticFactory.Text(limits.MaxNumberChars));

	// Digits alone would read back as an Integer, so such a Number keeps its tag.
	private bool Number(string text, int depth)
	{
		if (text.Length > limits.MaxNumberChars)
		{
			return Fail(DiagnosticCodes.GBLD0015, DiagnosticFactory.Text(limits.MaxNumberChars));
		}

		return text.AsSpan().IndexOfAny('.', 'e') >= 0 ? Literal(text) : Tag("decimal", text, depth);
	}

	// The parenthesis of a payload is a level for a reader.
	private bool Tag(string name, string argument, int depth)
	{
		if (!CheckDepth(depth + 1))
		{
			return false;
		}

		Append("@");
		Append(name);
		Append("(");
		if (!Quoted(argument, limits.MaxStringBytes, DiagnosticCodes.GBLD0013))
		{
			return false;
		}

		Append(")");
		return true;
	}

	private bool TagName(string name)
	{
		if (Encoding.UTF8.GetByteCount(name) > limits.MaxKeyBytes)
		{
			return Fail(DiagnosticCodes.GBLD0014, DiagnosticFactory.Text(limits.MaxKeyBytes));
		}

		Append("@");
		Append(name);
		return true;
	}

	private bool Key(string key)
	{
		bool bare = format != CanonicalFormat.Json && key.Length > 0 && (char.IsAsciiLetter(key[0]) || key[0] == '_');
		for (int index = 1; bare && index < key.Length; index++)
		{
			bare = char.IsAsciiLetterOrDigit(key[index]) || key[index] is '_' or '-';
		}

		if (!bare)
		{
			return Quoted(key, limits.MaxKeyBytes, DiagnosticCodes.GBLD0014);
		}

		return key.Length <= limits.MaxKeyBytes ? Literal(key) : Fail(DiagnosticCodes.GBLD0014, DiagnosticFactory.Text(limits.MaxKeyBytes));
	}

	private bool Bytes(ReadOnlySpan<byte> value, string before, string after)
	{
		if (value.Length > limits.MaxStringBytes)
		{
			return Fail(DiagnosticCodes.GBLD0013, DiagnosticFactory.Text(limits.MaxStringBytes));
		}

		int encoded = Base64.GetMaxEncodedToUtf8Length(value.Length);
		if (!Fits((long)encoded + before.Length + after.Length))
		{
			return false;
		}

		Append(before);
		Base64.EncodeToUtf8(value, _buffer.GetSpan(encoded), out _, out int written);
		_buffer.Advance(written);
		Append(after);
		return true;
	}

	// The limit is on the UTF-8 bytes of the string, not of its escaped form.
	private bool Quoted(string value, int limit, string code)
	{
		// A string holds at least one byte for each code unit, so a longer one is refused before it is scanned.
		if (value.Length > limit)
		{
			return Fail(code, DiagnosticFactory.Text(limit));
		}

		int bytes = 0;
		for (int index = 0; index < value.Length;)
		{
			bool decoded = Rune.TryGetRuneAt(value, index, out Rune rune);
			if (!decoded || Lexer.IsNoncharacter(rune.Value))
			{
				int unwritable = decoded ? rune.Value : value[index];
				return Fail(DiagnosticCodes.GBLD0310, "U+" + unwritable.ToString("X4", CultureInfo.InvariantCulture));
			}

			bytes += rune.Utf8SequenceLength;
			index += rune.Utf16SequenceLength;
		}

		return bytes <= limit ? Escaped(value) : Fail(code, DiagnosticFactory.Text(limit));
	}

	// Written in pieces, so that no escaped text is made past the size of a document.
	private bool Escaped(string value)
	{
		// The longest escape is six characters.
		const int LONGEST = 6;
		Span<char> piece = stackalloc char[256];
		piece[0] = '"';
		int used = 1;
		foreach (Rune rune in value.EnumerateRunes())
		{
			if (used > piece.Length - LONGEST)
			{
				Append(piece[..used]);
				used = 0;
				if (!Fits(0))
				{
					return false;
				}
			}

			used += Escape(rune, piece[used..]);
		}

		Append(piece[..used]);
		Append("\"");
		return Fits(0);
	}

	// Writes one character as it stands in a quoted string and returns how many characters that took.
	private int Escape(Rune rune, Span<char> to)
	{
		char named = rune.Value switch
		{
			'"' => '"',
			'\\' => '\\',
			'\b' => 'b',
			'\f' => 'f',
			'\n' => 'n',
			'\r' => 'r',
			'\t' => 't',
			_ => default,
		};
		if (named != default)
		{
			to[0] = '\\';
			to[1] = named;
			return 2;
		}

		// JSON asks for the controls below U+0020 only; Lode escapes every control and the bidirectional ones.
		bool hidden = format == CanonicalFormat.Json
			? rune.Value < 0x20
			: Rune.IsControl(rune) || (rune.IsBmp && DiagnosticFactory.IsBidiControl((char)rune.Value));
		if (hidden)
		{
			to[0] = '\\';
			to[1] = 'u';
			rune.Value.TryFormat(to[2..], out _, "x4", CultureInfo.InvariantCulture);
			return 6;
		}

		return rune.EncodeToUtf16(to);
	}

	internal static string Timestamp(DateTimeOffset value)
		=> value.ToString("yyyy-MM-dd'T'HH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture)
			+ (value.Offset == TimeSpan.Zero ? "Z" : value.ToString("zzz", CultureInfo.InvariantCulture));

	// The largest units first, without zero parts; what is below a millisecond is its fraction.
	internal static string Duration(long ticks)
	{
		if (ticks == 0)
		{
			return "0s";
		}

		StringBuilder text = new(ticks < 0 ? "-" : string.Empty);
		ulong left = ticks < 0 ? (ulong)-(ticks + 1) + 1 : (ulong)ticks;
		foreach ((long size, string unit) in (ReadOnlySpan<(long, string)>)[(TimeSpan.TicksPerDay, "d"), (TimeSpan.TicksPerHour, "h"), (TimeSpan.TicksPerMinute, "min"), (TimeSpan.TicksPerSecond, "s")])
		{
			ulong count = left / (ulong)size;
			if (count > 0)
			{
				text.Append(CultureInfo.InvariantCulture, $"{count}{unit}");
				left %= (ulong)size;
			}
		}

		if (left > 0)
		{
			decimal milliseconds = (decimal)left / TimeSpan.TicksPerMillisecond;
			text.Append(milliseconds.ToString("0.####", CultureInfo.InvariantCulture)).Append("ms");
		}

		return text.ToString();
	}
}
