// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Structured;

/// <summary>
/// Escaping and parsing of RFC 6901 pointer tokens.
/// </summary>
internal static class JsonPointers
{
	/// <summary>Escapes a token: a tilde becomes <c>~0</c> and a slash <c>~1</c>.</summary>
	/// <param name="token">The raw token.</param>
	/// <returns>The escaped token.</returns>
	public static string Escape(string token)
	{
		if (token.AsSpan().IndexOfAny('~', '/') < 0)
		{
			return token;
		}

		return token.Replace("~", "~0", StringComparison.Ordinal).Replace("/", "~1", StringComparison.Ordinal);
	}

	/// <summary>Reverses <see cref="Escape(string)"/>.</summary>
	/// <param name="token">The escaped token.</param>
	/// <param name="value">The raw token, when the escaping is valid.</param>
	/// <returns><see langword="false"/> when a tilde is not followed by <c>0</c> or <c>1</c>.</returns>
	public static bool TryUnescape(string token, out string value)
	{
		if (!token.Contains('~', StringComparison.Ordinal))
		{
			value = token;
			return true;
		}

		StringBuilder builder = new(token.Length);
		for (int i = 0; i < token.Length; i++)
		{
			char c = token[i];
			if (c != '~')
			{
				builder.Append(c);
				continue;
			}

			i++;
			if (i >= token.Length || token[i] is not ('0' or '1'))
			{
				value = string.Empty;
				return false;
			}

			builder.Append(token[i] == '0' ? '~' : '/');
		}

		value = builder.ToString();
		return true;
	}

	/// <summary>Splits a pointer into its unescaped tokens.</summary>
	/// <param name="pointer">The pointer: the empty text, or tokens that each start with a slash.</param>
	/// <param name="tokens">The unescaped tokens, when the pointer is valid.</param>
	/// <returns><see langword="false"/> when the pointer does not start with a slash or has an invalid escape.</returns>
	public static bool TryParse(string pointer, out string[] tokens)
	{
		if (pointer.Length == 0)
		{
			tokens = [];
			return true;
		}

		if (pointer[0] != '/')
		{
			tokens = [];
			return false;
		}

		string[] raw = pointer[1..].Split('/');
		tokens = new string[raw.Length];
		for (int i = 0; i < raw.Length; i++)
		{
			if (!TryUnescape(raw[i], out tokens[i]))
			{
				tokens = [];
				return false;
			}
		}

		return true;
	}
}
