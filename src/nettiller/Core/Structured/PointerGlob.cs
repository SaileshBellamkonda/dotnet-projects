// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Structured;

/// <summary>
/// A pointer glob: an RFC 6901 pointer in which a token that is exactly <c>*</c> matches one token and a token that is exactly <c>**</c> matches zero or more tokens.
/// </summary>
internal sealed class PointerGlob
{
	private readonly GlobToken[] _tokens;

	private PointerGlob(string text, GlobToken[] tokens)
	{
		Text = text;
		_tokens = tokens;
		LiteralCount = tokens.Count(static token => token.Kind == GlobTokenKind.Literal);
	}

	private enum GlobTokenKind : byte
	{
		Literal,
		One,
		Many,
	}

	/// <summary>Gets the glob as written.</summary>
	public string Text { get; }

	/// <summary>Gets the number of tokens that are not wildcards.</summary>
	public int LiteralCount { get; }

	/// <summary>Parses a glob.</summary>
	/// <param name="text">The glob.</param>
	/// <param name="glob">The parsed glob, when the text is valid.</param>
	/// <returns><see langword="false"/> when the text is not a pointer.</returns>
	public static bool TryParse(string text, [NotNullWhen(true)] out PointerGlob? glob)
	{
		glob = null;
		if (text.Length == 0)
		{
			glob = new PointerGlob(text, []);
			return true;
		}

		if (text[0] != '/')
		{
			return false;
		}

		string[] raw = text[1..].Split('/');
		GlobToken[] tokens = new GlobToken[raw.Length];
		for (int i = 0; i < raw.Length; i++)
		{
			if (raw[i] == "*")
			{
				tokens[i] = new GlobToken(GlobTokenKind.One, string.Empty);
			}
			else if (raw[i] == "**")
			{
				tokens[i] = new GlobToken(GlobTokenKind.Many, string.Empty);
			}
			else if (JsonPointers.TryUnescape(raw[i], out string literal))
			{
				tokens[i] = new GlobToken(GlobTokenKind.Literal, literal);
			}
			else
			{
				return false;
			}
		}

		glob = new PointerGlob(text, tokens);
		return true;
	}

	/// <summary>Determines whether the glob matches a whole pointer.</summary>
	/// <param name="path">The unescaped tokens of the pointer.</param>
	/// <returns><see langword="true"/> when the glob matches the pointer from its first to its last token.</returns>
	public bool IsMatch(IReadOnlyList<string> path)
	{
		int pathIndex = 0;
		int globIndex = 0;
		int manyGlob = -1;
		int manyPath = 0;
		while (pathIndex < path.Count)
		{
			if (globIndex < _tokens.Length && _tokens[globIndex].Kind == GlobTokenKind.Many)
			{
				manyGlob = globIndex;
				manyPath = pathIndex;
				globIndex++;
			}
			else if (globIndex < _tokens.Length && Matches(_tokens[globIndex], path[pathIndex]))
			{
				globIndex++;
				pathIndex++;
			}
			else if (manyGlob >= 0)
			{
				manyPath++;
				pathIndex = manyPath;
				globIndex = manyGlob + 1;
			}
			else
			{
				return false;
			}
		}

		while (globIndex < _tokens.Length && _tokens[globIndex].Kind == GlobTokenKind.Many)
		{
			globIndex++;
		}

		return globIndex == _tokens.Length;
	}

	private static bool Matches(GlobToken token, string pathToken) =>
		token.Kind == GlobTokenKind.One || string.Equals(token.Literal, pathToken, StringComparison.Ordinal);

	private readonly record struct GlobToken(GlobTokenKind Kind, string Literal);
}
