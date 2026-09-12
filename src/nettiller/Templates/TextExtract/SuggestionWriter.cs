// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract;

/// <summary>
/// Writes the text of a template from a plan.
/// </summary>
/// <remarks>
/// <para>
/// The text has LF line terminators and a final one: the header line, a comment, the fields with their patterns aligned, and the states with their rules. The text is a function of the plan and the format
/// version only; the comment names the number of samples when the plan was made from more than one. Types are written after the pattern of a field, as the format of version 2 asks; a plan whose types were not inferred has none.
/// </para>
/// </remarks>
internal static class SuggestionWriter
{
	/// <summary>Writes the text of a template.</summary>
	/// <param name="plan">The plan.</param>
	/// <param name="formatVersion">The number after <c>textextract</c> in the header line.</param>
	/// <returns>The text of the template.</returns>
	internal static string Write(SuggestionPlan plan, int formatVersion)
	{
		ArgumentNullException.ThrowIfNull(plan);

		StringBuilder text = new();
		text.Append("textextract ").Append(formatVersion.ToString(CultureInfo.InvariantCulture)).Append("\n\n");
		int samples = plan.ExpectedBySample.Count;
		string origin = samples > 1 ? samples.ToString(CultureInfo.InvariantCulture) + " samples" : "a sample";
		text.Append("# Suggested from ").Append(origin).Append(": ").Append(plan.Comment).Append('\n');

		int width = plan.Fields.Max(static field => field.Name.Length);
		foreach (SuggestionPlan.Field field in plan.Fields)
		{
			text.Append("field ").Append(field.Name.PadRight(width)).Append(" `").Append(field.Pattern).Append('`');
			if (field.IsCollect)
			{
				text.Append(" collect");
			}

			if (field.Type != FieldType.Text)
			{
				text.Append(" as ").Append(SuggestionTypes.WordOf(field.Type));
			}

			text.Append('\n');
		}

		foreach (SuggestionPlan.State state in plan.States)
		{
			text.Append("\nstate ").Append(state.Name).Append('\n');
			foreach (SuggestionPlan.Rule rule in state.Rules)
			{
				text.Append("  match `").Append(rule.Pattern).Append('`');
				if (rule.Actions is not null)
				{
					text.Append(" then ").Append(rule.Actions);
				}

				text.Append('\n');
			}
		}

		return text.ToString();
	}
}
