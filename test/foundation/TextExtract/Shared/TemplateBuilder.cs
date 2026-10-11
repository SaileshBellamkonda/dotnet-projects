// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Shared;

/// <summary>Builds the text of small templates for the tests of sets, catalogs and libraries.</summary>
internal static class TemplateBuilder
{
	/// <summary>Builds a template with the given fields, one state <c>Start</c> and one rule that emits.</summary>
	/// <param name="rule">The pattern of the rule, without the backticks.</param>
	/// <param name="fields">The field declarations after the keyword, for example <c>ID `\d+` key</c>.</param>
	/// <returns>The template text, its lines ended by LF.</returns>
	internal static string OneRule(string rule, params IReadOnlyList<string> fields)
	{
		ArgumentNullException.ThrowIfNull(rule);
		ArgumentNullException.ThrowIfNull(fields);
		StringBuilder builder = new("textextract 1\n");
		foreach (string field in fields)
		{
			builder.Append("field ").Append(field).Append('\n');
		}

		return builder.Append("state Start\n  match `").Append(rule).Append("` then emit\n").ToString();
	}
}
