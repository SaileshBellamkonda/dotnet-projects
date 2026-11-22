// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract.Harness;

/// <summary>
/// Shared helpers of the tests of the importer: normalising the text of a raw string literal, formatting a number and looking a
/// culture up.
/// </summary>
/// <remarks>
/// Template and input text is written as raw string literals in the test files, and the files have CR LF line endings, so every
/// such text goes through <see cref="Fence(string)"/>, which turns line endings into LF and ends the text with one.
/// </remarks>
internal static class ExtractionSupport
{
	/// <summary>Replaces every CR LF of a text by LF, leaving any other character alone.</summary>
	/// <param name="raw">The text.</param>
	/// <returns>The text with LF line endings.</returns>
	internal static string Lf(string raw)
	{
		ArgumentNullException.ThrowIfNull(raw);
		return raw.Replace("\r\n", "\n", StringComparison.Ordinal);
	}

	/// <summary>The text of a fence: line endings as LF, and a final LF (added when missing).</summary>
	/// <param name="raw">The text of the fence, as written in a raw string literal.</param>
	/// <returns>The text.</returns>
	internal static string Fence(string raw)
	{
		string text = Lf(raw);
		return text.EndsWith('\n') ? text : text + "\n";
	}

	/// <summary>Formats an integer with the invariant culture.</summary>
	/// <param name="value">The value.</param>
	/// <returns>The text.</returns>
	internal static string Inv(long value)
	{
		return value.ToString(CultureInfo.InvariantCulture);
	}

	/// <summary>Looks a culture up by name, answering the invariant culture when the platform does not provide it.</summary>
	/// <param name="name">The culture name.</param>
	/// <returns>The culture.</returns>
	internal static CultureInfo CultureOrInvariant(string name)
	{
		ArgumentNullException.ThrowIfNull(name);
		try
		{
			return CultureInfo.GetCultureInfo(name);
		}
		catch (CultureNotFoundException)
		{
			return CultureInfo.InvariantCulture;
		}
	}
}
