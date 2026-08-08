// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Model;

/// <summary>
/// Compares key tuples, the values of the key fields of a record, element by element and ordinally.
/// </summary>
/// <remarks>
/// <para>
/// The empty text is a valid element. Two tuples are equal when they have the same length and ordinal-equal texts at
/// every position; no separator is involved, so no two different tuples can collide.
/// </para>
/// </remarks>
internal sealed class KeyTupleComparer : IEqualityComparer<string[]>
{
	/// <summary>
	/// Gets the shared comparer.
	/// </summary>
	internal static KeyTupleComparer Instance { get; } = new();

	/// <inheritdoc/>
	public bool Equals(string[]? x, string[]? y)
	{
		if (ReferenceEquals(x, y))
		{
			return true;
		}

		if (x is null || y is null || x.Length != y.Length)
		{
			return false;
		}

		for (int i = 0; i < x.Length; i++)
		{
			if (!string.Equals(x[i], y[i], StringComparison.Ordinal))
			{
				return false;
			}
		}

		return true;
	}

	/// <inheritdoc/>
	public int GetHashCode(string[] obj)
	{
		ArgumentNullException.ThrowIfNull(obj);

		HashCode hash = new();
		foreach (string item in obj)
		{
			hash.Add(item, StringComparer.Ordinal);
		}

		return hash.ToHashCode();
	}
}
