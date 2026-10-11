// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Model;

using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Conformance;

/// <summary>
/// Renders what the engine holds after it has read a template as plain text, so that two readings can be compared line by line: the fields with their options, the states, the rules of each state in order
/// with the pattern each one runs and the fields it captures, the end-of-input policy, the counts and the diagnostics with their codes, severities and positions.
/// </summary>
/// <remarks>
/// <para>
/// The text is a function of the template text alone. It holds no machine path, no time, no hash code and no object identity; every number is written with the invariant culture, every line ends with a line feed and every
/// string is quoted with <c>\\</c>, <c>\&quot;</c>, <c>\n</c>, <c>\r</c>, <c>\t</c> and <c>\uXXXX</c> for a character outside printable ASCII, so that one item is always one line and a trailing blank survives an editor.
/// The messages of the diagnostics are left out on purpose: the code and the position identify a diagnostic, and a reworded message must not change the text. The diagnostics keep the order in which the engine returns them.
/// </para>
/// <para>
/// The dump deliberately holds no format version: a template whose header names another version of the format must compile to the same text as long as it means the same thing, so a test can flip a header
/// and compare the two dumps. The screens of the rules are not read (a screen is built on first use and published race-safely); only whether a rule can have one is shown.
/// </para>
/// </remarks>
internal static class TemplateDump
{
	private const string INDENT = "  ";
	private const string NONE = "none";
	private const string YES = "yes";
	private const string NO = "no";

	/// <summary>Reads a template text with the default options and renders the result.</summary>
	/// <param name="templateText">The template text.</param>
	/// <returns>The dump of the reading, whether it succeeded or not.</returns>
	internal static string Render(string templateText)
	{
		ArgumentNullException.ThrowIfNull(templateText);

		return Render(TextExtractTemplate.Parse(templateText));
	}

	/// <summary>Renders the result of reading a template.</summary>
	/// <param name="result">The result of reading.</param>
	/// <returns>
	/// The dump: the line <c>result: succeeded</c> or <c>result: failed</c>, for a template its counts, fields and states, and for every reading the diagnostics. A failed reading has no template, so its dump is that line and the diagnostics.
	/// </returns>
	internal static string Render(TemplateParseResult result)
	{
		ArgumentNullException.ThrowIfNull(result);

		StringBuilder builder = new();
		if (result.Template is { } template)
		{
			Line(builder, 0, "result: succeeded");
			AppendTemplate(builder, template);
		}
		else
		{
			Line(builder, 0, "result: failed");
		}

		AppendDiagnostics(builder, result.Diagnostics);
		return builder.ToString();
	}

	private static void AppendTemplate(StringBuilder builder, TextExtractTemplate template)
	{
		Line(builder, 0, "at-end: " + Word(template.AtEnd));
		Line(builder, 0, "rules: " + Inv(template.RuleCount));
		Line(builder, 0, "backtracking-rules: " + Inv(template.BacktrackingRuleCount));
		Line(builder, 0, "keys: " + (template.KeyFieldNames.Count == 0 ? NONE : string.Join(", ", template.KeyFieldNames.Select(static name => Quote(name)))));
		Line(builder, 0, "fields: " + Inv(template.Fields.Count));
		for (int index = 0; index < template.Fields.Count; index++)
		{
			FieldDefinition field = template.Fields[index];
			Line(
				builder,
				1,
				"field " + Inv(index + 1) + " " + Quote(field.Name) + " pattern " + Quote(field.Pattern)
					+ " carry=" + Flag(field.IsCarry) + " backfill=" + Flag(field.IsBackfill) + " collect=" + Flag(field.IsCollect)
					+ " required=" + Flag(field.IsRequired) + " key=" + Flag(field.IsKey)
					+ " placeholder=" + (field.Placeholder is null ? NONE : Quote(field.Placeholder)));
		}

		Line(builder, 0, "states: " + Inv(template.States.Length));
		for (int stateIndex = 0; stateIndex < template.States.Length; stateIndex++)
		{
			CompiledState state = template.States[stateIndex];
			Line(builder, 1, "state " + Inv(stateIndex + 1) + " " + Quote(state.Name) + " rules=" + Inv(state.Rules.Length));
			for (int ruleIndex = 0; ruleIndex < state.Rules.Length; ruleIndex++)
			{
				AppendRule(builder, template, ruleIndex, state.Rules[ruleIndex]);
			}
		}
	}

