// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections;

namespace GoldBull.CodeTools.Logging;

/// <summary>
/// An immutable array with structural equality, so incremental-generator models that hold collections compare by value.
/// </summary>
/// <typeparam name="T">The element type; elements are compared with <see cref="EqualityComparer{T}.Default"/>.</typeparam>
internal readonly struct EquatableArray<T> : IEquatable<EquatableArray<T>>, IEnumerable<T>
{
	private readonly T[]? _items;

	public EquatableArray(IEnumerable<T> items)
	{
		_items = items.ToArray();
	}

	public static EquatableArray<T> Empty { get; } = new([]);

	public int Length => _items?.Length ?? 0;

	public T this[int index] => (_items ?? [])[index];

	public bool Equals(EquatableArray<T> other)
	{
		T[] left = _items ?? [];
		T[] right = other._items ?? [];

		if (left.Length != right.Length)
		{
			return false;
		}

		EqualityComparer<T> comparer = EqualityComparer<T>.Default;

		for (int i = 0; i < left.Length; i++)
		{
			if (!comparer.Equals(left[i], right[i]))
			{
				return false;
			}
		}

		return true;
	}

	public override bool Equals(object? obj) => obj is EquatableArray<T> other && Equals(other);

	public override int GetHashCode()
	{
		int hash = 17;

		foreach (T item in _items ?? [])
		{
			hash = unchecked((hash * 31) + (item is null ? 0 : item.GetHashCode()));
		}

		return hash;
	}

	/// <summary>
	/// Gets a struct enumerator, which <c>foreach</c> picks over the interface one so that looping over an array allocates nothing.
	/// </summary>
	/// <returns>The enumerator.</returns>
	public Enumerator GetEnumerator() => new(_items ?? []);

	IEnumerator<T> IEnumerable<T>.GetEnumerator() => ((IEnumerable<T>)(_items ?? [])).GetEnumerator();

	IEnumerator IEnumerable.GetEnumerator() => ((IEnumerable<T>)(_items ?? [])).GetEnumerator();

	public static bool operator ==(EquatableArray<T> left, EquatableArray<T> right) => left.Equals(right);

	public static bool operator !=(EquatableArray<T> left, EquatableArray<T> right) => !left.Equals(right);

	/// <summary>
	/// Walks the elements of an <see cref="EquatableArray{T}"/> without allocating.
	/// </summary>
	internal struct Enumerator
	{
		private readonly T[] _items;
		private int _index;

		internal Enumerator(T[] items)
		{
			_items = items;
			_index = -1;
		}

		/// <summary>
		/// Gets the element the enumerator is at.
		/// </summary>
		public readonly T Current => _items[_index];

		/// <summary>
		/// Moves to the next element.
		/// </summary>
		/// <returns><see langword="true"/> while there is an element.</returns>
		public bool MoveNext() => ++_index < _items.Length;
	}
}
