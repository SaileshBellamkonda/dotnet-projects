// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Parsing;

/// <summary>
/// Writes a parse outcome as one text, so that two outcomes can be compared by value: a <see cref="ParsedRecord"/> and a <see cref="ParseOutcome"/> hold
/// dictionaries and lists, which a record compares by reference.
/// </summary>
internal static class OutcomeSnapshot
{
	/// <summary>Writes an outcome: the status, the error text, the failure, the warnings, the counters, the key fields and, for each record, its scalar and list entries in ordinal order of the keys.</summary>
	/// <param name="outcome">The outcome.</param>
	/// <returns>The text.</returns>
	internal static string Of(ParseOutcome outcome)
	{
		ArgumentNullException.ThrowIfNull(outcome);

		StringBuilder builder = new();
		builder.Append(outcome.Status).Append('|').Append(outcome.Error ?? "(no error)");
		builder.Append('|').Append(outcome.Failure?.ToString() ?? "(no failure)");
		builder.Append('|').AppendJoin(';', outcome.Warnings);
		builder.Append('|').Append(outcome.Statistics?.ToString() ?? "(no statistics)");
		builder.Append('|').AppendJoin(';', outcome.KeyFields);
		foreach (ParsedRecord record in outcome.Records)
		{
			builder.Append("|{");
			foreach (string key in record.Values.Keys.Order(StringComparer.Ordinal))
			{
				builder.Append(key).Append("=\"").Append(record.Values[key]).Append("\";");
			}

			foreach (string key in record.ListValues.Keys.Order(StringComparer.Ordinal))
			{
				builder.Append(key).Append("=[").AppendJoin(',', record.ListValues[key].Select(static item => "\"" + item + "\"")).Append("];");
			}

			builder.Append('}');
		}

		return builder.ToString();
	}
}
