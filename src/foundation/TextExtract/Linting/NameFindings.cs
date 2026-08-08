// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Model;
using GoldBull.TextExtract.Reading;

namespace GoldBull.TextExtract.Linting;

/// <summary>
/// Finds the names of a template that are likely to confuse a reader: state names that differ only in case, and names of a
/// template of format version 1 that are keywords of format version 2.
/// </summary>
/// <remarks>
/// <para>
/// A duplicate field name is no finding: reading refuses a template with two field names that are equal when case is ignored. A
/// finding is positioned at the line and column of the name it is about; for two states that differ only in case that is the later
/// one.
/// </para>
/// </remarks>
internal static class NameFindings
{
	private const string FIELD_KIND = "Field";
	private const string STATE_KIND = "State";

	/// <summary>
	/// Adds the findings of <c>TX0605</c> and <c>TX0606</c>.
	/// </summary>
	/// <param name="template">The template.</param>
	/// <param name="findings">The list that receives the findings.</param>
	internal static void Collect(TextExtractTemplate template, List<Diagnostic> findings)
	{
		CompiledState[] states = template.States;
		Dictionary<string, string> firstSpelling = new(StringComparer.OrdinalIgnoreCase);
		foreach (CompiledState state in states)
		{
			if (firstSpelling.TryGetValue(state.Name, out string? earlier))
			{
				findings.Add(DiagnosticFactory.StateNameDiffersInCase(state.Line, state.Column, state.Name, earlier));
			}
			else
			{
				firstSpelling.Add(state.Name, state.Name);
			}
		}

		if (template.FormatVersion != 1)
		{
			return;
		}

		foreach (FieldDefinition field in template.FieldTable)
		{
			AddKeyword(findings, FIELD_KIND, field.Name, field.NameLine, field.NameColumn);
		}

		foreach (CompiledState state in states)
		{
			AddKeyword(findings, STATE_KIND, state.Name, state.Line, state.Column);
		}
	}

	private static void AddKeyword(List<Diagnostic> findings, string kind, string name, int line, int column)
	{
		if (name is Keywords.EXAMPLE or Keywords.INPUT or Keywords.EXPECT)
		{
			findings.Add(DiagnosticFactory.VersionTwoKeywordName(line, column, kind, name));
		}
	}
}
