// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.PostgreSQL;

/// <summary>
/// Defines a minimal abstraction over a <see cref="Npgsql.NpgsqlDataReader"/> row, exposing the subset of
/// data-access methods required by record-conversion delegates.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="IPostgreSqlRecord"/> is used as the parameter type of the <c>recordConvertFunc</c> delegates
/// accepted by <see cref="NpgsqlDataSourceExtensions"/> query helpers (e.g., <c>ExecuteReaderStreamAsync</c>
/// and <c>ExecuteReaderFirstAsync</c>). Callers receive one instance per result-set row and use the members
/// below to read column values by ordinal.
/// </para>
/// <para>
/// The interface is intentionally narrow: it omits synchronous bulk-read methods and exposes only the APIs
/// needed for ordinal-based, type-safe field access with optional async support.
/// </para>
/// </remarks>
/// <seealso cref="NpgsqlDataSourceExtensions"/>
public interface IPostgreSqlRecord
{
	/// <summary>Gets the number of columns in the current result-set row.</summary>
	/// <value>A non-negative integer representing the column count.</value>
	int FieldCount { get; }

	/// <summary>Gets the database-provider-specific data type name for the column at the given ordinal.</summary>
	/// <param name="i">The zero-based column ordinal.</param>
	/// <returns>A string containing the data type name as reported by the PostgreSQL database.</returns>
	string GetDataTypeName(int i);

	/// <summary>Gets the zero-based ordinal of the column with the specified name.</summary>
	/// <param name="name">The column name to look up, case-insensitively.</param>
	/// <returns>The zero-based column ordinal.</returns>
	/// <exception cref="IndexOutOfRangeException">Thrown when <paramref name="name"/> is not found in the result set.</exception>
	int GetOrdinal(string name);

	/// <summary>Gets a value indicating whether the column value at the specified ordinal is <see langword="null"/>.</summary>
	/// <param name="i">The zero-based column ordinal.</param>
	/// <returns><see langword="true"/> if the field value is <see langword="null"/>; otherwise, <see langword="false"/>.</returns>
	bool IsDBNull(int i);

	/// <summary>Asynchronously gets a value indicating whether the column at the specified ordinal is <see langword="null"/>.</summary>
	/// <param name="ordinal">The zero-based column ordinal.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns <see langword="true"/> if the column value is <see langword="null"/>.</returns>
	Task<bool> IsDBNullAsync(int ordinal, CancellationToken cancellationToken);

	/// <summary>Synchronously gets the typed value of the column at the specified ordinal.</summary>
	/// <typeparam name="T">The expected CLR type of the column value.</typeparam>
	/// <param name="ordinal">The zero-based column ordinal.</param>
	/// <returns>The value of the specified column cast to <typeparamref name="T"/>.</returns>
	/// <exception cref="InvalidCastException">Thrown when the column value cannot be cast to <typeparamref name="T"/>.</exception>
	T GetFieldValue<T>(int ordinal);

	/// <summary>Asynchronously gets the typed value of the column at the specified ordinal.</summary>
	/// <typeparam name="T">The expected CLR type of the column value.</typeparam>
	/// <param name="ordinal">The zero-based column ordinal.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the value cast to <typeparamref name="T"/>.</returns>
	/// <exception cref="InvalidCastException">Thrown when the column value cannot be cast to <typeparamref name="T"/>.</exception>
	Task<T> GetFieldValueAsync<T>(int ordinal, CancellationToken cancellationToken);
}
