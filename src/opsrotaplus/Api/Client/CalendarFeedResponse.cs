// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Api.Client;

/// <summary>A calendar feed. It holds nothing that gives access to the feed.</summary>
public sealed record CalendarFeedResponse
{
	/// <summary>Gets the identifier of the feed.</summary>
	/// <value>The identifier.</value>
	public required Guid Id { get; init; }

	/// <summary>Gets what the feed is of.</summary>
	/// <value><c>user</c> or <c>group</c>.</value>
	public required string SubjectKind { get; init; }

	/// <summary>Gets the person or the assignment group.</summary>
	/// <value>Its identifier.</value>
	public required Guid SubjectId { get; init; }

	/// <summary>Gets who created the feed.</summary>
	/// <value>The name of the caller at that time.</value>
	public required string CreatedBy { get; init; }

	/// <summary>Gets when the feed was created.</summary>
	/// <value>A UTC instant.</value>
	public required DateTime CreatedAt { get; init; }

	/// <summary>Gets when the feed was revoked.</summary>
	/// <value>A UTC instant, or <see langword="null"/> while the feed works.</value>
	public DateTime? RevokedAt { get; init; }
}
