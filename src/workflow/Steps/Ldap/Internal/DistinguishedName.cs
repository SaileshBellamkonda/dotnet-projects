// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.Workflow.Steps.Ldap.Internal;

/// <summary>A distinguished name, read by RFC 4514 into its components.</summary>
/// <remarks>
/// Containment is judged by components, never by the text, and <see cref="ToString"/> writes the name again from them. What the server gets is
/// therefore what was judged, whatever a server would have made of the text of the caller.
/// </remarks>
internal sealed class DistinguishedName
{
	private const string INVALID = "A distinguished name is not one of RFC 4514 with attribute names, not OIDs or encoded values.";
	private const string ESCAPABLE = " \"#+,;<=>\\";
	private const int MAX_LENGTH = 2048;

	private static readonly UTF8Encoding _utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

	private readonly List<List<(string Type, string Value)>> _names;

	private DistinguishedName(List<List<(string Type, string Value)>> names) => _names = names;

	/// <summary>Gets the number of relative names.</summary>
	public int Depth => _names.Count;

	/// <summary>Gets the attribute names of the first relative name.</summary>
	public IEnumerable<string> LeafTypes => _names[0].Select(static part => part.Type);

	/// <summary>Gets the first relative name, written again.</summary>
	public string Leaf => Write(_names[0]);

	/// <summary>Gets the name without its first relative name; only for a name of two or more.</summary>
	public DistinguishedName Parent => new(_names[1..]);

	public static DistinguishedName Parse(string text)
	{
		if (string.IsNullOrEmpty(text) || text.Length > MAX_LENGTH)
		{
			throw new FormatException(INVALID);
		}

		List<List<(string, string)>> names = [];
		List<(string, string)> current = [];
		int position = 0;
		while (true)
		{
			int equals = text.IndexOf('=', position);
			if (equals < 0)
			{
				throw new FormatException(INVALID);
			}

			string type = text[position..equals].Trim(' ');
			if (!LdapAttributes.IsName(type))
			{
				throw new FormatException(INVALID);
			}

			position = equals + 1;
			current.Add((type, ReadValue(text, ref position)));
			char separator = position < text.Length ? text[position++] : '\0';
			if (separator == '+')
			{
				continue;
			}

			names.Add(current);
			if (separator != ',')
			{
				return new DistinguishedName(names);
			}

			current = [];
		}
	}

	/// <summary>Says whether this name is the other one or lies below it.</summary>
	public bool IsWithin(DistinguishedName other)
		=> Depth >= other.Depth && other._names.Index().All(entry => Same(_names[Depth - other.Depth + entry.Index], entry.Item));

	/// <summary>Says whether both name the same entry.</summary>
	public bool Matches(DistinguishedName other) => Depth == other.Depth && IsWithin(other);

	public override string ToString() => string.Join(',', _names.Select(Write));

	private static bool Same(List<(string Type, string Value)> first, List<(string Type, string Value)> second)
		=> first.Count == second.Count && first.All(part => second.Any(other => EqualAscii(part.Type, other.Type) && EqualAscii(part.Value, other.Value)));

	// ASCII letters only: .NET folds more, such as a long s into S, and a directory could take those for two entries
	private static bool EqualAscii(string first, string second)
		=> first.Length == second.Length && first.Zip(second).All(static pair => pair.First == pair.Second
			|| (char.IsAscii(pair.First) && char.IsAscii(pair.Second) && char.ToLowerInvariant(pair.First) == char.ToLowerInvariant(pair.Second)));

	// Reads to the next separator. Spaces around a value count only where they are escaped.
	private static string ReadValue(string text, ref int position)
	{
		List<byte> bytes = [];
		int significant = 0;
		while (position < text.Length && text[position] == ' ')
		{
			position++;
		}

		bool first = true;
		Span<byte> encoded = stackalloc byte[4];
		while (position < text.Length && text[position] is not (',' or '+'))
		{
			char character = text[position];
			bool escaped = character == '\\';
			if (escaped)
			{
				position++;
				if (position + 1 < text.Length && char.IsAsciiHexDigit(text[position]) && char.IsAsciiHexDigit(text[position + 1]))
				{
					bytes.Add(Convert.FromHexString(text.AsSpan(position, 2))[0]);
					position += 2;
					significant = bytes.Count;
					first = false;
					continue;
				}

				if (position >= text.Length || !ESCAPABLE.Contains(text[position], StringComparison.Ordinal))
				{
					throw new FormatException(INVALID);
				}
			}
			else if (character is '"' or ';' or '<' or '>' or '\0' || (first && character == '#'))
			{
				throw new FormatException(INVALID);
			}

			if (Rune.DecodeFromUtf16(text.AsSpan(position), out Rune rune, out int read) != System.Buffers.OperationStatus.Done)
			{
				throw new FormatException(INVALID);
			}

			bytes.AddRange(encoded[..rune.EncodeToUtf8(encoded)]);
			position += read;
			first = false;
			if (escaped || rune.Value != ' ')
			{
				significant = bytes.Count;
			}
		}

		if (significant == 0 || bytes.Take(significant).Contains((byte)0))
		{
			throw new FormatException(INVALID);
		}

		try
		{
			return _utf8.GetString([.. bytes], 0, significant);
		}
		catch (DecoderFallbackException)
		{
			throw new FormatException(INVALID);
		}
	}

	private static string Write(List<(string Type, string Value)> name)
		=> string.Join('+', name.Select(static part => part.Type + "=" + Escape(part.Value)));

	private static string Escape(string value)
	{
		StringBuilder text = new(value.Length);
		for (int index = 0; index < value.Length; index++)
		{
			char character = value[index];
			if (char.IsControl(character) && character < 0x80)
			{
				_ = text.Append(CultureInfo.InvariantCulture, $"\\{(int)character:X2}");
				continue;
			}

			if (character is '"' or '+' or ',' or ';' or '<' or '>' or '\\'
				|| (character == '#' && index == 0) || (character == ' ' && (index == 0 || index == value.Length - 1)))
			{
				_ = text.Append('\\');
			}

			_ = text.Append(character);
		}

		return text.ToString();
	}
}
