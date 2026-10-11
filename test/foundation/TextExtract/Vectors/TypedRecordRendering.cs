// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Vectors;

/// <summary>
/// Writes the records of a result in the form that the vectors of format versions 2 and 3 use: a typed integer, byte count, decimal
/// or Boolean as a JSON number or Boolean, any other typed cell as its canonical text in a string, and a cell without a typed value
/// as the text that it holds. The engine returns .NET values and writes no JSON; this is how the tests compare them with the vectors.
/// </summary>
internal static class TypedRecordRendering
{
	/// <summary>Renders a record as one JSON object.</summary>
	/// <param name="record">The record.</param>
	/// <returns>The object, for example <c>{"IFACE": "Gi0/1", "MTU": 1500}</c>.</returns>
	internal static string Json(ExtractRecord record)
	{
		ArgumentNullException.ThrowIfNull(record);

		StringBuilder builder = new("{");
		for (int index = 0; index < record.Count; index++)
		{
			if (index > 0)
			{
				builder.Append(", ");
			}

			builder.Append(Quote(record.FieldNames[index])).Append(": ");
			FieldValue value = record[index];
			if (value.IsList)
			{
				builder.Append('[').Append(string.Join(", ", value.Items.Select(static item => Quote(item)))).Append(']');
				continue;
			}

			builder.Append(value.Type switch
			{
				FieldType.Text => Quote(value.Text),
				FieldType.Int or FieldType.UInt or FieldType.Bytes or FieldType.Decimal or FieldType.Bool => value.Canonical,
				_ => Quote(value.Canonical),
			});
		}

		return builder.Append('}').ToString();
	}

	/// <summary>Renders the records of a result with <see cref="Json(ExtractRecord)"/>.</summary>
	/// <param name="result">The result.</param>
	/// <returns>The rendered records.</returns>
	internal static string[] Render(ExtractResult result)
	{
		ArgumentNullException.ThrowIfNull(result);

		return [.. result.Records.Select(Json)];
	}
}
