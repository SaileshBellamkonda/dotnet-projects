// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Model;
using GoldBull.TextExtract.Reading;

namespace GoldBull.TextExtract.Linting;

/// <summary>
/// Finds the rules whose pattern may backtrack catastrophically, and tells whether the pattern of a rule matches every line.
/// </summary>
/// <remarks>
/// <para>
/// The pattern that is examined is the expanded pattern of the rule, with the pattern of every field it references in place, so a
/// risky field pattern is reported at each rule that uses it. A pattern that does not compile is no finding: reading refuses it.
/// </para>
/// <para>
/// A pattern matches every line when, anchored at the start, it can match nothing without passing a zero-width item (after a
/// leading <c>^</c>, which always holds there), or when its last alternative ends in <c>$</c> and, before it, can take the rest of
/// the line with a repeated any character. The answer is conservative: a pattern that is not read in full, or that matches every
/// line in another way, is not taken to match every line.
/// </para>
/// </remarks>
internal static class PatternFindings
{
	private const string NESTED_REASON = "a repeated group holds a repetition that can match characters which the rest of the group, or the next repetition of the group, could match";
	private const string ALTERNATIVES_REASON = "a repeated group has alternatives that can match the same text";

	/// <summary>
	/// Adds the findings of <c>TX0604</c>, at most one for each rule.
	/// </summary>
	/// <param name="template">The template.</param>
	/// <param name="findings">The list that receives the findings.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe before each rule is examined.</param>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is observed cancelled.</exception>
	internal static void Collect(TextExtractTemplate template, List<Diagnostic> findings, CancellationToken cancellationToken)
	{
		foreach (CompiledState state in template.States)
		{
			foreach (CompiledRule rule in state.Rules)
			{
				cancellationToken.ThrowIfCancellationRequested();
				BacktrackingRisk risk = BacktrackingAnalyzer.Find(rule.WrappedPattern);
				if (risk != BacktrackingRisk.None)
				{
					findings.Add(DiagnosticFactory.BacktrackingRisk(rule.TemplateLine, 0, Describe(risk)));
				}
			}
		}
	}

	/// <summary>
	/// Tells whether the pattern of a rule can be shown to match every line, the empty line included.
	/// </summary>
	/// <param name="rule">The rule.</param>
	/// <returns><see langword="true"/> only when the pattern matches every line.</returns>
	internal static bool MatchesEveryLine(CompiledRule rule)
	{
		string pattern = rule.WrappedPattern[TemplateChecker.ANCHOR_PREFIX.Length..^TemplateChecker.ANCHOR_SUFFIX.Length];
		if (pattern.StartsWith('^'))
		{
			pattern = pattern[1..];
		}

		PatternAlternation? root = PatternParser.TryParse(pattern, out bool hasUnexaminedPart);
		if (root is null || hasUnexaminedPart)
		{
			return false;
		}

		bool endsAtEndOfLine = EndsWithEndAnchor(pattern);
		for (int i = 0; i < root.Alternatives.Length; i++)
		{
			PatternItem[] items = root.Alternatives[i].Items;

			// The anchor that ends the text binds to the last alternative only.
			if (endsAtEndOfLine && i == root.Alternatives.Length - 1 ? TakesRest(items.AsSpan(0, items.Length - 1)) : CanMatchNothing(items))
			{
				return true;
			}
		}

		return false;
	}

	private static string Describe(BacktrackingRisk risk) => risk == BacktrackingRisk.NestedRepetition ? NESTED_REASON : ALTERNATIVES_REASON;

	// A pattern that compiles and ends in a $ that no backslash escapes has it outside every group and class.
	private static bool EndsWithEndAnchor(string pattern)
	{
		if (!pattern.EndsWith('$'))
		{
			return false;
		}

		int before = pattern.AsSpan(0, pattern.Length - 1).TrimEnd('\\').Length;
		return (pattern.Length - 1 - before) % 2 == 0;
	}

	// Whether every item can be passed without a character and without a zero-width item, which could fail on some line.
	private static bool CanMatchNothing(ReadOnlySpan<PatternItem> items)
	{
		foreach (PatternItem item in items)
		{
			if (item.IsZeroWidth || (item.Min > 0 && !(item.Group?.Alternatives.Any(static alternative => CanMatchNothing(alternative.Items)) ?? false)))
			{
				return false;
			}
		}

		return true;
	}

	// Whether one item can take the rest of any line and every other item can be passed.
	private static bool TakesRest(ReadOnlySpan<PatternItem> items)
	{
		for (int i = 0; i < items.Length; i++)
		{
			if (TakesRest(items[i]) && CanMatchNothing(items[..i]) && CanMatchNothing(items[(i + 1)..]))
			{
				return true;
			}
		}

		return false;
	}

	// A repetition without a greatest number of a set that holds every character of a line, or a group with an alternative that takes it.
	private static bool TakesRest(PatternItem item)
	{
		if (item.IsZeroWidth)
		{
			return false;
		}

		return item.Group is null
			? item.Min == 0 && item.IsUnbounded && item.Set.Union(CharacterSet.Dot) == item.Set
			: item.Group.Alternatives.Any(static alternative => TakesRest(alternative.Items));
	}
}
