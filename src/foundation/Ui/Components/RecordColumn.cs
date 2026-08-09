// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Components;

namespace GoldBull.Ui.Components;

/// <summary>
/// One column of a <c>RecordTable</c>.
/// </summary>
/// <typeparam name="TItem">The type of the records.</typeparam>
public sealed record RecordColumn<TItem>
{
	/// <summary>
	/// Describes a column.
	/// </summary>
	/// <param name="title">The heading of the column, also used as the label of its cells on a narrow screen.</param>
	/// <exception cref="ArgumentNullException"><paramref name="title"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="title"/> is empty or white space.</exception>
	public RecordColumn(string title)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(title);

		Title = title;
	}

	/// <summary>
	/// Gets the heading of the column.
	/// </summary>
	/// <value>A non-empty <see langword="string"/>.</value>
	public string Title { get; }

	/// <summary>
	/// Gets the text of a cell.
	/// </summary>
	/// <value>A function of the record, used when there is no <see cref="Template"/>; <see langword="null"/> leaves the cell empty.</value>
	public Func<TItem, string?>? Text { get; init; }

	/// <summary>
	/// Gets the markup of a cell.
	/// </summary>
	/// <value>A template that takes the place of <see cref="Text"/>, or <see langword="null"/>.</value>
	public RenderFragment<TItem>? Template { get; init; }

	/// <summary>
	/// Gets the name under which the records can be sorted by this column.
	/// </summary>
	/// <value>A key of the caller's choosing, or <see langword="null"/> for a column that cannot be sorted.</value>
	public string? SortKey { get; init; }
}
