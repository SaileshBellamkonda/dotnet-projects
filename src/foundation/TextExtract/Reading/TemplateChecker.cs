// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.RegularExpressions;

using GoldBull.TextExtract.Linting;
using GoldBull.TextExtract.Model;

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// Runs the checks that need the whole template (pass 2) and builds the regex of every rule.
/// </summary>
/// <remarks>
/// <para>
/// The checks run in this order: a template without fields or without states, every fragment in the order of the file, the
/// pattern of every field, then every accepted rule in the order of the file (its <c>goto</c> target, its references, its
/// expanded length, its stand-alone and final regular expression and its construct scan), then the unused fields and
/// fragments and the unreachable states. A literal (of a fragment, a field or a rule) never reports two of the reference and
/// compile problems: the first check that fails ends the examination of its pattern.
/// </para>
/// <para>
/// In a template of format version 3 a pattern may reference a fragment declared on an earlier line. The length that a pattern
/// has after its fragments are expanded is computed from the lengths of the fragments, and checked before any expansion is
/// built, because fragments that reference fragments double in size with every level. An expansion is built only for a field or a
/// rule that passed the check, without recursion, and the expansion of a fragment is not kept. A rejected fragment rejects what
/// references it without another diagnostic.
/// </para>
/// <para>
/// A rule that uses a field with a bad pattern is scanned but not expanded, so that no further diagnostic follows from the
/// bad field. A rule that fails any check yields no compiled rule; the template is then rejected.
/// </para>
/// <para>
/// The strict options of reading are checked last, for a rule that passed every other check, and only when they are set:
/// <see cref="TemplateOptions.RequireScreens"/> builds the screen of the rule and reports <c>TX0311</c> when it has none, and
/// <see cref="TemplateOptions.RejectBacktrackingRisk"/> reports <c>TX0312</c> when the linter's check finds a risk in the
/// expanded pattern or cannot examine all of it. One rule can get both.
/// </para>
/// </remarks>
/// <param name="options">The validated options of the template.</param>
/// <param name="formatVersion">The format version in force.</param>
/// <param name="fragments">The accepted fragments in declaration order.</param>
/// <param name="fields">The accepted fields in declaration order.</param>
/// <param name="states">The accepted states in declaration order.</param>
/// <param name="rules">The accepted rules in the order of the file, those of rejected states included.</param>
/// <param name="diagnostics">Receives the diagnostics.</param>
internal sealed partial class TemplateChecker(
	TemplateOptions options,
	int formatVersion,
	IReadOnlyList<FragmentDeclaration> fragments,
	IReadOnlyList<FieldDeclaration> fields,
	IReadOnlyList<StateDeclaration> states,
	IReadOnlyList<RuleDeclaration> rules,
	DiagnosticBag diagnostics)
{
	/// <summary>
	/// The text before the expansion of a rule in its wrapped pattern.
	/// </summary>
	internal const string ANCHOR_PREFIX = @"\A(?:";

	/// <summary>
	/// The text after the expansion of a rule in its wrapped pattern.
	/// </summary>
	internal const string ANCHOR_SUFFIX = ")";

	private const string EMPTY_GROUP = "(?:)";
	private const string GROUP_PREFIX = "(?:";
	private const string UNSUPPORTED_CONSTRUCT_REASON = "its pattern uses a construct the non-backtracking engine does not support";
	private const string SCREEN_REFUSED_REASON = "the platform refuses to build one for its pattern";

	// The first two reasons of TX0312 are, word for word, those of the TX0604 finding of the linter. The third is for a pattern
	// that the check cannot examine in full, about which the linter reports nothing.
	private const string NESTED_REPETITION_REASON = "a repeated group holds a repetition that can match characters which the rest of the group, or the next repetition of the group, could match";
	private const string OVERLAPPING_ALTERNATIVES_REASON = "a repeated group has alternatives that can match the same text";
	private const string NOT_EXAMINED_REASON = "the check cannot rule it out, because the pattern has a construct or a size that the check does not examine";

	private readonly Dictionary<string, FieldDeclaration> _fieldsByName = new(StringComparer.Ordinal);
	private readonly Dictionary<string, FragmentDeclaration> _fragmentsByName = new(StringComparer.Ordinal);
	private readonly Dictionary<string, StateDeclaration> _statesByName = new(StringComparer.Ordinal);

	/// <summary>
	/// Gets the compiled rules, aligned with the rules given to the checker; an entry is <see langword="null"/> for a rule
	/// that was not compiled.
	/// </summary>
	internal CompiledRule?[] CompiledRules { get; private set; } = [];

	/// <summary>
	/// Gets the number of rules for which the construct scan reported that they run on the backtracking engine.
	/// </summary>
	internal int BacktrackingRuleCount { get; private set; }

	/// <summary>
	/// Runs all checks of pass 2.
	/// </summary>
	internal void Check()
	{
		foreach (FieldDeclaration field in fields)
		{
			_fieldsByName.Add(field.Name, field);
		}

		foreach (StateDeclaration state in states)
		{
			_statesByName.Add(state.Name, state);
		}

		if (fields.Count == 0)
		{
			diagnostics.Add(DiagnosticFactory.NoFields(1, 1));
		}

		if (states.Count == 0)
		{
			diagnostics.Add(DiagnosticFactory.NoStates(1, 1));
		}

		foreach (FragmentDeclaration fragment in fragments)
		{
			_fragmentsByName.Add(fragment.Name, fragment);
		}

		// A fragment references only fragments of earlier lines, so the file order checks a fragment before what uses it.
		foreach (FragmentDeclaration fragment in fragments)
		{
			CheckFragment(fragment);
		}

		foreach (FieldDeclaration field in fields)
		{
			CheckFieldPattern(field);
		}

		CompiledRules = new CompiledRule?[rules.Count];
		for (int i = 0; i < rules.Count; i++)
		{
			CompiledRules[i] = CheckRule(rules[i]);
		}

		ReportUnusedFields();
		ReportUnusedFragments();
		ReportUnreachableStates();
	}

	private void CheckFragment(FragmentDeclaration fragment)
	{
		if (fragment.IsRejected)
		{
			return;
		}

		List<ReferenceItem> items = Scan(fragment.Pattern);
		Diagnostic? problem = null;
		foreach (ReferenceItem item in items)
		{
			if (item.IsMalformed)
			{
				problem = DiagnosticFactory.MalformedReference(fragment.Line, fragment.PatternColumn, formatVersion);
			}
			else if (!item.IsFragment)
			{
				problem = DiagnosticFactory.FieldReferenceInFragment(fragment.Line, fragment.PatternColumn);
			}
			else if (!TryGetEarlierFragment(item.Name, fragment.Line, out _))
			{
				problem = DiagnosticFactory.UnknownFragment(fragment.Line, fragment.PatternColumn, item.Name, SuggestFragment(item.Name, fragment.Line));
			}

			if (problem is { } found)
			{
				Reject(fragment, found);
				return;
			}
		}

		if (ReferencesARejectedFragment(items))
		{
			fragment.IsRejected = true;
			return;
		}

		long length = ComputeExpandedLength(fragment.Pattern, items);
		if (length > options.Limits.MaxExpandedPatternChars)
		{
			Reject(fragment, DiagnosticFactory.ExpandedPatternTooLong(fragment.Line, fragment.PatternColumn, length, options.Limits.MaxExpandedPatternChars, formatVersion));
			return;
		}

		// The references are replaced by empty groups, so the fragment is judged by its own text. The second form is the one a
		// reference gives it, which a text that ends a comment or a group early cannot take.
		string own = Replace(fragment.Pattern, items);
		Regex regex;
		try
		{
			regex = RegexFactory.Create(own, options.MatchTimeout);
			_ = RegexFactory.Create(GROUP_PREFIX + own + ")", options.MatchTimeout);
		}
		catch (RegexParseException exception)
		{
			Reject(fragment, DiagnosticFactory.InvalidFragmentPattern(fragment.Line, fragment.PatternColumn, RegexFactory.Describe(exception)));
			return;
		}

		string? foreign = RegexFactory.FindForeignGroup(regex);
		if (foreign is not null)
		{
			Reject(fragment, DiagnosticFactory.ForeignCapture(fragment.Line, fragment.PatternColumn, foreign));
			return;
		}

		fragment.References = items;
		fragment.ExpandedLength = length;
	}

	// The references of a pattern; every fragment that one of them names is used, whatever else is wrong with the pattern.
	private List<ReferenceItem> Scan(string pattern)
	{
		List<ReferenceItem> items = ReferenceScanner.Scan(pattern, formatVersion);
		foreach (ReferenceItem item in items)
		{
			if (item.IsFragment && !item.IsMalformed && _fragmentsByName.TryGetValue(item.Name, out FragmentDeclaration? fragment))
			{
				fragment.IsReferenced = true;
			}
		}

		return items;
	}

	private bool TryGetEarlierFragment(string name, int line, [NotNullWhen(true)] out FragmentDeclaration? fragment) =>
		_fragmentsByName.TryGetValue(name, out fragment) && fragment.Line < line;

	// Only a fragment of an earlier line can be referenced, so only such a name can have been meant.
	private string? SuggestFragment(string name, int line) =>
		NameSuggestion.Find(name, fragments.Where(fragment => fragment.Line < line).Select(static fragment => fragment.Name));

	private bool ReferencesARejectedFragment(List<ReferenceItem> items) =>
		items.Exists(item => item.IsFragment && _fragmentsByName[item.Name].IsRejected);

	private void Reject(FragmentDeclaration fragment, Diagnostic diagnostic)
	{
		fragment.IsRejected = true;
		diagnostics.Add(diagnostic);
	}

	private void CheckFieldPattern(FieldDeclaration field)
	{
		if (field.IsPatternRejected || !TryExpandField(field, out string? pattern))
		{
			return;
		}

		Regex regex;
		try
		{
			regex = RegexFactory.Create(pattern, options.MatchTimeout);
		}
		catch (RegexParseException exception)
		{
			Reject(field, DiagnosticFactory.InvalidFieldPattern(field.Line, field.PatternColumn, RegexFactory.Describe(exception)));
			return;
		}

		string? foreign = RegexFactory.FindForeignGroup(regex);
		if (foreign is not null)
		{
			Reject(field, DiagnosticFactory.ForeignCapture(field.Line, field.PatternColumn, foreign));
		}
	}

	// The pattern of a field with its fragments expanded; false when the field is rejected, which it then is marked as.
	private bool TryExpandField(FieldDeclaration field, [NotNullWhen(true)] out string? pattern)
	{
		pattern = null;
		List<ReferenceItem> items = Scan(field.Pattern);
		foreach (ReferenceItem item in items)
		{
			// Before version 3 a double brace of any form is a reference that a field pattern cannot hold.
			if (formatVersion >= 3 && item.IsMalformed)
			{
				Reject(field, DiagnosticFactory.MalformedReference(field.Line, field.PatternColumn, formatVersion));
				return false;
			}

			if (!item.IsFragment)
			{
				Reject(field, DiagnosticFactory.ReferenceInFieldPattern(field.Line, field.PatternColumn));
				return false;
			}

			if (!TryGetEarlierFragment(item.Name, field.Line, out _))
			{
				Reject(field, DiagnosticFactory.UnknownFragment(field.Line, field.PatternColumn, item.Name, SuggestFragment(item.Name, field.Line)));
				return false;
			}
		}

		if (items.Count == 0)
		{
			pattern = field.Pattern;
			return true;
		}

		if (ReferencesARejectedFragment(items))
		{
			field.IsPatternRejected = true;
			return false;
		}

		long length = ComputeExpandedLength(field.Pattern, items);
		if (length > options.Limits.MaxExpandedPatternChars)
		{
			Reject(field, DiagnosticFactory.ExpandedPatternTooLong(field.Line, field.PatternColumn, length, options.Limits.MaxExpandedPatternChars, formatVersion));
			return false;
		}

		pattern = Expand(field.Pattern, items, standalone: false);
		field.ExpandedPattern = pattern;
		return true;
	}

	private void Reject(FieldDeclaration field, Diagnostic diagnostic)
	{
		field.IsPatternRejected = true;
		diagnostics.Add(diagnostic);
	}

	private void ReportUnusedFields()
	{
		foreach (FieldDeclaration field in fields)
		{
			if (!field.IsReferenced)
			{
				diagnostics.Add(field.Default is { Length: > 0 }
					? DiagnosticFactory.UnusedDefaultedField(field.Line, field.NameColumn, field.Name)
					: DiagnosticFactory.UnusedField(field.Line, field.NameColumn, field.Name));
			}
		}
	}

	private void ReportUnusedFragments()
	{
		foreach (FragmentDeclaration fragment in fragments)
		{
			if (!fragment.IsReferenced)
			{
				diagnostics.Add(DiagnosticFactory.UnusedFragment(fragment.Line, fragment.NameColumn, fragment.Name));
			}
		}
	}

	private void ReportUnreachableStates()
	{
		for (int i = 1; i < states.Count; i++)
		{
			StateDeclaration state = states[i];
			if (!state.IsTargeted)
			{
				diagnostics.Add(DiagnosticFactory.UnreachableState(state.Line, state.NameColumn, state.Name));
			}
		}
	}
}
