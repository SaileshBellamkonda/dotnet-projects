// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Api.Contracts;

/// <summary>What to export, and where to.</summary>
public sealed record LogExportRequest
{
	/// <summary>Gets the name of a configured destination.</summary>
	/// <value>The name.</value>
	public required string Destination { get; init; }

	/// <summary>Gets the start of the arrival window.</summary>
	/// <value>Inclusive; required.</value>
	public DateTimeOffset? ReceivedFrom { get; init; }

	/// <summary>Gets the end of the arrival window.</summary>
	/// <value>Exclusive; required, and at least the grace period in the past.</value>
	public DateTimeOffset? ReceivedTo { get; init; }

	/// <summary>Gets the applications.</summary>
	/// <value><see langword="null"/> for every one the caller may read.</value>
	public IReadOnlyList<Guid>? ApplicationIds { get; init; }

	/// <summary>Gets the lowest level.</summary>
	/// <value><see langword="null"/> for every level.</value>
	public string? MinimumLevel { get; init; }

	/// <summary>Gets where to go on.</summary>
	/// <value>The cursor of the last answer for the same request, or <see langword="null"/>.</value>
	public string? Cursor { get; init; }
}
