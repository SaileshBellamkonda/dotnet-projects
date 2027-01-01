// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Export;

/// <summary>The outcome of one batch that a receiver accepted.</summary>
public sealed record LogExportSendResult
{
	/// <summary>Gets how many entries, from the first, are dealt with.</summary>
	/// <value>Sent and too large ones.</value>
	public required int Consumed { get; init; }

	/// <summary>Gets how many entries were sent.</summary>
	/// <value>0 when every consumed one was too large.</value>
	public required int Sent { get; init; }

	/// <summary>Gets the index of the first entry sent.</summary>
	/// <value>Meaningful when <see cref="Sent"/> is more than 0.</value>
	public int FirstSent { get; init; }

	/// <summary>Gets how many the receiver rejected.</summary>
	/// <value>From its partial success.</value>
	public long Rejected { get; init; }

	/// <summary>Gets what the receiver said about them.</summary>
	/// <value>Its error message, or <see langword="null"/>.</value>
	public string? Message { get; init; }

	/// <summary>Gets the entries left out because one alone exceeds the batch size.</summary>
	/// <value>Their ids.</value>
	public IReadOnlyList<Guid> TooLarge { get; init; } = [];
}
