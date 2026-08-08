// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.TextExtract.Model;

namespace GoldBull.TextExtract;

/// <summary>
/// One emitted row of an extraction: one <see cref="FieldValue"/> per field, in field declaration order.
/// </summary>
/// <remarks>
/// <para>
/// A record is immutable. Fields are looked up by position or by name; names are compared ordinally and
/// case-sensitively, and the type offers no case-insensitive lookup. Field names are unique ignoring case, so a
/// caller that wants case-insensitive keys lower-cases <see cref="FieldNames"/> once.
/// </para>
/// <para>
/// Equality: two records are equal when they have the same field names in the same order and equal values. Values are
/// compared by their text, so the typed form that a cell of a typed field carries (<see cref="FieldValue.Type"/>) does not
/// take part in equality or in <see cref="GetHashCode"/>.
/// </para>
/// </remarks>
public sealed class ExtractRecord : IEquatable<ExtractRecord>
{
	private readonly FieldNameIndex _names;
	private readonly FieldValue[] _values;

	/// <summary>
	/// Initializes a record that takes ownership of the value array.
	/// </summary>
	/// <param name="names">The field names; shared by all records of a result.</param>
	/// <param name="values">One value per name; the caller must not change the array afterwards.</param>
	internal ExtractRecord(FieldNameIndex names, FieldValue[] values)
	{
		_names = names;
		_values = values;
	}

	/// <summary>
	/// Gets the field names in declaration order, shared by all records of a result.
	/// </summary>
	/// <value>A read-only list with one name per field.</value>
	public IReadOnlyList<string> FieldNames => _names.Names;

	/// <summary>
	/// Gets the number of fields of the record.
	/// </summary>
	/// <value>The number of values, equal to the number of <see cref="FieldNames"/>.</value>
	public int Count => _values.Length;

	/// <summary>
	/// Gets the value of the field at a position.
	/// </summary>
	/// <param name="index">The zero-based position in declaration order.</param>
	/// <value>The value of the field.</value>
	/// <exception cref="ArgumentOutOfRangeException">
	/// Thrown when <paramref name="index"/> is negative or not less than <see cref="Count"/>.
	/// </exception>
	public FieldValue this[int index]
	{
		get
		{
			ArgumentOutOfRangeException.ThrowIfNegative(index);
			ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _values.Length);
			return _values[index];
		}
	}

	/// <summary>
	/// Gets the value of the field with a name.
	/// </summary>
	/// <param name="fieldName">The field name, compared ordinally and case-sensitively.</param>
	/// <value>The value of the field.</value>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="fieldName"/> is <see langword="null"/>.</exception>
	/// <exception cref="KeyNotFoundException">Thrown when <paramref name="fieldName"/> is not a field of the record.</exception>
	public FieldValue this[string fieldName]
	{
		get
		{
			ArgumentNullException.ThrowIfNull(fieldName);

			if (!_names.TryGetIndex(fieldName, out int index))
			{
				throw new KeyNotFoundException("The record has no field named '" + fieldName + "'.");
			}

			return _values[index];
		}
	}

	/// <summary>
	/// Gets the value of the field with a name, if there is one.
	/// </summary>
	/// <param name="fieldName">The field name, compared ordinally and case-sensitively.</param>
	/// <param name="value">Receives the value of the field, or the default value when there is none.</param>
	/// <returns><see langword="true"/> when the record has a field with that name.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="fieldName"/> is <see langword="null"/>.</exception>
	public bool TryGetValue(string fieldName, out FieldValue value)
	{
		ArgumentNullException.ThrowIfNull(fieldName);

		if (_names.TryGetIndex(fieldName, out int index))
		{
			value = _values[index];
			return true;
		}

		value = default;
		return false;
	}

	/// <summary>
	/// Determines whether this record equals another record.
	/// </summary>
	/// <param name="other">The record to compare with, or <see langword="null"/>.</param>
	/// <returns>
	/// <see langword="true"/> when both records have the same names (ordinal, same order) and equal values.
	/// </returns>
	public bool Equals(ExtractRecord? other)
	{
		if (other is null)
		{
			return false;
		}

		if (ReferenceEquals(this, other))
		{
			return true;
		}

		if (_values.Length != other._values.Length)
		{
			return false;
		}

		if (!ReferenceEquals(_names, other._names))
		{
			for (int i = 0; i < _values.Length; i++)
			{
				if (!string.Equals(_names.Names[i], other._names.Names[i], StringComparison.Ordinal))
				{
					return false;
				}
			}
		}

		for (int i = 0; i < _values.Length; i++)
		{
			if (!_values[i].Equals(other._values[i]))
			{
				return false;
			}
		}

		return true;
	}

	/// <inheritdoc/>
	public override bool Equals(object? obj) => Equals(obj as ExtractRecord);

	/// <inheritdoc/>
	public override int GetHashCode()
	{
		HashCode hash = new();
		for (int i = 0; i < _values.Length; i++)
		{
			hash.Add(_names.Names[i], StringComparer.Ordinal);
			hash.Add(_values[i]);
		}

		return hash.ToHashCode();
	}

	/// <summary>
	/// Returns a text for debugging.
	/// </summary>
	/// <returns>The fields in braces, as in <c>{NAME="value", LIST=["a"]}</c>.</returns>
	public override string ToString()
	{
		StringBuilder builder = new();
		_ = builder.Append('{');
		for (int i = 0; i < _values.Length; i++)
		{
			if (i > 0)
			{
				_ = builder.Append(", ");
			}

			_ = builder.Append(_names.Names[i]).Append('=');
			_values[i].AppendQuoted(builder);
		}

		_ = builder.Append('}');
		return builder.ToString();
	}
}
