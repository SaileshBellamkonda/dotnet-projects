// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DataSources;

/// <summary>The answer to a query. Only a successful result has columns and rows.</summary>
public sealed class DataResult
{
	private DataResult()
	{
	}

	/// <summary>Gets the outcome of the read.</summary>
	/// <value>The status.</value>
	public DataStatus Status { get; private init; }

	/// <summary>Gets the columns.</summary>
	/// <value>Empty unless the status is <see cref="DataStatus.Ok"/>.</value>
	public IReadOnlyList<DataField> Columns { get; private init; } = [];

	/// <summary>Gets the rows.</summary>
	/// <value>Empty unless the status is <see cref="DataStatus.Ok"/>.</value>
	public IReadOnlyList<DataRow> Rows { get; private init; } = [];

	/// <summary>Gets a value indicating whether there are more rows than the result holds.</summary>
	/// <value><see langword="true"/> when rows were left out.</value>
	public bool IsTruncated { get; private init; }

	/// <summary>Gets when the data was read.</summary>
	/// <value>The instant of the read.</value>
	public DateTimeOffset AsOf { get; private init; }

	/// <summary>Gets how long the source asks to wait before the next read.</summary>
	/// <value><see langword="null"/> when the source says nothing.</value>
	public TimeSpan? RetryAfter { get; private init; }

	/// <summary>Makes a successful result.</summary>
	/// <param name="columns">The columns.</param>
	/// <param name="rows">The rows, each with one cell per column.</param>
	/// <param name="asOf">When the data was read.</param>
	/// <param name="isTruncated">Whether rows were left out.</param>
	/// <returns>The result.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="columns"/> or <paramref name="rows"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when a row has another number of cells than there are columns.</exception>
	public static DataResult Success(IReadOnlyList<DataField> columns, IReadOnlyList<DataRow> rows, DateTimeOffset asOf, bool isTruncated = false)
	{
		ArgumentNullException.ThrowIfNull(columns);
		ArgumentNullException.ThrowIfNull(rows);

		if (rows.Any(row => row.Values.Count != columns.Count))
		{
			throw new ArgumentException("Every row has one cell per column.", nameof(rows));
		}

		return new DataResult { Columns = columns, Rows = rows, AsOf = asOf, IsTruncated = isTruncated };
	}

	/// <summary>Makes the result of a read that returned no data.</summary>
	/// <param name="status">Why there is none; not <see cref="DataStatus.Ok"/>.</param>
	/// <param name="asOf">When the read was made.</param>
	/// <param name="retryAfter">How long the source asks to wait, or <see langword="null"/>.</param>
	/// <returns>The result.</returns>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="status"/> is <see cref="DataStatus.Ok"/>.</exception>
	public static DataResult Failure(DataStatus status, DateTimeOffset asOf, TimeSpan? retryAfter = null)
	{
		ArgumentOutOfRangeException.ThrowIfEqual((int)status, (int)DataStatus.Ok, nameof(status));

		return new DataResult { Status = status, AsOf = asOf, RetryAfter = retryAfter };
	}
}
