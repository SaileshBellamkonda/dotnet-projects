// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Linting;

/// <summary>
/// The elements of one alternative of a pattern, in order.
/// </summary>
internal sealed class PatternSequence
{
	/// <summary>
	/// Initializes the sequence and works out which characters can start it.
	/// </summary>
	/// <param name="items">The elements; the array is not copied or changed.</param>
	internal PatternSequence(PatternItem[] items)
	{
		Items = items;
		CharacterSet first = CharacterSet.Empty;
		bool nullable = true;
		foreach (PatternItem item in items)
		{
			first = first.Union(item.First);
			if (!item.IsNullable)
			{
				nullable = false;
				break;
			}
		}

		First = first;
		IsNullable = nullable;
	}

	/// <summary>
	/// Gets the elements.
	/// </summary>
	internal PatternItem[] Items { get; }

	/// <summary>
	/// Gets the characters that can start a non-empty match of the sequence.
	/// </summary>
	internal CharacterSet First { get; }

	/// <summary>
	/// Gets a value that tells whether the sequence can match the empty text.
	/// </summary>
	internal bool IsNullable { get; }
}
