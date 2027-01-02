// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Export;

/// <summary>Which entries an export reads, by arrival.</summary>
public sealed record LogExportQuery
{
	/// <summary>Gets the start of the arrival window.</summary>
	/// <value>Inclusive.</value>
	public required DateTimeOffset ReceivedFrom { get; init; }

	/// <summary>Gets the end of the arrival window.</summary>
	/// <value>Exclusive.</value>
	public required DateTimeOffset ReceivedTo { get; init; }

	/// <summary>Gets the applications.</summary>
	/// <value><see langword="null"/> for all; empty for none.</value>
	public IReadOnlyList<Guid>? ApplicationIds { get; init; }

	/// <summary>Gets the lowest level.</summary>
	/// <value><see langword="null"/> for every level.</value>
	public string? MinimumLevel { get; init; }

	/// <summary>Gets the arrival time of the last entry already read.</summary>
	/// <value>With <see cref="AfterId"/>, or both <see langword="null"/>.</value>
	public DateTimeOffset? AfterReceivedAt { get; init; }

	/// <summary>Gets the id of the last entry already read.</summary>
	/// <value>The id.</value>
	public Guid? AfterId { get; init; }

	/// <summary>Gets whether exception details stay in the database.</summary>
	/// <value><see langword="true"/> for a caller who may not read them.</value>
	public bool ExcludeException { get; init; }

	/// <summary>Gets the most entries to read.</summary>
	/// <value>At least 1.</value>
	public required int Limit { get; init; }
}
