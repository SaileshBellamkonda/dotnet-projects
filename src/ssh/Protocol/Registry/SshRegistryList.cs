// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections;

namespace GoldBull.Ssh.Protocol.Registry;

/// <summary>
/// The list of one kind of item of a registry.
/// </summary>
/// <typeparam name="T">The kind of item.</typeparam>
/// <remarks>
/// <para>
/// A package that has items of its own to hold by name, in order, can use it too.
/// </para>
/// <para>
/// Specification: RFC 4251 section 6.
/// </para>
/// </remarks>
public sealed class SshRegistryList<T> : ISshRegistryList<T>
	where T : class
{
	private readonly Func<T, string> _nameOf;

	private readonly Func<T, T?>? _narrow;

	private readonly string? _profile;

	private bool _sealed;

	private readonly List<T> _items = [];

	private string[]? _names;

	/// <summary>
	/// Initializes a new instance of the <see cref="SshRegistryList{T}"/> class.
	/// </summary>
	/// <param name="nameOf">Gives the name of an item. The name of an item must not change.</param>
	public SshRegistryList(Func<T, string> nameOf)
	{
		ArgumentNullException.ThrowIfNull(nameOf);

		_nameOf = nameOf;
	}

	internal SshRegistryList(Func<T, string> nameOf, string? profile, Func<T, T?>? narrow)
		: this(nameOf)
	{
		_profile = profile;
		_narrow = narrow;
	}

	/// <inheritdoc/>
	public int Count => _items.Count;

	/// <inheritdoc/>
	public IReadOnlyList<string> Names => _names ??= [.. _items.Select(_nameOf)];

	/// <inheritdoc/>
	public T this[int index] => _items[index];

	/// <inheritdoc/>
	public bool TryGet(string name, [NotNullWhen(true)] out T? item)
	{
		ArgumentNullException.ThrowIfNull(name);

		int index = IndexOf(name);
		item = index < 0 ? null : _items[index];

		return index >= 0;
	}

	/// <inheritdoc/>
	public void Add(T item) => Insert(_items.Count, item);

	/// <inheritdoc/>
	public void Insert(int index, T item)
	{
		item = Allowed(item);
		string name = Checked(item);

		if (IndexOf(name) >= 0)
		{
			throw new ArgumentException($"The list already has an item named '{name}'.", nameof(item));
		}

		_items.Insert(index, item);
		_names = null;
	}

	/// <inheritdoc/>
	public bool Replace(T item)
	{
		item = Allowed(item);
		int index = IndexOf(Checked(item));

		if (index >= 0)
		{
			_items[index] = item;
		}

		return index >= 0;
	}

	/// <inheritdoc/>
	public bool Remove(string name)
	{
		ArgumentNullException.ThrowIfNull(name);

		int index = IndexOf(name);

		if (index >= 0)
		{
			_items.RemoveAt(index);
			_names = null;
		}

		return index >= 0;
	}

	/// <inheritdoc/>
	public IEnumerator<T> GetEnumerator() => _items.GetEnumerator();

	IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

	// Under a profile: an application's own item has no instance to compare with, so nothing comes in after the start.
	internal void Seal() => _sealed = _narrow is not null;

	private T Allowed(T item)
	{
		ArgumentNullException.ThrowIfNull(item);

		if (_sealed)
		{
			throw new InvalidOperationException($"Under the profile '{_profile}' the registry takes nothing in after it is made.");
		}

		return _narrow is null
			? item
			: _narrow(item) ?? throw new InvalidOperationException($"The profile '{_profile}' does not allow '{_nameOf(item)}'.");
	}

	private string Checked(T item)
	{
		ArgumentNullException.ThrowIfNull(item);

		string name = _nameOf(item);

		return SshNames.IsValid(name) ? name : throw new ArgumentException($"'{name}' is not a valid name.", nameof(item));
	}

	private int IndexOf(string name) => _items.FindIndex(item => string.Equals(_nameOf(item), name, StringComparison.Ordinal));
}
