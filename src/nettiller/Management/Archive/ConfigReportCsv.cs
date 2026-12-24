// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

namespace GoldBull.NetTiller.Management.Archive;

/// <summary>
/// Writes a value as one field of a CSV report that is opened in a spreadsheet.
/// </summary>
/// <remarks>Device names, keys and the text of a device are not trusted, and a spreadsheet runs a field that looks like a formula.</remarks>
public static class ConfigReportCsv
{
	// The characters that start a formula, their full width forms and the control characters that a spreadsheet drops before it looks.
	private const string FORMULA_STARTS = "=+-@\t\r\n\uFF1D\uFF0B\uFF0D\uFF20";

	// The semicolon is the separator of some locales.
	private static readonly SearchValues<char> _quoted = SearchValues.Create(",;\"\r\n\t");

	/// <summary>Gets a value as a CSV field.</summary>
	/// <param name="value">The value.</param>
	/// <returns>
	/// The field: a value whose first character, or first character that is shown, starts a formula gets an apostrophe in front, and a value that holds a separator,
	/// a quote or a line end is quoted. A <see langword="null"/> value is an empty field.
	/// </returns>
	public static string Field(string? value)
	{
		if (string.IsNullOrEmpty(value))
		{
			return string.Empty;
		}

		string safe = StartsLikeAFormula(value) ? "'" + value : value;

		return safe.AsSpan().ContainsAny(_quoted) ? "\"" + safe.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"" : safe;
	}

	// A spreadsheet can also drop leading spaces and characters that are not shown before it looks, so the first character that is shown is tested too.
	private static bool StartsLikeAFormula(string value)
	{
		if (FORMULA_STARTS.Contains(value[0], StringComparison.Ordinal))
		{
			return true;
		}

		foreach (char character in value)
		{
			if (!char.IsWhiteSpace(character) && !char.IsControl(character) && char.GetUnicodeCategory(character) != UnicodeCategory.Format)
			{
				return FORMULA_STARTS.Contains(character, StringComparison.Ordinal);
			}
		}

		return false;
	}
}
