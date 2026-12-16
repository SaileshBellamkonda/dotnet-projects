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

internal sealed partial class TemplateChecker
{
	private CompiledRule? CheckRule(RuleDeclaration rule)
	{
		int gotoIndex = -1;
		if (rule.FlowAction == FlowAction.Goto)
		{
			if (_statesByName.TryGetValue(rule.GotoTarget!, out StateDeclaration? target))
			{
				target.IsTargeted = true;
				gotoIndex = target.Index;
			}
			else
			{
				diagnostics.Add(DiagnosticFactory.UnknownState(rule.Line, rule.GotoColumn, rule.GotoTarget!, NameSuggestion.Find(rule.GotoTarget!, _statesByName.Keys)));
			}
		}

		if (rule.IsOversize)
		{
			return null;
		}

		List<ReferenceItem> items = Scan(rule.Literal);
		if (!TryResolveReferences(rule, items, out List<FieldDeclaration>? referenced))
		{
			return null;
		}

		if (referenced.Exists(static field => field.IsPatternRejected) || ReferencesARejectedFragment(items))
		{
			return null;
		}

		return CompilePattern(rule, items, referenced, gotoIndex);
	}

	private bool TryResolveReferences(RuleDeclaration rule, List<ReferenceItem> items, [NotNullWhen(true)] out List<FieldDeclaration>? referenced)
	{
		referenced = [];
		Diagnostic? problem = null;
		HashSet<string> seen = new(StringComparer.Ordinal);
		foreach (ReferenceItem item in items)
		{
			if (item.IsMalformed)
			{
				problem ??= DiagnosticFactory.MalformedReference(rule.Line, rule.LiteralColumn, formatVersion);
				continue;
			}

			// A fragment captures nothing, so a pattern may use one any number of times.
			if (item.IsFragment)
			{
				if (!TryGetEarlierFragment(item.Name, rule.Line, out _))
				{
					problem ??= DiagnosticFactory.UnknownFragment(rule.Line, rule.LiteralColumn, item.Name, SuggestFragment(item.Name, rule.Line));
				}

				continue;
			}

			if (!_fieldsByName.TryGetValue(item.Name, out FieldDeclaration? field))
			{
				problem ??= DiagnosticFactory.UnknownFieldReference(rule.Line, rule.LiteralColumn, item.Name, NameSuggestion.Find(item.Name, _fieldsByName.Keys));
				continue;
			}

			field.IsReferenced = true;
			if (!seen.Add(item.Name))
			{
				problem ??= DiagnosticFactory.DuplicateReference(rule.Line, rule.LiteralColumn, item.Name);
				continue;
			}

			referenced.Add(field);
		}

		if (problem is { } found)
		{
			diagnostics.Add(found);
			referenced = null;
			return false;
		}

		return true;
	}

	private CompiledRule? CompilePattern(RuleDeclaration rule, List<ReferenceItem> items, List<FieldDeclaration> referenced, int gotoIndex)
	{
		long expandedLength = ComputeExpandedLength(rule.Literal, items);
		int maxExpanded = options.Limits.MaxExpandedPatternChars;
		if (expandedLength > maxExpanded)
		{
			diagnostics.Add(DiagnosticFactory.ExpandedPatternTooLong(rule.Line, rule.LiteralColumn, expandedLength, maxExpanded, formatVersion));
			return null;
		}

		Regex standalone;
		try
		{
			standalone = RegexFactory.Create(Expand(rule.Literal, items, standalone: true), options.MatchTimeout);
		}
		catch (RegexParseException exception)
		{
			diagnostics.Add(DiagnosticFactory.InvalidPattern(rule.Line, rule.LiteralColumn, RegexFactory.Describe(exception)));
			return null;
		}

		string? foreign = RegexFactory.FindForeignGroup(standalone);
		if (foreign is not null)
		{
			diagnostics.Add(DiagnosticFactory.ForeignCapture(rule.Line, rule.LiteralColumn, foreign));
			return null;
		}

		string expanded = Expand(rule.Literal, items, standalone: false);
		string wrapped = ANCHOR_PREFIX + expanded + ANCHOR_SUFFIX;
		Regex extractor;
		try
		{
			extractor = RegexFactory.Create(wrapped, options.MatchTimeout);
		}
		catch (RegexParseException exception)
		{
			diagnostics.Add(DiagnosticFactory.InvalidPattern(rule.Line, rule.LiteralColumn, RegexFactory.Describe(exception)));
			return null;
		}

		if (!DefinesExactlyTheGroupsOf(extractor, referenced))
		{
			diagnostics.Add(DiagnosticFactory.InvalidPattern(
				rule.Line,
				rule.LiteralColumn,
				"the expanded pattern does not define exactly the capture groups of the referenced fields; a regular-expression comment may hide a reference"));
			return null;
		}

		bool canHaveScreen = !ConstructScanner.ContainsUnsupportedConstruct(expanded);
		if (!canHaveScreen)
		{
			BacktrackingRuleCount++;
			diagnostics.Add(DiagnosticFactory.BacktrackingRule(rule.Line, rule.LiteralColumn));
		}

		RuleFieldReference[] references = new RuleFieldReference[referenced.Count];
		for (int i = 0; i < references.Length; i++)
		{
			references[i] = new RuleFieldReference(referenced[i].Index, extractor.GroupNumberFromName(referenced[i].Name));
		}

		CompiledRule compiled = new()
		{
			TemplateLine = rule.Line,
			Extractor = extractor,
			WrappedPattern = wrapped,
			CanHaveScreen = canHaveScreen,
			References = references,
			RecordAction = rule.RecordAction,
			FlowAction = rule.FlowAction,
			GotoStateIndex = gotoIndex,
			AbortText = rule.AbortText,
		};

		return IsAdmitted(rule, compiled) ? compiled : null;
	}

