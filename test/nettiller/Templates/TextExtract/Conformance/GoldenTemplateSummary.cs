// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Conformance;

/// <summary>
/// What the golden dump of the engine tests records about one template of a vendor pack and the public surface of the engine can show: whether it read, and the counts of its fields, states, rules, backtracking rules and diagnostics.
/// </summary>
/// <param name="Name">The template name.</param>
/// <param name="Succeeded">Whether the engine read the template without an error.</param>
/// <param name="Fields">The number of fields; zero for a template that did not read.</param>
/// <param name="States">The number of states; zero for a template that did not read.</param>
/// <param name="Rules">The number of rules in all states; zero for a template that did not read.</param>
/// <param name="BacktrackingRules">The number of rules that run on the backtracking engine; zero for a template that did not read.</param>
/// <param name="Diagnostics">The number of diagnostics of any severity.</param>
internal sealed record GoldenTemplateSummary(string Name, bool Succeeded, int Fields, int States, int Rules, int BacktrackingRules, int Diagnostics)
{
	/// <summary>Describes the summary on one line, so that two of them compare as text and a difference reads at a glance.</summary>
	/// <returns>The line.</returns>
	internal string Describe() => Succeeded
		? "read, " + InvariantFormat.Inv(Fields) + " fields, " + InvariantFormat.Inv(States) + " states, " + InvariantFormat.Inv(Rules) + " rules, " + InvariantFormat.Inv(BacktrackingRules) + " backtracking, " + InvariantFormat.Inv(Diagnostics) + " diagnostics"
		: "not read, " + InvariantFormat.Inv(Diagnostics) + " diagnostics";

	/// <summary>Summarizes the outcome of reading a template through a provider.</summary>
	/// <param name="name">The template name.</param>
	/// <param name="result">The result of reading it.</param>
	/// <returns>The summary, in the terms of the golden files.</returns>
	internal static GoldenTemplateSummary Of(string name, TemplateParseResult result)
	{
		ArgumentNullException.ThrowIfNull(name);
		ArgumentNullException.ThrowIfNull(result);

		return result.Template is { } template
			? new GoldenTemplateSummary(name, true, template.Fields.Count, template.StateNames.Count, template.RuleCount, template.BacktrackingRuleCount, result.Diagnostics.Count)
			: new GoldenTemplateSummary(name, false, 0, 0, 0, 0, result.Diagnostics.Count);
	}
}
