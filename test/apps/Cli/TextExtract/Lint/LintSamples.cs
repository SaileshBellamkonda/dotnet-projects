// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Apps.Cli.TextExtract.Harness;

namespace GoldBull.Apps.Cli.TextExtract.Lint;

/// <summary>
/// The small templates the tests of the <c>lint</c> command write, each with the findings the engine gives for it, and the
/// helpers that build the lines the command is expected to print.
/// </summary>
internal static class LintSamples
{
	/// <summary>The name of the summary line that ends every report, up to the first count.</summary>
	internal const string SUMMARY_PREFIX = "linted ";

	/// <summary>A template of format version 1 without any finding.</summary>
	internal const string CLEAN = "textextract 1\nfield A `\\S+`\nstate Start\n  match `{{A}}` then emit\n";

	/// <summary>The clean template with its rule written twice: the second rule, on line 5, is TX0603 (a warning).</summary>
	internal const string DUPLICATE_RULE = CLEAN + "  match `{{A}}` then emit\n";

	/// <summary>A template whose field <c>B</c>, declared on line 3, no rule references: TX0112 (a warning of reading, not of the linter).</summary>
	internal const string UNUSED_FIELD = "textextract 1\nfield A `\\S+`\nfield B `\\S+`\nstate Start\n  match `{{A}}` then emit\n";

	/// <summary>A template whose only rule, on line 4, has the pattern <c>(a+)+</c>: TX0604 (a warning).</summary>
	internal const string BACKTRACKING = "textextract 1\nfield A `\\S+`\nstate Start\n  match `(a+)+{{A}}` then emit\n";

	/// <summary>A template of format version 1 with a field named <c>input</c>, on line 2: TX0606 (an info, at the name of the field).</summary>
	internal const string KEYWORD_NAME = "textextract 1\nfield input `\\S+`\nstate Start\n  match `{{input}}` then emit\n";

	/// <summary>A template of format version 2 whose example, on line 6, expects a value the input does not give: TX1111 (a warning).</summary>
	internal const string FAILING_EXAMPLE = "textextract 2\nfield IFACE `\\S+`\nfield MTU `\\d+` as int\nstate Start\n  match `{{IFACE}}\\s+{{MTU}}` then emit\nexample \"bad cell\"\n  input `Gi0/1 1500`\n  expect IFACE \"Gi0/1\", MTU 9000\n";

	/// <summary>Text that is not a template: reading fails with TX0002, TX0011, TX0109 and TX0204 (four errors, all at 1:1).</summary>
	internal const string NOT_A_TEMPLATE = "this is not a template\n";

	/// <summary>A template whose field pattern, on line 2, is not a regular expression: reading fails with the one error TX0309 at 2:9.</summary>
	internal const string INVALID_PATTERN = "textextract 1\nfield A `(`\nstate Start\n  match `{{A}}` then emit\n";

	/// <summary>A template without a state and with a field that no rule references: reading fails with the error TX0204 and warns with TX0112 at 2:7.</summary>
	internal const string NO_STATE = "textextract 1\nfield A `\\S+`\n";

	/// <summary>The message of TX0603 for a rule on line 5 that repeats the rule on line 4 of the state <c>Start</c>.</summary>
	internal const string DUPLICATE_RULE_MESSAGE = "This rule repeats the rule at line 4 of state 'Start': same pattern and same actions.";

	/// <summary>The message of TX0112 for the field <c>B</c>.</summary>
	internal const string UNUSED_FIELD_MESSAGE = "Field 'B' is never referenced by a rule; its value is always empty.";

	/// <summary>Builds the line of a finding as the command prints it.</summary>
	/// <param name="path">The path of the template as the command prints it.</param>
	/// <param name="line">The line of the finding, 0 when it has no position.</param>
	/// <param name="column">The column of the finding.</param>
	/// <param name="severity">The severity word: <c>Info</c>, <c>Warning</c> or <c>Error</c>.</param>
	/// <param name="code">The code.</param>
	/// <param name="message">The message.</param>
	/// <returns>The line, without its line feed.</returns>
	internal static string Finding(string path, int line, int column, string severity, string code, string message)
	{
		return path + ":" + Texts.Inv(line) + ":" + Texts.Inv(column) + ": " + severity + " " + code + ": " + message;
	}

	/// <summary>Builds the final line of a report.</summary>
	/// <param name="templates">The number of templates read and linted.</param>
	/// <param name="errors">The number of errors.</param>
	/// <param name="warnings">The number of warnings.</param>
	/// <param name="infos">The number of infos.</param>
	/// <returns>The line, without its line feed.</returns>
	internal static string Summary(int templates, int errors, int warnings, int infos)
	{
		return SUMMARY_PREFIX + Texts.Inv(templates) + " templates; " + Texts.Inv(errors) + " errors, " + Texts.Inv(warnings) + " warnings, " + Texts.Inv(infos) + " infos.";
	}

	/// <summary>Builds the line of the summary that counts one code.</summary>
	/// <param name="code">The code.</param>
	/// <param name="severity">The severity word.</param>
	/// <param name="count">The number of diagnostics with the code and the severity.</param>
	/// <returns>The line, without its line feed.</returns>
	internal static string CodeCount(string code, string severity, int count)
	{
		return code + " " + severity + " " + Texts.Inv(count);
	}
}
