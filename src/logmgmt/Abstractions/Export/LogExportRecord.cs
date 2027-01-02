// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Export;

/// <summary>What one sent batch covered. It stays after retention drops the entries.</summary>
public sealed record LogExportRecord
{
	/// <summary>Gets the destination name.</summary>
	/// <value>Up to 255 characters.</value>
	public required string Destination { get; init; }

	/// <summary>Gets the arrival time of the first entry of the batch.</summary>
	/// <value>Inclusive.</value>
	public required DateTimeOffset ReceivedFrom { get; init; }

	/// <summary>Gets the arrival time of the last entry of the batch.</summary>
	/// <value>Inclusive.</value>
	public required DateTimeOffset ReceivedTo { get; init; }

	/// <summary>Gets the number of entries sent.</summary>
	/// <value>Rejected ones included.</value>
	public required int EntryCount { get; init; }

	/// <summary>Gets the number of entries the receiver rejected.</summary>
	/// <value>The count.</value>
	public required int RejectedCount { get; init; }

	/// <summary>Gets who exported.</summary>
	/// <value>The caller.</value>
	public required string Actor { get; init; }
}
