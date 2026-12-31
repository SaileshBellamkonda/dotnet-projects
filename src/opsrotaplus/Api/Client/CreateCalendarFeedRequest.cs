// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Serialization;

namespace GoldBull.OpsRotaPlus.Api.Client;

/// <summary>Asks for a calendar feed of the on-call times of a person or of an assignment group.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CreateCalendarFeedRequest
{
	/// <summary>Gets what the feed is of.</summary>
	/// <value><c>user</c> or <c>group</c>, where a group is an assignment group.</value>
	public required string SubjectKind { get; init; }

	/// <summary>Gets the person or the assignment group.</summary>
	/// <value>Its identifier.</value>
	public required Guid SubjectId { get; init; }
}
