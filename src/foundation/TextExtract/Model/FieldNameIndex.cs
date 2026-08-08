// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.ObjectModel;

namespace GoldBull.TextExtract.Model;

/// <summary>
/// An immutable, ordered set of field names with an ordinal, case-sensitive lookup, shared by all records of a result.
/// </summary>
internal sealed class FieldNameIndex
{
	private readonly Dictionary<string, int> _indexByName;

	/// <summary>
	/// Initializes the index from a copy of the names.
	/// </summary>
	/// <param name="names">The names in declaration order; they must be distinct.</param>
	internal FieldNameIndex(IReadOnlyList<string> names)
	{
		ArgumentNullException.ThrowIfNull(names);

		string[] copy = new string[names.Count];
		_indexByName = new Dictionary<string, int>(copy.Length, StringComparer.Ordinal);
		for (int i = 0; i < copy.Length; i++)
		{
			copy[i] = names[i];
			_indexByName[copy[i]] = i;
		}

		Names = Array.AsReadOnly(copy);
	}

	/// <summary>
	/// Gets the names in declaration order.
	/// </summary>
	internal ReadOnlyCollection<string> Names { get; }

	/// <summary>
	/// Finds the position of a name.
	/// </summary>
	/// <param name="name">The name to find; compared ordinally and case-sensitively.</param>
	/// <param name="index">Receives the zero-based position when the name is present.</param>
	/// <returns><see langword="true"/> when the name is present.</returns>
	internal bool TryGetIndex(string name, out int index) => _indexByName.TryGetValue(name, out index);
}
