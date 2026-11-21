// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Conformance;

/// <summary>
/// One expected record of a fixture: a mapping from field name to value. The names are compared after lower-casing with the invariant culture,
/// so they are stored lower-cased and listed in ordinal order; a value is a text or a list of texts, and its kind is part of the value
/// (<see cref="FieldValue"/>).
/// </summary>
internal sealed class ExpectedRecord
{
	private readonly SortedDictionary<string, FieldValue> _cells;

	private ExpectedRecord(SortedDictionary<string, FieldValue> cells)
	{
		_cells = cells;
	}

	/// <summary>Gets the number of cells.</summary>
	internal int Count => _cells.Count;

	/// <summary>Gets the names of the cells, already in lower case, sorted ordinally.</summary>
	internal IReadOnlyCollection<string> Keys => _cells.Keys;

	/// <summary>Converts one field name to lower case under the invariant culture.</summary>
	/// <param name="name">The field name as it was written.</param>
	/// <returns>The name in lower case.</returns>
	[SuppressMessage("Globalization", "CA1308:Normalize strings to uppercase", Justification = "The keys of a ParsedRecord are lower case by contract, so the expected names are normalized to lower case.")]
	internal static string NormalizeName(string name)
	{
		ArgumentNullException.ThrowIfNull(name);

		return name.ToLowerInvariant();
	}

	/// <summary>Creates a record from a sequence of named cells and converts every name to lower case.</summary>
	/// <param name="cells">The cells, in any order.</param>
	/// <returns>The record.</returns>
	/// <exception cref="ArgumentException">Two cells end up with the same name once it is lower-cased.</exception>
	internal static ExpectedRecord Create(IEnumerable<KeyValuePair<string, FieldValue>> cells)
	{
		ArgumentNullException.ThrowIfNull(cells);

		SortedDictionary<string, FieldValue> normalized = new(StringComparer.Ordinal);
		foreach (KeyValuePair<string, FieldValue> cell in cells)
		{
			if (!normalized.TryAdd(NormalizeName(cell.Key), cell.Value))
			{
				throw new ArgumentException("The field name '" + cell.Key + "' is the same as another name after lower-casing.", nameof(cells));
			}
		}

		return new ExpectedRecord(normalized);
	}

	/// <summary>Creates a record from cells passed inline and converts every name to lower case.</summary>
	/// <param name="cells">The cells, in any order.</param>
	/// <returns>The record.</returns>
	/// <exception cref="ArgumentException">Two cells end up with the same name once it is lower-cased.</exception>
	internal static ExpectedRecord Of(params ReadOnlySpan<(string Name, FieldValue Value)> cells)
	{
		List<KeyValuePair<string, FieldValue>> pairs = new(cells.Length);
		foreach ((string name, FieldValue value) in cells)
		{
			pairs.Add(new KeyValuePair<string, FieldValue>(name, value));
		}

		return Create(pairs);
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
