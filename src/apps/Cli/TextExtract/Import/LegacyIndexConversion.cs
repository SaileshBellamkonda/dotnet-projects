// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text;

using GoldBull.TextExtract.Reading;

namespace GoldBull.Apps.Cli.TextExtract.Import;

/// <summary>
/// Converts one legacy index: copies its comments and blank lines, drops the column header and turns each entry into a
/// catalog <c>entry</c> line, then verifies the produced text with the engine's catalog reader.
/// </summary>
/// <remarks>
/// <para>
/// The first line that is neither blank nor a comment is always taken for the column header: when it is not one it is
/// reported and consumed. A legacy line yields at most one error. The informational diagnostics of an entry are produced
/// only for an entry that passes every check.
/// </para>
/// </remarks>
internal static class LegacyIndexConversion
{
	private const string HEADER = "Template,Hostname,Platform,Command";
	private const string TEMPLATE_SUFFIX = ".textfsm";
	private const string PLATFORM = "platform";
	private const string COMMAND = "command";

	/// <summary>
	/// Converts a legacy index.
	/// </summary>
	/// <param name="legacyIndex">The legacy text.</param>
	/// <param name="options">The validated options.</param>
	/// <returns>The result of the conversion.</returns>
	internal static ImportResult Convert(string legacyIndex, ImportOptions options)
	{
		if (legacyIndex.Length > options.CatalogLimits.MaxCatalogChars)
		{
			Diagnostic tooLarge = DiagnosticFactory.TextTooLarge(legacyIndex.Length, options.CatalogLimits.MaxCatalogChars);
			return new ImportResult(null, Array.AsReadOnly<Diagnostic>([tooLarge]));
		}

		DiagnosticBag diagnostics = new();
		StringBuilder output = new();
		LegacyNotice.Append(output, options, LegacyNotice.CATALOG_SYNTAX);
		output.Append("catalog 1\n\n");

		List<string> lines = LegacyText.SplitLines(legacyIndex);
		bool headerSeen = false;
		for (int i = 0; i < lines.Count; i++)
		{
			string line = lines[i];
			int first = LegacyText.FirstNonBlank(line);
			if (first < 0)
			{
				output.Append('\n');
			}
			else if (line[first] == '#')
			{
				output.Append(line.Trim(' ', '\t')).Append('\n');
			}
			else if (!headerSeen)
			{
				headerSeen = true;
				if (!IsColumnHeader(line))
				{
					diagnostics.Add(LegacyDiagnosticFactory.IndexHeaderMissing(i + 1));
				}
			}
			else
			{
				ConvertEntry(line, i + 1, output, diagnostics);
			}
		}

		if (!headerSeen)
		{
			diagnostics.Add(LegacyDiagnosticFactory.IndexHeaderMissing(1));
		}

		IReadOnlyList<Diagnostic> own = diagnostics.ToSortedList();
		if (diagnostics.HasErrors)
		{
			return new ImportResult(null, own);
		}

		string produced = output.ToString();
		CatalogParseResult parsed = TemplateCatalog.Parse(produced, options.CatalogLimits);
		Diagnostic[] all = [.. own, .. parsed.Diagnostics];
		return new ImportResult(parsed.Succeeded ? produced : null, Array.AsReadOnly(all));
	}

	private static bool IsColumnHeader(string line)
	{
		StringBuilder compact = new(line.Length);
		foreach (char c in line)
		{
			if (!LegacyText.IsBlank(c))
			{
				compact.Append(c);
			}
		}

		return string.Equals(compact.ToString(), HEADER, StringComparison.OrdinalIgnoreCase);
	}

	private static void ConvertEntry(string line, int lineNumber, StringBuilder output, DiagnosticBag diagnostics)
	{
		if (!TrySplitFields(line, out string[]? fields))
		{
			diagnostics.Add(LegacyDiagnosticFactory.MalformedIndexEntry(lineNumber));
			return;
		}

		List<string> names = [];
		foreach (string element in fields[0].Split(':'))
		{
			string name = element.EndsWith(TEMPLATE_SUFFIX, StringComparison.Ordinal)
				? element.Substring(0, element.Length - TEMPLATE_SUFFIX.Length)
				: element;
			if (!NameRules.IsValidTemplateName(name))
			{
				diagnostics.Add(LegacyDiagnosticFactory.InvalidIndexTemplateName(lineNumber, name));
				return;
			}

			names.Add(name);
		}

		if (fields[1] is not (".*" or ".*^"))
		{
			diagnostics.Add(LegacyDiagnosticFactory.UnsupportedHostname(lineNumber, fields[1]));
			return;
		}

		if (!LegacyCompletionExpander.TryExpand(fields[3], out string? command))
		{
			diagnostics.Add(LegacyDiagnosticFactory.InvalidCompletion(lineNumber));
			return;
		}

		LegacyTranslation platform = LegacyPatternScanner.Translate(fields[2], LegacyPatternMode.Index, null);
		if (platform.Construct is not null)
		{
			diagnostics.Add(LegacyDiagnosticFactory.UntranslatableIndexPattern(lineNumber, PLATFORM, platform.Construct));
			return;
		}

		LegacyTranslation translatedCommand = LegacyPatternScanner.Translate(command, LegacyPatternMode.Index, null);
		if (translatedCommand.Construct is not null)
		{
			diagnostics.Add(LegacyDiagnosticFactory.UntranslatableIndexPattern(lineNumber, COMMAND, translatedCommand.Construct));
			return;
		}

		foreach (string digits in platform.BraceRewrites)
		{
			diagnostics.Add(LegacyDiagnosticFactory.BraceRewritten(lineNumber, digits));
		}

		foreach (string digits in translatedCommand.BraceRewrites)
		{
			diagnostics.Add(LegacyDiagnosticFactory.BraceRewritten(lineNumber, digits));
		}

		output.Append("entry ")
			.Append(LegacyLiteral.Pattern(platform.Text)).Append(' ')
			.Append(LegacyLiteral.Pattern(translatedCommand.Text))
			.Append(" uses ").AppendJoin(", ", names).Append('\n');
	}

	private static bool TrySplitFields(string line, [NotNullWhen(true)] out string[]? fields)
	{
		fields = null;
		int first = line.IndexOf(',', StringComparison.Ordinal);
		int second = first < 0 ? -1 : line.IndexOf(',', first + 1);
		int third = second < 0 ? -1 : line.IndexOf(',', second + 1);
		if (third < 0)
		{
			return false;
		}

		string[] parts =
		[
			line.Substring(0, first).Trim(' ', '\t'),
			line.Substring(first + 1, second - first - 1).Trim(' ', '\t'),
			line.Substring(second + 1, third - second - 1).Trim(' ', '\t'),
			line.Substring(third + 1).Trim(' ', '\t'),
		];
		foreach (string part in parts)
		{
			if (part.Length == 0)
			{
				return false;
			}
		}

		fields = parts;
		return true;
	}
}