	// The checks of the strict options. Nothing is built or analyzed for an option that is not set, so reading with the default
	// options does no extra work. Both checks run, so a rule that fails both is reported twice.
	private bool IsAdmitted(RuleDeclaration rule, CompiledRule compiled)
	{
		bool admitted = true;

		// GetScreen publishes the screen in the rule, so the first extraction does not build it again.
		if (options.RequireScreens && compiled.GetScreen() is null)
		{
			string reason = compiled.CanHaveScreen ? SCREEN_REFUSED_REASON : UNSUPPORTED_CONSTRUCT_REASON;
			diagnostics.Add(DiagnosticFactory.ScreenlessRuleRejected(rule.Line, rule.LiteralColumn, reason));
			admitted = false;
		}

		if (options.RejectBacktrackingRisk)
		{
			BacktrackingRisk risk = BacktrackingAnalyzer.FindForAdmission(compiled.WrappedPattern);
			if (risk != BacktrackingRisk.None)
			{
				string reason = risk switch
				{
					BacktrackingRisk.NestedRepetition => NESTED_REPETITION_REASON,
					BacktrackingRisk.OverlappingAlternatives => OVERLAPPING_ALTERNATIVES_REASON,
					_ => NOT_EXAMINED_REASON,
				};
				diagnostics.Add(DiagnosticFactory.BacktrackingRiskRejected(rule.Line, rule.LiteralColumn, reason));
				admitted = false;
			}
		}

		return admitted;
	}

	// The number of characters of a literal with its references expanded, computed without building anything. Every fragment and field
	// that is added is itself within the limit, so the sum cannot overflow.
	private long ComputeExpandedLength(string literal, List<ReferenceItem> items)
	{
		long length = literal.Length;
		foreach (ReferenceItem item in items)
		{
			if (item.IsFragment)
			{
				length += GROUP_PREFIX.Length + _fragmentsByName[item.Name].ExpandedLength + ")".Length - item.Length;
				continue;
			}

			FieldDeclaration field = _fieldsByName[item.Name];
			length += "(?<".Length + field.Name.Length + ">".Length + (field.ExpandedPattern ?? field.Pattern).Length + ")".Length - item.Length;
		}

		return length;
	}

	private string Expand(string literal, List<ReferenceItem> items, bool standalone)
	{
		if (standalone)
		{
			return Replace(literal, items);
		}

		StringBuilder builder = new(literal.Length + 16);
		int position = 0;
		foreach (ReferenceItem item in items)
		{
			_ = builder.Append(literal, position, item.Start - position);
			if (item.IsFragment)
			{
				AppendFragment(builder, _fragmentsByName[item.Name]);
			}
			else
			{
				FieldDeclaration field = _fieldsByName[item.Name];
				_ = builder.Append("(?<").Append(field.Name).Append('>').Append(field.ExpandedPattern ?? field.Pattern).Append(')');
			}

			position = item.Start + item.Length;
		}

		return builder.Append(literal, position, literal.Length - position).ToString();
	}

	private static string Replace(string literal, List<ReferenceItem> items)
	{
		StringBuilder builder = new(literal.Length + 16);
		int position = 0;
		foreach (ReferenceItem item in items)
		{
			_ = builder.Append(literal, position, item.Start - position).Append(EMPTY_GROUP);
			position = item.Start + item.Length;
		}

		return builder.Append(literal, position, literal.Length - position).ToString();
	}

	// Appends the non-capturing group of a fragment. A chain of fragments can be thousands deep, so the walk keeps its own stack; every
	// reference of an accepted fragment names an accepted fragment.
	private void AppendFragment(StringBuilder builder, FragmentDeclaration fragment)
	{
		Stack<(FragmentDeclaration Fragment, int Next, int Position)> open = new();
		_ = builder.Append(GROUP_PREFIX);
		open.Push((fragment, 0, 0));
		while (open.TryPop(out (FragmentDeclaration Fragment, int Next, int Position) frame))
		{
			(FragmentDeclaration current, int next, int position) = frame;
			if (next == current.References.Count)
			{
				_ = builder.Append(current.Pattern, position, current.Pattern.Length - position).Append(')');
				continue;
			}

			ReferenceItem item = current.References[next];
			_ = builder.Append(current.Pattern, position, item.Start - position).Append(GROUP_PREFIX);
			open.Push((current, next + 1, item.Start + item.Length));
			open.Push((_fragmentsByName[item.Name], 0, 0));
		}
	}

	private static bool DefinesExactlyTheGroupsOf(Regex regex, List<FieldDeclaration> referenced)
	{
		string[] names = regex.GetGroupNames();
		if (names.Length != referenced.Count + 1)
		{
			return false;
		}

		foreach (string name in names)
		{
			if (string.Equals(name, RegexFactory.WHOLE_MATCH_GROUP, StringComparison.Ordinal))
			{
				continue;
			}

			if (!referenced.Exists(field => string.Equals(field.Name, name, StringComparison.Ordinal)))
			{
				return false;
			}
		}

		return true;
	}
}
