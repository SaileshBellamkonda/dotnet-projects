// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.NetTiller.Core.Operations;

/// <summary>
/// Builds and checks the canonical one-line summary of an intent: <c>&lt;protocol&gt; &lt;verb&gt; [target] [key=value ...]</c>.
/// </summary>
/// <remarks>
/// <para>
/// A target is a path, an identifier or a URL without a query string, a fragment or user information. A parameter is a small value that is no secret: the helper does not redact, so a package redacts a value before it passes it.
/// </para>
/// </remarks>
[Experimental("GBNP0003", Message = "The operation runner is experimental: it has no protocol package yet and may change in a minor release.")]
public static class DeviceIntentText
{
	private const string SCHEME_SEPARATOR = "://";

	/// <summary>Builds the summary.</summary>
	/// <param name="protocol">The key of the protocol.</param>
	/// <param name="verb">The verb of the package: lower-case ASCII letters, digits and hyphens, starting with a letter.</param>
	/// <param name="target">What the verb applies to, or <see langword="null"/>. It holds no space, quote, query string, fragment or user information, and it does not look like a parameter.</param>
	/// <param name="parameters">The parameters in the order they appear. A name is lower-case ASCII letters, digits and hyphens; a value is not empty and holds no control character.</param>
	/// <returns>The line. Characters outside ASCII, and in a value also space, quotes, equals and percent, are percent-encoded.</returns>
	/// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">A part breaks a rule, or the line is longer than 2,048 characters. The message quotes nothing.</exception>
	public static string Create(string protocol, string verb, string? target = null, params (string Key, string Value)[] parameters)
	{
		ArgumentNullException.ThrowIfNull(protocol);
		ArgumentNullException.ThrowIfNull(verb);
		ArgumentNullException.ThrowIfNull(parameters);

		return TryCreate(protocol, verb, target, out string? text, parameters)
			? text
			: throw new ArgumentException("The parts do not make an intent: a protocol key, a lower-case verb, a plain target and named parameters, at most 2048 characters in all.");
	}

	/// <summary>Builds the summary when the parts allow it.</summary>
	/// <param name="protocol">The key of the protocol.</param>
	/// <param name="verb">The verb.</param>
	/// <param name="target">What the verb applies to, or <see langword="null"/>.</param>
	/// <param name="text">The line, or <see langword="null"/> when a part breaks a rule.</param>
	/// <param name="parameters">The parameters.</param>
	/// <returns><see langword="true"/> when the line was built; see <see cref="Create"/> for the rules.</returns>
	public static bool TryCreate(string protocol, string verb, string? target, [NotNullWhen(true)] out string? text, params (string Key, string Value)[] parameters)
	{
		text = null;
		if (parameters is null || verb is null || !ProtocolKeys.IsValid(protocol) || !IsWord(verb) || (target is not null && !IsTarget(target)))
		{
			return false;
		}

		StringBuilder line = new StringBuilder(protocol).Append(' ').Append(verb);
		if (target is not null)
		{
			_ = line.Append(' ');
			Encode(line, target, inValue: false);
		}

		foreach ((string key, string value) in parameters)
		{
			if (!IsName(key) || string.IsNullOrEmpty(value) || value.Any(char.IsControl))
			{
				return false;
			}

			_ = line.Append(' ').Append(key).Append('=');
			Encode(line, value, inValue: true);
		}

		if (line.Length > OperationText.MAX_LENGTH)
		{
			return false;
		}

		text = line.ToString();
		return true;
	}

	/// <summary>Says whether a line has the canonical shape.</summary>
	/// <param name="text">The line.</param>
	/// <returns><see langword="true"/> when <see cref="Create"/> could have built it.</returns>
	public static bool IsValid([NotNullWhen(true)] string? text)
	{
		if (!OperationText.IsLine(text) || !Ascii.IsValid(text))
		{
			return false;
		}

		string[] parts = text.Split(' ');
		if (parts.Length < 2 || !ProtocolKeys.IsValid(parts[0]) || !IsWord(parts[1]))
		{
			return false;
		}

		// The one part that is not a parameter is the target, and it comes first.
		int index = parts.Length > 2 && IsTarget(parts[2]) ? 3 : 2;
		for (; index < parts.Length; index++)
		{
			int equals = parts[index].IndexOf('=', StringComparison.Ordinal);
			if (equals < 1 || !IsName(parts[index][..equals]) || !IsEncodedValue(parts[index].AsSpan(equals + 1)))
			{
				return false;
			}
		}

		return true;
	}

	private static bool IsName(string? name) => !string.IsNullOrEmpty(name) && name.All(static character => char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character) || character == '-');

	private static bool IsWord(string? verb) => IsName(verb) && char.IsAsciiLetterLower(verb![0]);

	private static bool IsTarget(string target)
	{
		if (target.Length == 0 || target.Any(static character => char.IsControl(character) || char.IsWhiteSpace(character) || character is '?' or '#' or '"'))
		{
			return false;
		}

		// A target whose start reads as name= would be taken for a parameter.
		int equals = target.IndexOf('=', StringComparison.Ordinal);
		if (equals > 0 && IsName(target[..equals]))
		{
			return false;
		}

		int scheme = target.IndexOf(SCHEME_SEPARATOR, StringComparison.Ordinal);
		if (scheme < 0)
		{
			return true;
		}

		ReadOnlySpan<char> rest = target.AsSpan(scheme + SCHEME_SEPARATOR.Length);
		int path = rest.IndexOf('/');
		return !(path < 0 ? rest : rest[..path]).Contains('@');
	}

	private static bool IsEncodedValue(ReadOnlySpan<char> value)
	{
		if (value.IsEmpty)
		{
			return false;
		}

		for (int index = 0; index < value.Length; index++)
		{
			if (value[index] is '=' or '"' or '\'')
			{
				return false;
			}

			if (value[index] == '%' && (index + 2 >= value.Length || !char.IsAsciiHexDigit(value[index + 1]) || !char.IsAsciiHexDigit(value[index + 2])))
			{
				return false;
			}
		}

		return true;
	}

	private static void Encode(StringBuilder line, string text, bool inValue)
	{
		Span<byte> bytes = stackalloc byte[4];
		foreach (Rune rune in text.EnumerateRunes())
		{
			if (rune.IsAscii && !(inValue && rune.Value is ' ' or '"' or '\'' or '=' or '%'))
			{
				_ = line.Append((char)rune.Value);
				continue;
			}

			int length = rune.EncodeToUtf8(bytes);
			for (int index = 0; index < length; index++)
			{
				_ = line.Append('%').Append(bytes[index].ToString("X2", CultureInfo.InvariantCulture));
			}
		}
	}
}
