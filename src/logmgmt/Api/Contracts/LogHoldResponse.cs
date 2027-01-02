// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Api.Contracts;

/// <summary>A legal hold.</summary>
public sealed record LogHoldResponse
{
	/// <summary>Gets the id.</summary>
	public required Guid Id { get; init; }

	/// <summary>Gets the application, absent for all applications. The whole month is kept either way.</summary>
	public Guid? ApplicationId { get; init; }

	/// <summary>Gets the start of the held range, inclusive.</summary>
	public required DateTimeOffset From { get; init; }

	/// <summary>Gets the end of the held range, exclusive.</summary>
	public required DateTimeOffset To { get; init; }

	/// <summary>Gets why the data is held.</summary>
	public required string Reason { get; init; }

	/// <summary>Gets when the hold was placed.</summary>
	public required DateTimeOffset PlacedAt { get; init; }

	/// <summary>Gets who placed the hold.</summary>
	public required string PlacedBy { get; init; }

	/// <summary>Gets when the hold was released, absent while it is in force.</summary>
	public DateTimeOffset? ReleasedAt { get; init; }

	/// <summary>Gets who released the hold.</summary>
	public string? ReleasedBy { get; init; }

	/// <summary>Gets why the hold was released.</summary>
	public string? ReleaseReason { get; init; }
}
