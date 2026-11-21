// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Templates.TextExtract.Conformance.InvariantFormat;

namespace GoldBull.NetTiller.Templates.TextExtract.Conformance;

/// <summary>
/// Compares the records that the parser returned with the expected ones: sequences of records in order and of the same length; per record the
/// same keys and equal values; a value is a text (an entry of <see cref="ParsedRecord.Values"/>) or a list (an entry of
/// <see cref="ParsedRecord.ListValues"/>) and the kind must match; texts are compared ordinally without trimming, normalization or case
/// folding; lists item by item. A difference is reported as one short line that names the record and the key and shows a few characters
/// around the first differing character, never a whole text.
/// </summary>
internal static class RecordComparison
{
	private const int EXCERPT_RADIUS = 24;
	private const int MAX_LISTED_ITEMS = 3;
	private const int MAX_SUMMARY_KEYS = 2;

	/// <summary>Tells whether the records that the parser returned equal the expected ones.</summary>
	/// <param name="expected">The expected records.</param>
	/// <param name="actual">The records of the parser.</param>
	/// <returns><see langword="true"/> when they are equal.</returns>
	internal static bool AreEqual(IReadOnlyList<ExpectedRecord> expected, IReadOnlyList<ParsedRecord> actual) => FindFirstDifference(expected, actual) is null;

	/// <summary>Finds the first difference between the expected records and the records of the parser.</summary>
	/// <param name="expected">The expected records.</param>
	/// <param name="actual">The records of the parser.</param>
	/// <returns><see langword="null"/> when the sequences are equal, otherwise one line that describes the first difference.</returns>
	internal static string? FindFirstDifference(IReadOnlyList<ExpectedRecord> expected, IReadOnlyList<ParsedRecord> actual)
	{
		ArgumentNullException.ThrowIfNull(expected);
		ArgumentNullException.ThrowIfNull(actual);

		int common = Math.Min(expected.Count, actual.Count);
		string countNote = expected.Count == actual.Count
			? string.Empty
			: " (the record counts also differ: expected " + Inv(expected.Count) + ", actual " + Inv(actual.Count) + ")";
		for (int i = 0; i < common; i++)
		{
			string? difference = DescribeRecordDifference(expected[i], actual[i]);
			if (difference is not null)
			{
				return "record " + Inv(i + 1) + " of " + Inv(expected.Count) + ", " + difference + countNote;
			}
		}

		if (expected.Count == actual.Count)
		{
			return null;
		}

		return actual.Count > expected.Count
			? "expected " + Inv(expected.Count) + " records but got " + Inv(actual.Count) + "; the first extra record is record " + Inv(expected.Count + 1) + " " + Summarize(actual[expected.Count])
			: "expected " + Inv(expected.Count) + " records but got " + Inv(actual.Count) + "; the first missing record is record " + Inv(actual.Count + 1) + " " + Summarize(expected[actual.Count]);
	}

	private static string? DescribeRecordDifference(ExpectedRecord expected, ParsedRecord actual)
	{
		SortedSet<string> keys = new(expected.Keys, StringComparer.Ordinal);
		keys.UnionWith(actual.Values.Keys);
		keys.UnionWith(actual.ListValues.Keys);
		foreach (string key in keys)
		{
			bool hasExpected = expected.TryGetValue(key, out FieldValue expectedValue);
			bool isText = actual.Values.TryGetValue(key, out string? text);
			bool isList = actual.ListValues.TryGetValue(key, out IReadOnlyList<string>? items);
			if (isText && isList)
			{
				return "key '" + key + "' is in both Values and ListValues";
			}

			if (!isText && !isList)
			{
				return "key '" + key + "' is missing; expected " + Format(expectedValue);
			}

			FieldValue actualValue = isList ? FieldValue.FromItems(items!) : FieldValue.FromText(text!);
			if (!hasExpected)
			{
				return "key '" + key + "' is not expected; got " + Format(actualValue);
			}

			string? difference = DescribeValueDifference(expectedValue, actualValue);
			if (difference is not null)
			{
				return "key '" + key + "': " + difference;
			}
		}

		return null;
	}

