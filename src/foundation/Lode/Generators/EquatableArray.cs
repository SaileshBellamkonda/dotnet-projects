// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections;
using System.Collections.Immutable;

namespace GoldBull.Lode.Generators;

/// <summary>
/// An array that compares by its elements, so that the incremental driver can cache models.
/// </summary>
internal readonly struct EquatableArray<T>(ImmutableArray<T> items) : IEquatable<EquatableArray<T>>, IEnumerable<T>
	where T : IEquatable<T>
{
	private ImmutableArray<T> Items => items.IsDefault ? ImmutableArray<T>.Empty : items;

	public int Count => Items.Length;

	public T this[int index] => Items[index];

	public bool Equals(EquatableArray<T> other)
		=> Items.SequenceEqual(other.Items);

	public override bool Equals(object? obj)
		=> obj is EquatableArray<T> other && Equals(other);

	public override int GetHashCode()
		=> Items.Aggregate(Items.Length, static (hash, item) => unchecked((hash * 31) + (item?.GetHashCode() ?? 0)));

	public IEnumerator<T> GetEnumerator()
		=> ((IEnumerable<T>)Items).GetEnumerator();

	IEnumerator IEnumerable.GetEnumerator()
		=> GetEnumerator();
}
