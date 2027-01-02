// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>A new calendar feed.</summary>
public sealed record CalendarFeedCreateRequest
{
	/// <summary>Gets the hash of the token of the address.</summary>
	/// <value>The SHA-256 of the token, <see cref="IOpsRotaPlusCalendarFeedStore.TokenHashLength"/> bytes.</value>
	public required ReadOnlyMemory<byte> TokenHash { get; init; }

	/// <summary>Gets what the feed shows.</summary>
	/// <value>A user or an assignment group.</value>
	public required CalendarFeedSubjectKind SubjectKind { get; init; }

	/// <summary>Gets whose shifts the feed shows.</summary>
	/// <value>A user identifier or an <see cref="AssignmentGroup.Id"/>.</value>
	public required Guid SubjectId { get; init; }
}
