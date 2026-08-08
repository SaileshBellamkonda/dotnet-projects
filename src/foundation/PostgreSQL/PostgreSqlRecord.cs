// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.PostgreSQL;

/// <summary>
/// Internal implementation of <see cref="IPostgreSqlRecord"/> that wraps an active <see cref="NpgsqlDataReader"/>
/// and forwards all member calls directly to it.
/// </summary>
/// <remarks>
/// <para>
/// An instance is created for each row yielded by the internal query-execution helpers and passed to the
/// caller-supplied <c>recordConvertFunc</c> delegate. The underlying reader must remain open for the
/// lifetime of this instance.
/// </para>
/// </remarks>
/// <param name="reader">The active <see cref="NpgsqlDataReader"/> positioned on the current row.</param>
internal sealed class PostgreSqlRecord(NpgsqlDataReader reader) : IPostgreSqlRecord
{
	/// <inheritdoc/>
	public int FieldCount => reader.FieldCount;

	/// <inheritdoc/>
	public string GetDataTypeName(int i) => reader.GetDataTypeName(i);

	/// <inheritdoc/>
	public T GetFieldValue<T>(int ordinal) => reader.GetFieldValue<T>(ordinal);

	/// <inheritdoc/>
	public Task<T> GetFieldValueAsync<T>(int ordinal, CancellationToken cancellationToken) => reader.GetFieldValueAsync<T>(ordinal, cancellationToken);

	/// <inheritdoc/>
	public int GetOrdinal(string name) => reader.GetOrdinal(name);

	/// <inheritdoc/>
	public bool IsDBNull(int i) => reader.IsDBNull(i);

	/// <inheritdoc/>
	public Task<bool> IsDBNullAsync(int ordinal, CancellationToken cancellationToken) => reader.IsDBNullAsync(ordinal, cancellationToken);
}
