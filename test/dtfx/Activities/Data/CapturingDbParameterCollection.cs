// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections;
using System.Data.Common;

namespace GoldBull.DTFx.Activities.Data;

/// <summary>
/// A <see cref="DbParameterCollection"/> backed by a list.
/// </summary>
internal sealed class CapturingDbParameterCollection : DbParameterCollection
{
	private readonly List<DbParameter> _items = [];

	/// <inheritdoc/>
	public override int Count => _items.Count;

	/// <inheritdoc/>
	public override object SyncRoot => ((ICollection)_items).SyncRoot;

	/// <inheritdoc/>
	public override int Add(object value)
	{
		_items.Add((DbParameter)value);
		return _items.Count - 1;
	}

	/// <inheritdoc/>
	public override void AddRange(Array values)
	{
		foreach (DbParameter value in values)
		{
			_items.Add(value);
		}
	}

	/// <inheritdoc/>
	public override void Clear() => _items.Clear();

	/// <inheritdoc/>
	public override bool Contains(object value) => _items.Contains((DbParameter)value);

	/// <inheritdoc/>
	public override bool Contains(string value) => IndexOf(value) >= 0;

	/// <inheritdoc/>
	public override void CopyTo(Array array, int index) => ((ICollection)_items).CopyTo(array, index);

	/// <inheritdoc/>
	public override IEnumerator GetEnumerator() => _items.GetEnumerator();

	/// <inheritdoc/>
	public override int IndexOf(object value) => _items.IndexOf((DbParameter)value);

	/// <inheritdoc/>
	public override int IndexOf(string parameterName) => _items.FindIndex(p => p.ParameterName == parameterName);

	/// <inheritdoc/>
	public override void Insert(int index, object value) => _items.Insert(index, (DbParameter)value);

	/// <inheritdoc/>
	public override void Remove(object value) => _items.Remove((DbParameter)value);

	/// <inheritdoc/>
	public override void RemoveAt(int index) => _items.RemoveAt(index);

	/// <inheritdoc/>
	public override void RemoveAt(string parameterName) => _items.RemoveAt(IndexOf(parameterName));

	/// <inheritdoc/>
	protected override DbParameter GetParameter(int index) => _items[index];

	/// <inheritdoc/>
	protected override DbParameter GetParameter(string parameterName) => _items[IndexOf(parameterName)];

	/// <inheritdoc/>
	protected override void SetParameter(int index, DbParameter value) => _items[index] = value;

	/// <inheritdoc/>
	protected override void SetParameter(string parameterName, DbParameter value) => _items[IndexOf(parameterName)] = value;
}
