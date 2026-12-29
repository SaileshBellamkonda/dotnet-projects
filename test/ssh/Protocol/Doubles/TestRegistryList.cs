// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections;
using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>A registry list as a list, so that a test chooses what is offered without the library's registry.</summary>
internal sealed class TestRegistryList<T>(Func<T, string> nameOf) : ISshRegistryList<T>
	where T : class
{
	private readonly List<T> _items = [];

	public int Count => _items.Count;

	public T this[int index] => _items[index];

	public IReadOnlyList<string> Names => [.. _items.Select(nameOf)];

	public bool TryGet(string name, [NotNullWhen(true)] out T? item)
	{
		item = _items.Find(candidate => nameOf(candidate) == name);

		return item is not null;
	}

	public void Add(T item) => _items.Add(item);

	public void Insert(int index, T item) => _items.Insert(index, item);

	public bool Replace(T item)
	{
		int index = _items.FindIndex(candidate => nameOf(candidate) == nameOf(item));

		if (index >= 0)
		{
			_items[index] = item;
		}

		return index >= 0;
	}

	public bool Remove(string name) => _items.RemoveAll(candidate => nameOf(candidate) == name) > 0;

	public IEnumerator<T> GetEnumerator() => _items.GetEnumerator();

	IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
