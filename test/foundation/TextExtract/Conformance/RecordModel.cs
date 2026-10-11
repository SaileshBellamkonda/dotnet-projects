// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Conformance;

/// <summary>
/// One record in the model of section 11.3 of the TextExtract internals specification: a mapping from field name to value. The names are compared after lower-casing with the
/// invariant culture (rule 2), so they are stored lower-cased and the order in which they were given is not kept (the keys are
/// listed in ordinal order); a value is a text or a list of texts and its kind is part of the value (rule 3, <see cref="FieldValue"/>).
/// </summary>
internal sealed class RecordModel
{
	/// <summary>The text that stands for an absent list item (rule 5): the recorded outputs and the converted templates (<c>placeholder "None"</c>) represent it so.</summary>
	internal const string ABSENT_ITEM_TEXT = "None";

	private readonly SortedDictionary<string, FieldValue> _cells;

	private RecordModel(SortedDictionary<string, FieldValue> cells)
	{
		_cells = cells;
	}

	/// <summary>Gets the number of cells.</summary>
	internal int Count => _cells.Count;

	/// <summary>Gets the names of the cells, already in lower case, sorted ordinally.</summary>
	internal IReadOnlyCollection<string> Keys => _cells.Keys;

	/// <summary>Applies rule 2 of section 11.3 to one field name by converting it to lower case under the invariant culture.</summary>
	/// <param name="name">The field name as it was written.</param>
	/// <returns>The name in lower case.</returns>
	[SuppressMessage("Globalization", "CA1308:Normalize strings to uppercase", Justification = "Section 11.3 rule 2 defines the comparison of field names as lower-casing with the invariant culture.")]
	internal static string NormalizeName(string name)
	{
		ArgumentNullException.ThrowIfNull(name);
		return name.ToLowerInvariant();
	}

	/// <summary>Creates a record from a sequence of named cells and converts every name to lower case.</summary>
	/// <param name="cells">The cells, in any order.</param>
	/// <returns>The record.</returns>
	/// <exception cref="ArgumentException">Two cells end up with the same name once it is lower-cased.</exception>
	internal static RecordModel Create(IEnumerable<KeyValuePair<string, FieldValue>> cells)
	{
		ArgumentNullException.ThrowIfNull(cells);
		SortedDictionary<string, FieldValue> normalized = new(StringComparer.Ordinal);
		foreach (KeyValuePair<string, FieldValue> cell in cells)
		{
			if (!normalized.TryAdd(NormalizeName(cell.Key), cell.Value))
			{
				throw new ArgumentException("The field name '" + cell.Key + "' is the same as another name after lower-casing (section 11.3, rule 2).", nameof(cells));
			}
		}

		return new RecordModel(normalized);
	}

	/// <summary>Creates a record from cells passed inline and converts every name to lower case.</summary>
	/// <param name="cells">The cells, in any order.</param>
	/// <returns>The record.</returns>
	/// <exception cref="ArgumentException">Two cells end up with the same name once it is lower-cased.</exception>
	internal static RecordModel Of(params ReadOnlySpan<(string Name, FieldValue Value)> cells)
	{
		List<KeyValuePair<string, FieldValue>> pairs = new(cells.Length);
		foreach ((string name, FieldValue value) in cells)
		{
			pairs.Add(new KeyValuePair<string, FieldValue>(name, value));
		}

		return Create(pairs);
	}

	/// <summary>Builds the model of a record that the engine returned.</summary>
	/// <param name="record">The record.</param>
	/// <returns>The record in the model.</returns>
	internal static RecordModel FromRecord(ExtractRecord record)
	{
		ArgumentNullException.ThrowIfNull(record);
		List<KeyValuePair<string, FieldValue>> pairs = new(record.Count);
		for (int i = 0; i < record.Count; i++)
		{
			pairs.Add(new KeyValuePair<string, FieldValue>(record.FieldNames[i], record[i]));
		}

		return Create(pairs);
	}

	/// <summary>Builds a list value; an absent item (<see langword="null"/>) is read as the text <c>None</c> (rule 5).</summary>
	/// <param name="items">The items.</param>
	/// <returns>The list value.</returns>
	internal static FieldValue List(params ReadOnlySpan<string?> items)
	{
		string[] mapped = new string[items.Length];
		for (int i = 0; i < items.Length; i++)
		{
			mapped[i] = items[i] ?? ABSENT_ITEM_TEXT;
		}

		return FieldValue.FromItems(mapped);
	}

	/// <summary>Gets the value of a cell.</summary>
	/// <param name="key">The lower-cased name of the cell.</param>
	/// <param name="value">The value, when the cell exists.</param>
	/// <returns><see langword="true"/> when the record has a cell of that name.</returns>
	internal bool TryGetValue(string key, out FieldValue value)
	{
		ArgumentNullException.ThrowIfNull(key);
		return _cells.TryGetValue(key, out value);
	}
}
