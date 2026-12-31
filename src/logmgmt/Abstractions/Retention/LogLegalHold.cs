// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Retention;

/// <summary>A record that forbids removing the months its range overlaps, until it is released.</summary>
public sealed record LogLegalHold
{
	/// <summary>Gets the id.</summary>
	/// <value>The id of the hold.</value>
	public required Guid Id { get; init; }

	/// <summary>Gets the application the hold is for.</summary>
	/// <value>The application id, or <see langword="null"/> for all applications. The whole month is kept either way.</value>
	public Guid? ApplicationId { get; init; }

	/// <summary>Gets the start of the held range.</summary>
	/// <value>The start, inclusive.</value>
	public required DateTimeOffset From { get; init; }

	/// <summary>Gets the end of the held range.</summary>
	/// <value>The end, exclusive.</value>
	public required DateTimeOffset To { get; init; }

	/// <summary>Gets why the data is held.</summary>
	/// <value>The reason.</value>
	public required string Reason { get; init; }

	/// <summary>Gets when the hold was placed.</summary>
	/// <value>The time.</value>
	public required DateTimeOffset PlacedAt { get; init; }

	/// <summary>Gets who placed the hold.</summary>
	/// <value>The actor.</value>
	public required string PlacedBy { get; init; }

	/// <summary>Gets when the hold was released.</summary>
	/// <value>The time, or <see langword="null"/> while the hold is in force.</value>
	public DateTimeOffset? ReleasedAt { get; init; }

	/// <summary>Gets who released the hold.</summary>
	/// <value>The actor, or <see langword="null"/> while the hold is in force.</value>
	public string? ReleasedBy { get; init; }

	/// <summary>Gets why the hold was released.</summary>
	/// <value>The reason, or <see langword="null"/> while the hold is in force.</value>
	public string? ReleaseReason { get; init; }
}
