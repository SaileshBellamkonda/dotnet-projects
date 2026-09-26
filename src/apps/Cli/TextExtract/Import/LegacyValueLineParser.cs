// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text;

using GoldBull.TextExtract.Reading;

namespace GoldBull.Apps.Cli.TextExtract.Import;

/// <summary>
/// Converts a Value line of a legacy template into a <c>field</c> line.
/// </summary>
/// <remarks>
/// <para>
/// The checks are made in a fixed order and only the first failure is reported: the place, the shape, the options, the
/// regular expression, the name and the translatability. A Value line that passes every check is recorded in the value
/// table and yields the informational diagnostics of its line; a line that fails yields one error and, when its name
/// could be read, remembers the name as rejected.
/// </para>
/// </remarks>
internal static class LegacyValueLineParser
{
	private const int MAX_NAME_CHARS = 64;
	private const string VALUE_KEYWORD = "Value";
	private const string LIST_OPTION = "List";

	/// <summary>
	/// Converts one Value line.
	/// </summary>
	/// <param name="line">The legacy line, which starts with <c>Value</c> in column 1.</param>
	/// <param name="lineNumber">The 1-based number of the line.</param>
	/// <param name="afterState">Whether a state header came before the line.</param>
	/// <param name="values">The values declared so far; updated.</param>
	/// <param name="diagnostics">The collection that receives the diagnostics of the line.</param>
	/// <returns>The <c>field</c> line, or <see langword="null"/> when the line was rejected.</returns>
	internal static string? Convert(string line, int lineNumber, bool afterState, LegacyValueTable values, DiagnosticBag diagnostics)
	{
		if (afterState)
		{
			diagnostics.Add(LegacyDiagnosticFactory.ValueAfterState(lineNumber));
			return null;
		}

		if (!TryCut(line, out string? optionsWord, out string name, out string regex))
		{
			diagnostics.Add(LegacyDiagnosticFactory.MalformedValue(lineNumber));
			return null;
		}

		List<string> options = [];
		if (optionsWord is not null && !TryReadOptions(optionsWord, lineNumber, options, diagnostics))
		{
			values.Reject(name);
			return null;
		}

		if (!TrySplitRegex(regex, out string? body, out string? suffix))
		{
			diagnostics.Add(LegacyDiagnosticFactory.InvalidValueRegex(lineNumber));
			values.Reject(name);
			return null;
		}

		if (!NameRules.IsValidFieldName(name, MAX_NAME_CHARS) || Keywords.IsReserved(name))
		{
			diagnostics.Add(LegacyDiagnosticFactory.InvalidValueName(lineNumber, name));
			values.Reject(name);
			return null;
		}

		if (values.ContainsIgnoringCase(name))
		{
			diagnostics.Add(LegacyDiagnosticFactory.DuplicateValue(lineNumber, name));
			return null;
		}

		LegacyTranslation translatedBody = LegacyPatternScanner.Translate(body, LegacyPatternMode.Value, null);
		LegacyTranslation translatedSuffix = LegacyPatternScanner.Translate(suffix, LegacyPatternMode.Value, null);
		string? construct = translatedBody.Construct ?? translatedSuffix.Construct;
		if (construct is not null)
		{
			diagnostics.Add(LegacyDiagnosticFactory.UntranslatablePattern(lineNumber, construct));
			values.Reject(name);
			return null;
		}

		values.Accept(new LegacyValue(name, translatedSuffix.Text));
		foreach (string digits in translatedBody.BraceRewrites)
		{
			diagnostics.Add(LegacyDiagnosticFactory.BraceRewritten(lineNumber, digits));
		}

		foreach (string digits in translatedSuffix.BraceRewrites)
		{
			diagnostics.Add(LegacyDiagnosticFactory.BraceRewritten(lineNumber, digits));
		}

		if (suffix.Length > 0)
		{
			diagnostics.Add(LegacyDiagnosticFactory.ValueSuffixRepeated(lineNumber, name));
		}

		return WriteField(name, translatedBody.Text, options);
	}

	private static string WriteField(string name, string body, List<string> options)
	{
		StringBuilder field = new StringBuilder("field ").Append(name).Append(' ').Append(LegacyLiteral.Pattern(body));
		bool collects = false;
		foreach (string option in options)
		{
			field.Append(' ').Append(option switch
			{
				"Filldown" => "carry",
				"Fillup" => "backfill",
				"Key" => "key",
				"Required" => "required",
				_ => "collect",
			});
			collects |= option == LIST_OPTION;
		}

		if (collects)
		{
			field.Append(" placeholder \"None\"");
		}

		return field.ToString();
	}

	private static bool TryCut(string line, out string? optionsWord, out string name, out string regex)
	{
		optionsWord = null;
		name = string.Empty;
		regex = string.Empty;

		List<string> words = [];
		int index = VALUE_KEYWORD.Length;
		int regexStart = -1;
		while (true)
		{
			while (index < line.Length && LegacyText.IsBlank(line[index]))
			{
				index++;
			}

			if (index >= line.Length)
			{
				break;
			}

			if (line[index] == '(')
			{
				regexStart = index;
				break;
			}

			int start = index;
			while (index < line.Length && !LegacyText.IsBlank(line[index]))
			{
				index++;
			}

			words.Add(line.Substring(start, index - start));
		}

		if (regexStart < 0 || words.Count is < 1 or > 2)
		{
			return false;
		}

		regex = line.Substring(regexStart).TrimEnd(' ', '\t');
		name = words[^1];
		optionsWord = words.Count == 2 ? words[0] : null;
		return true;
	}

	private static bool TryReadOptions(string optionsWord, int lineNumber, List<string> options, DiagnosticBag diagnostics)
	{
		string[] parts = optionsWord.Split(',');
		foreach (string part in parts)
		{
			if (part is not ("Filldown" or "Fillup" or "Key" or "List" or "Required"))
			{
				diagnostics.Add(LegacyDiagnosticFactory.UnknownValueOption(lineNumber, part));
				return false;
			}
		}

		foreach (string part in parts)
		{
			if (options.Contains(part))
			{
				diagnostics.Add(LegacyDiagnosticFactory.DuplicateValueOption(lineNumber, part));
				return false;
			}

			options.Add(part);
		}

		return true;
	}

	private static bool TrySplitRegex(string regex, [NotNullWhen(true)] out string? body, [NotNullWhen(true)] out string? suffix)
	{
		body = null;
		suffix = null;
		if (regex.Length < 2 || regex[^1] != ')' || regex[1] == '?')
		{
			return false;
		}

		int close = FindGroupEnd(regex);
		if (close < 0)
		{
			return false;
		}

		body = regex.Substring(1, close - 1);
		suffix = regex.Substring(close + 1);
		return true;
	}

	private static int FindGroupEnd(string regex)
	{
		int depth = 0;
		int index = 0;
		while (index < regex.Length)
		{
			char c = regex[index];
			if (c == '\\')
			{
				index += 2;
			}
			else if (c == '[')
			{
				index = PatternSyntax.SkipCharacterClass(regex, index);
			}
			else
			{
				index++;
				if (c == '(')
				{
					depth++;
				}
				else if (c == ')')
				{
					depth--;
					if (depth == 0)
					{
						return index - 1;
					}
				}
			}
		}

		return -1;
	}
}
