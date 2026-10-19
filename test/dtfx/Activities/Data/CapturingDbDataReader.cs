// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections;
using System.Collections.ObjectModel;

namespace GoldBull.DTFx.Activities.Data;

/// <summary>
/// A <see cref="DbDataReader"/> over a canned result set, so the query activity can be run without a database.
/// </summary>
/// <remarks>
/// It implements <see cref="IDbColumnSchemaGenerator"/> because the query activity reads the column names through <c>GetColumnSchemaAsync</c>, which a plain reader does not offer.
/// </remarks>
/// <param name="columnNames">The names of the columns, in order.</param>
/// <param name="rows">The rows; every row has one value per column, and <see cref="DBNull.Value"/> stands for a null.</param>
internal sealed class CapturingDbDataReader(IReadOnlyList<string> columnNames, IReadOnlyList<object?[]> rows) : DbDataReader, IDbColumnSchemaGenerator
{
	private int _position = -1;

	private bool _closed;

	/// <inheritdoc/>
	public override int Depth => 0;

	/// <inheritdoc/>
	public override int FieldCount => columnNames.Count;

	/// <inheritdoc/>
	public override bool HasRows => rows.Count > 0;

	/// <inheritdoc/>
	public override bool IsClosed => _closed;

	/// <inheritdoc/>
	public override int RecordsAffected => -1;

	/// <inheritdoc/>
	public override object this[int ordinal] => GetValue(ordinal);

	/// <inheritdoc/>
	public override object this[string name] => GetValue(GetOrdinal(name));

	/// <inheritdoc/>
	public override bool GetBoolean(int ordinal) => (bool)GetValue(ordinal);

	/// <inheritdoc/>
	public override byte GetByte(int ordinal) => (byte)GetValue(ordinal);

	/// <inheritdoc/>
	public override long GetBytes(int ordinal, long dataOffset, byte[]? buffer, int bufferOffset, int length) => throw new NotSupportedException();

	/// <inheritdoc/>
	public override char GetChar(int ordinal) => (char)GetValue(ordinal);

	/// <inheritdoc/>
	public override long GetChars(int ordinal, long dataOffset, char[]? buffer, int bufferOffset, int length) => throw new NotSupportedException();

	/// <inheritdoc/>
	public override string GetDataTypeName(int ordinal) => GetFieldType(ordinal).Name;

	/// <inheritdoc/>
	public override DateTime GetDateTime(int ordinal) => (DateTime)GetValue(ordinal);

	/// <inheritdoc/>
	public override decimal GetDecimal(int ordinal) => (decimal)GetValue(ordinal);

	/// <inheritdoc/>
	public override double GetDouble(int ordinal) => (double)GetValue(ordinal);

	/// <inheritdoc/>
	public override IEnumerator GetEnumerator() => rows.GetEnumerator();

	/// <inheritdoc/>
	public override Type GetFieldType(int ordinal) => GetValue(ordinal).GetType();

	/// <inheritdoc/>
	public override float GetFloat(int ordinal) => (float)GetValue(ordinal);

	/// <inheritdoc/>
	public override Guid GetGuid(int ordinal) => (Guid)GetValue(ordinal);

	/// <inheritdoc/>
	public override short GetInt16(int ordinal) => (short)GetValue(ordinal);

	/// <inheritdoc/>
	public override int GetInt32(int ordinal) => (int)GetValue(ordinal);

	/// <inheritdoc/>
	public override long GetInt64(int ordinal) => (long)GetValue(ordinal);

	/// <inheritdoc/>
	public override string GetName(int ordinal) => columnNames[ordinal];

	/// <inheritdoc/>
	public override int GetOrdinal(string name)
	{
		for (int ordinal = 0; ordinal < columnNames.Count; ordinal++)
		{
			if (string.Equals(columnNames[ordinal], name, StringComparison.Ordinal))
			{
				return ordinal;
			}
		}

		throw new ArgumentOutOfRangeException(nameof(name), name, "The result set has no column with this name.");
	}

	/// <inheritdoc/>
	public override string GetString(int ordinal) => (string)GetValue(ordinal);

	/// <inheritdoc/>
	public override object GetValue(int ordinal) => rows[_position][ordinal] ?? DBNull.Value;

	/// <inheritdoc/>
	public override int GetValues(object[] values)
	{
		ArgumentNullException.ThrowIfNull(values);

		int count = Math.Min(values.Length, FieldCount);
		for (int ordinal = 0; ordinal < count; ordinal++)
		{
			values[ordinal] = GetValue(ordinal);
		}

		return count;
	}

	/// <inheritdoc/>
	public override bool IsDBNull(int ordinal) => GetValue(ordinal) is DBNull;

	/// <inheritdoc/>
	public override bool NextResult() => false;

	/// <inheritdoc/>
	public override bool Read()
	{
		_position++;
		return _position < rows.Count;
	}

	/// <inheritdoc/>
	public override void Close() => _closed = true;

	/// <inheritdoc/>
	public ReadOnlyCollection<DbColumn> GetColumnSchema() => new([.. columnNames.Select(static name => (DbColumn)new CapturingDbColumn(name))]);
}
