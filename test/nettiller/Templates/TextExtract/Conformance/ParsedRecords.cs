// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Conformance;

/// <summary>
/// Builds the <see cref="ParsedRecord"/> values that the tests of the comparison and of the fixture runner hand to the code under test.
/// </summary>
internal static class ParsedRecords
{
	/// <summary>Creates a record with scalar values only.</summary>
	/// <param name="cells">The keys and their texts.</param>
	/// <returns>The record.</returns>
	internal static ParsedRecord Scalars(params ReadOnlySpan<(string Key, string Value)> cells)
	{
		Dictionary<string, string> values = new(StringComparer.Ordinal);
		foreach ((string key, string value) in cells)
		{
			values[key] = value;
		}

		return new ParsedRecord(values, new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal));
	}

	/// <summary>Creates a record with scalar values and list values.</summary>
	/// <param name="values">The scalar entries.</param>
	/// <param name="lists">The list entries.</param>
	/// <returns>The record.</returns>
	internal static ParsedRecord Of(IReadOnlyDictionary<string, string> values, IReadOnlyDictionary<string, IReadOnlyList<string>> lists)
	{
		ArgumentNullException.ThrowIfNull(values);
		ArgumentNullException.ThrowIfNull(lists);

		return new ParsedRecord(values, lists);
	}

	/// <summary>Creates a record with list values only.</summary>
	/// <param name="key">The key of the list.</param>
	/// <param name="items">The items of the list.</param>
	/// <returns>The record.</returns>
	internal static ParsedRecord List(string key, params IReadOnlyList<string> items)
	{
		ArgumentNullException.ThrowIfNull(key);
		ArgumentNullException.ThrowIfNull(items);

		return new ParsedRecord(
			new Dictionary<string, string>(StringComparer.Ordinal),
			new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal) { [key] = items });
	}
}
