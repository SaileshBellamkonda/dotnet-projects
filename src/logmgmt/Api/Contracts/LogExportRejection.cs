// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Api.Contracts;

/// <summary>Entries of one batch that the receiver rejected. They are not sent again by themselves.</summary>
public sealed record LogExportRejection
{
	/// <summary>Gets the arrival time of the first entry of the batch.</summary>
	/// <value>Inclusive.</value>
	public required DateTimeOffset ReceivedFrom { get; init; }

	/// <summary>Gets the arrival time of the last entry of the batch.</summary>
	/// <value>Inclusive.</value>
	public required DateTimeOffset ReceivedTo { get; init; }

	/// <summary>Gets how many were rejected.</summary>
	/// <value>The count.</value>
	public required long Count { get; init; }

	/// <summary>Gets what the receiver said.</summary>
	/// <value>Its message, or <see langword="null"/>.</value>
	public string? Message { get; init; }
}
