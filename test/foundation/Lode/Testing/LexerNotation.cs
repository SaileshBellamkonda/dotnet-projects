// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Diagnostics;
using GoldBull.Lode.Reading;

namespace GoldBull.Lode.Testing;

/// <summary>
/// Writes the tokens of a document in a short notation of the tests.
/// </summary>
/// <remarks>
/// <para>
/// Punctuation and operators are written as they are, preceded by <c>_</c> when whitespace or a comment stands before
/// the token and by <c>|</c> when a line ending does. Words are <c>id:a</c> and <c>%lode</c>; literals are
/// <c>str:…</c>, <c>raw:…</c>, <c>multi:…</c>, <c>template:…</c>, <c>int:1</c>, <c>num:1.5</c>, <c>ticks:1</c>,
/// <c>date:…</c>, <c>time:…</c>, <c>ts:…</c> and <c>bytes:CAFE</c>.
/// </para>
/// </remarks>
internal static class LexerNotation
{
	/// <summary>Gets the tokens up to the end of the input or to the first error.</summary>
	/// <param name="utf8">The document.</param>
	/// <param name="createLimits">Creates the limits, or <see langword="null"/> for the defaults.</param>
	/// <returns>The tokens, separated by spaces; an error ends them as <c>!GBLD0101@1:4</c>.</returns>
	public static string Of(byte[] utf8, Func<LodeLimits>? createLimits = null)
	{
		LodeLimits limits = createLimits?.Invoke() ?? new LodeLimits();
		DiagnosticBag diagnostics = new(limits.MaxDiagnostics, source: null);
		Lexer lexer = new(utf8, limits, diagnostics);
		List<string> tokens = [];
		Token token = lexer.Next();
		while (token.Kind is not (TokenKind.EndOfInput or TokenKind.Error))
		{
			string before = token.LineBreakBefore ? "|" : token.SpaceBefore ? "_" : string.Empty;
			tokens.Add(before + Describe(lexer, utf8, token));
			token = lexer.Next();
		}

		tokens.AddRange(diagnostics.ToList().Select(static d => "!" + d.Code + "@" + d.Line.ToString(CultureInfo.InvariantCulture) + ":" + d.Column.ToString(CultureInfo.InvariantCulture)));
		return string.Join(' ', tokens);
	}

	/// <summary>Gets the tokens of a document given as text.</summary>
	/// <param name="text">The document.</param>
	/// <param name="createLimits">Creates the limits, or <see langword="null"/> for the defaults.</param>
	/// <returns>The notation.</returns>
	public static string Of(string text, Func<LodeLimits>? createLimits = null)
		=> Of(Encoding.UTF8.GetBytes(text), createLimits);

	private static T Cast<T>(Token token)
		=> Assert.IsType<T>(token.Value);

	private static string Describe(Lexer lexer, byte[] utf8, Token token)
		=> token.Kind switch
		{
			TokenKind.Identifier => "id:" + lexer.GetText(token),
			TokenKind.Directive => "%" + lexer.GetText(token),
			TokenKind.QuotedString => "str:" + lexer.GetText(token),
			TokenKind.RawString => "raw:" + lexer.GetText(token),
			TokenKind.MultilineString => "multi:" + lexer.GetText(token),
			TokenKind.TemplateString => "template:" + lexer.GetText(token),
			TokenKind.Integer => "int:" + Convert.ToString(token.Value, CultureInfo.InvariantCulture),
			TokenKind.Number => "num:" + token.Value,
			TokenKind.Duration => "ticks:" + Cast<TimeSpan>(token).Ticks.ToString(CultureInfo.InvariantCulture),
			TokenKind.Date => "date:" + Cast<DateOnly>(token).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
			TokenKind.Time => "time:" + Cast<TimeOnly>(token).ToString("HH:mm:ss.fffffff", CultureInfo.InvariantCulture),
			TokenKind.Timestamp => "ts:" + Cast<DateTimeOffset>(token).ToString("yyyy-MM-dd'T'HH:mm:ss.fffffffzzz", CultureInfo.InvariantCulture),
			TokenKind.Bytes => "bytes:" + Convert.ToHexString(Cast<byte[]>(token)),
			_ => Encoding.UTF8.GetString(utf8, token.Start.Offset, token.End - token.Start.Offset),
		};
}