	private static string? DescribeValueDifference(FieldValue expected, FieldValue actual)
	{
		if (expected.IsList != actual.IsList)
		{
			return "expected " + Kind(expected) + " " + Format(expected) + " but was " + Kind(actual) + " " + Format(actual);
		}

		if (!expected.IsList)
		{
			return DescribeTextDifference(expected.Text, actual.Text);
		}

		int common = Math.Min(expected.Items.Count, actual.Items.Count);
		for (int i = 0; i < common; i++)
		{
			string? difference = DescribeTextDifference(expected.Items[i], actual.Items[i]);
			if (difference is not null)
			{
				return "list item " + Inv(i + 1) + " " + difference;
			}
		}

		if (expected.Items.Count == actual.Items.Count)
		{
			return null;
		}

		return "expected a list of " + Inv(expected.Items.Count) + " items but was a list of " + Inv(actual.Items.Count) + " items"
			+ (actual.Items.Count > expected.Items.Count
				? "; the first extra item is " + Excerpt(actual.Items[expected.Items.Count], 0)
				: "; the first missing item is " + Excerpt(expected.Items[actual.Items.Count], 0));
	}

	private static string? DescribeTextDifference(string expected, string actual)
	{
		int index = FirstDifference(expected, actual);
		return index < 0
			? null
			: "expected " + Excerpt(expected, index) + " but was " + Excerpt(actual, index) + " (first difference at character " + Inv(index) + ")";
	}

	private static int FirstDifference(string expected, string actual)
	{
		if (string.Equals(expected, actual, StringComparison.Ordinal))
		{
			return -1;
		}

		int common = Math.Min(expected.Length, actual.Length);
		for (int i = 0; i < common; i++)
		{
			if (expected[i] != actual[i])
			{
				return i;
			}
		}

		return common;
	}

	private static string Kind(FieldValue value) => value.IsList ? "a list" : "a text";

	private static string Format(FieldValue value)
	{
		if (!value.IsList)
		{
			return Excerpt(value.Text, 0);
		}

		StringBuilder builder = new("[");
		builder.Append(Inv(value.Items.Count)).Append(value.Items.Count == 1 ? " item" : " items");
		for (int i = 0; i < Math.Min(value.Items.Count, MAX_LISTED_ITEMS); i++)
		{
			builder.Append(i == 0 ? ": " : ", ").Append(Excerpt(value.Items[i], 0));
		}

		if (value.Items.Count > MAX_LISTED_ITEMS)
		{
			builder.Append(", ...");
		}

		return builder.Append(']').ToString();
	}

	private static string Summarize(ExpectedRecord record)
	{
		List<KeyValuePair<string, FieldValue>> cells = new(record.Count);
		foreach (string key in record.Keys)
		{
			record.TryGetValue(key, out FieldValue value);
			cells.Add(new KeyValuePair<string, FieldValue>(key, value));
		}

		return Summarize(cells);
	}

	private static string Summarize(ParsedRecord record)
	{
		SortedDictionary<string, FieldValue> cells = new(StringComparer.Ordinal);
		foreach (KeyValuePair<string, string> value in record.Values)
		{
			cells[value.Key] = FieldValue.FromText(value.Value);
		}

		foreach (KeyValuePair<string, IReadOnlyList<string>> list in record.ListValues)
		{
			cells[list.Key] = FieldValue.FromItems(list.Value);
		}

		return Summarize(cells);
	}

	private static string Summarize(IEnumerable<KeyValuePair<string, FieldValue>> cells)
	{
		StringBuilder builder = new("{");
		int listed = 0;
		foreach (KeyValuePair<string, FieldValue> cell in cells)
		{
			if (listed == MAX_SUMMARY_KEYS)
			{
				builder.Append(", ...");
				break;
			}

			builder.Append(listed == 0 ? string.Empty : ", ").Append(cell.Key).Append('=').Append(Format(cell.Value));
			listed++;
		}

		return builder.Append('}').ToString();
	}

	/// <summary>Quotes the characters of a text around an index: a window of a few characters on each side, escaped, with an ellipsis where text was left out.</summary>
	private static string Excerpt(string text, int index)
	{
		int start = Math.Max(0, index - EXCERPT_RADIUS);
		int end = Math.Min(text.Length, index + EXCERPT_RADIUS);
		StringBuilder builder = new("\"");
		if (start > 0)
		{
			builder.Append("...");
		}

		for (int i = start; i < end; i++)
		{
			AppendEscaped(builder, text[i]);
		}

		if (end < text.Length)
		{
			builder.Append("...");
		}

		return builder.Append('"').ToString();
	}

	private static void AppendEscaped(StringBuilder builder, char c)
	{
		switch (c)
		{
			case '"':
				builder.Append("\\\"");
				break;
			case '\\':
				builder.Append("\\\\");
				break;
			case '\r':
				builder.Append("\\r");
				break;
			case '\n':
				builder.Append("\\n");
				break;
			case '\t':
				builder.Append("\\t");
				break;
			default:
				if (char.IsControl(c))
				{
					builder.Append("\\u").Append(((int)c).ToString("X4", CultureInfo.InvariantCulture));
				}
				else
				{
					builder.Append(c);
				}

				break;
		}
	}
}
