// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Reading;

namespace GoldBull.Apps.Cli.TextExtract.Import;

/// <summary>
/// Converts a rule line of a legacy template into a <c>match</c> line.
/// </summary>
/// <remarks>
/// <para>
/// The caller has already checked the place of the line and its state. The checks made here are, in order: the shape,
/// the arrow, the action and the pattern; only the first failure is reported. The warning for an arrow that stays
/// pattern text is added at the arrow check and kept whatever the later checks find; the informational diagnostics are
/// added only for a line that passes every check.
/// </para>
/// </remarks>
internal static class LegacyRuleLineParser
{
	private const string ARROW = "->";

	/// <summary>
	/// Converts one rule line.
	/// </summary>
	/// <param name="line">The legacy line, which starts with a blank.</param>
	/// <param name="lineNumber">The 1-based number of the line.</param>
	/// <param name="values">The values declared so far.</param>
	/// <param name="diagnostics">The collection that receives the diagnostics of the line.</param>
	/// <returns>The <c>match</c> line, or <see langword="null"/> when the line was rejected.</returns>
	internal static string? Convert(string line, int lineNumber, LegacyValueTable values, DiagnosticBag diagnostics)
	{
		int indentation = LegacyText.FirstNonBlank(line);
		if (indentation < 0 || line[indentation] != '^')
		{
			diagnostics.Add(LegacyDiagnosticFactory.MalformedRuleLine(lineNumber));
			return null;
		}

		string rule = line.Substring(indentation);
		List<int> arrows = FindArrows(rule);
		string patternText;
		string actionText = string.Empty;
		if (arrows.Count > 1)
		{
			diagnostics.Add(LegacyDiagnosticFactory.AmbiguousArrow(lineNumber));
			return null;
		}

		if (arrows.Count == 1)
		{
			int blank = arrows[0];
			int afterArrow = blank + 1 + ARROW.Length;
			if (afterArrow < rule.Length && !LegacyText.IsBlank(rule[afterArrow]))
			{
				diagnostics.Add(LegacyDiagnosticFactory.MalformedArrow(lineNumber));
				return null;
			}

			patternText = rule.Substring(1, blank - 1);
			actionText = rule.Substring(afterArrow).Trim(' ', '\t');
		}
		else
		{
			patternText = rule.TrimEnd(' ', '\t').Substring(1);
			if (HasArrowKeptAsPattern(rule))
			{
				diagnostics.Add(LegacyDiagnosticFactory.ArrowKeptAsPattern(lineNumber));
			}
		}

		LegacyAction action = LegacyActionParser.Parse(actionText);
		if (action.FailureCode is not null)
		{
			diagnostics.Add(action.FailureCode == ImportDiagnosticCodes.TX3028
				? LegacyDiagnosticFactory.ContinueWithState(lineNumber)
				: LegacyDiagnosticFactory.MalformedAction(lineNumber, actionText));
			return null;
		}

		LegacyTranslation translation = LegacyPatternScanner.Translate(patternText, LegacyPatternMode.Rule, values);
		if (translation.FailureCode is not null)
		{
			diagnostics.Add(translation.FailureCode == ImportDiagnosticCodes.TX3026
				? LegacyDiagnosticFactory.UndeclaredValue(lineNumber, translation.FailureName ?? string.Empty)
				: LegacyDiagnosticFactory.UnsupportedDollar(lineNumber));
			return null;
		}

		if (translation.Construct is not null)
		{
			diagnostics.Add(LegacyDiagnosticFactory.UntranslatablePattern(lineNumber, translation.Construct));
			return null;
		}

		foreach (string digits in translation.BraceRewrites)
		{
			diagnostics.Add(LegacyDiagnosticFactory.BraceRewritten(lineNumber, digits));
		}

		string match = "  match " + LegacyLiteral.Pattern(translation.Text);
		return action.Actions.Count == 0 ? match : match + " then " + string.Join(", ", action.Actions);
	}

	/// <summary>
	/// Finds the arrows of a rule: every <c>-&gt;</c> directly preceded by a blank.
	/// </summary>
	/// <param name="rule">The rule text, from its caret.</param>
	/// <returns>The index of the blank in front of each arrow.</returns>
	private static List<int> FindArrows(string rule)
	{
		List<int> arrows = [];
		for (int i = 1; i + 1 < rule.Length; i++)
		{
			if (rule[i] == '-' && rule[i + 1] == '>' && LegacyText.IsBlank(rule[i - 1]))
			{
				arrows.Add(i - 1);
			}
		}

		return arrows;
	}

	/// <summary>
	/// Determines whether a rule without an arrow holds a <c>-&gt;</c> that is followed by blanks and a word.
	/// </summary>
	/// <param name="rule">The rule text, from its caret.</param>
	/// <returns><see langword="true"/> when such an arrow stays pattern text.</returns>
	private static bool HasArrowKeptAsPattern(string rule)
	{
		for (int i = 1; i + 1 < rule.Length; i++)
		{
			if (rule[i] != '-' || rule[i + 1] != '>')
			{
				continue;
			}

			int cursor = i + 2;
			while (cursor < rule.Length && LegacyText.IsBlank(rule[cursor]))
			{
				cursor++;
			}

			if (cursor > i + 2 && cursor < rule.Length && LegacyText.IsWordCharacter(rule[cursor]))
			{
				return true;
			}
		}

		return false;
	}
}
