// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>A calendar feed. Neither its address nor its token can be read from it.</summary>
public sealed record CalendarFeed
{
	/// <summary>Gets the identifier of the feed.</summary>
	/// <value>The identifier.</value>
	public required Guid Id { get; init; }

	/// <summary>Gets what the feed shows.</summary>
	/// <value>A user or an assignment group.</value>
	public required CalendarFeedSubjectKind SubjectKind { get; init; }

	/// <summary>Gets whose shifts the feed shows.</summary>
	/// <value>A user identifier or an <see cref="AssignmentGroup.Id"/>.</value>
	public required Guid SubjectId { get; init; }

	/// <summary>Gets who created the feed.</summary>
	/// <value>The audit actor.</value>
	public required string CreatedBy { get; init; }

	/// <summary>Gets when the feed was created.</summary>
	/// <value>The time in UTC.</value>
	public required DateTime CreatedAt { get; init; }

	/// <summary>Gets when the feed was revoked.</summary>
	/// <value>The time in UTC, or <see langword="null"/> while it is not.</value>
	public DateTime? RevokedAt { get; init; }
}