	private static void AppendRule(StringBuilder builder, TextExtractTemplate template, int ruleIndex, CompiledRule rule)
	{
		Line(
			builder,
			2,
			"rule " + Inv(ruleIndex + 1) + " line " + Inv(rule.TemplateLine) + " screen=" + Flag(rule.CanHaveScreen)
				+ " record=" + Word(rule.RecordAction) + " flow=" + Word(rule.FlowAction, rule, template));
		Line(builder, 3, "pattern " + Quote(rule.WrappedPattern));
		Line(
			builder,
			3,
			"captures " + (rule.References.Length == 0
				? NONE
				: string.Join(", ", rule.References.Select(reference => Quote(template.Fields[reference.FieldIndex].Name) + "=" + Inv(reference.GroupNumber)))));
	}

	private static void AppendDiagnostics(StringBuilder builder, IReadOnlyList<Diagnostic> diagnostics)
	{
		Line(builder, 0, "diagnostics: " + Inv(diagnostics.Count));
		foreach (Diagnostic diagnostic in diagnostics)
		{
			Line(builder, 1, diagnostic.Code + " " + diagnostic.Severity + " " + Inv(diagnostic.Line) + ":" + Inv(diagnostic.Column));
		}
	}

	private static void Line(StringBuilder builder, int depth, string text)
	{
		for (int level = 0; level < depth; level++)
		{
			builder.Append(INDENT);
		}

		builder.Append(text).Append('\n');
	}

	private static string Flag(bool value) => value ? YES : NO;

	private static string Word(AtEndBehavior behavior) => behavior switch
	{
		AtEndBehavior.Emit => "emit",
		AtEndBehavior.Discard => "discard",
		_ => throw new ArgumentOutOfRangeException(nameof(behavior), behavior, "The end-of-input policy is not one the dump knows."),
	};

	private static string Word(RecordAction action) => action switch
	{
		RecordAction.None => NONE,
		RecordAction.Emit => "emit",
		RecordAction.Reset => "reset",
		RecordAction.ResetAll => "reset-all",
		_ => throw new ArgumentOutOfRangeException(nameof(action), action, "The record action is not one the dump knows."),
	};

	private static string Word(FlowAction action, CompiledRule rule, TextExtractTemplate template) => action switch
	{
		FlowAction.None => NONE,
		FlowAction.FallThrough => "fall-through",
		FlowAction.Goto => "goto " + Quote(template.States[rule.GotoStateIndex].Name),
		FlowAction.Stop => "stop",
		FlowAction.Finish => "finish",
		FlowAction.Abort => rule.AbortText is null ? "abort" : "abort " + Quote(rule.AbortText),
		_ => throw new ArgumentOutOfRangeException(nameof(action), action, "The flow action is not one the dump knows."),
	};

	/// <summary>Writes a text in double quotes on one line: a backslash, a quote, a line feed, a carriage return and a tab as <c>\\</c>, <c>\&quot;</c>, <c>\n</c>, <c>\r</c> and <c>\t</c>, any other character outside printable ASCII as <c>\uXXXX</c>.</summary>
	/// <param name="text">The text.</param>
	/// <returns>The quoted text, which is ASCII and holds no line end.</returns>
	internal static string Quote(string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		StringBuilder builder = new(text.Length + 2);
		builder.Append('"');
		foreach (char character in text)
		{
			switch (character)
			{
				case '\\':
					builder.Append("\\\\");
					break;
				case '"':
					builder.Append("\\\"");
					break;
				case '\n':
					builder.Append("\\n");
					break;
				case '\r':
					builder.Append("\\r");
					break;
				case '\t':
					builder.Append("\\t");
					break;
				case < ' ' or > '~':
					builder.Append("\\u").Append(((int)character).ToString("X4", CultureInfo.InvariantCulture));
					break;
				default:
					builder.Append(character);
					break;
			}
		}

		return builder.Append('"').ToString();
	}
}
