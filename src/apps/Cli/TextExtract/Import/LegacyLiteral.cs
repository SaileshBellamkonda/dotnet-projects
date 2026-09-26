// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract.Import;

/// <summary>
/// Writes pattern literals and string literals of the TextExtract syntax.
/// </summary>
internal static class LegacyLiteral
{
	/// <summary>
	/// Writes a pattern literal: the text between backticks, a backtick inside it written twice.
	/// </summary>
	/// <param name="pattern">The decoded pattern text.</param>
	/// <returns>The literal with its delimiters.</returns>
	internal static string Pattern(string pattern) => "`" + pattern.Replace("`", "``", StringComparison.Ordinal) + "`";

	/// <summary>
	/// Writes a string literal: the text between double quotes, a backslash or a double quote written with a backslash
	/// before it.
	/// </summary>
	/// <param name="text">The decoded text.</param>
	/// <returns>The literal with its delimiters.</returns>
	internal static string Text(string text) =>
		"\"" + text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";
}
