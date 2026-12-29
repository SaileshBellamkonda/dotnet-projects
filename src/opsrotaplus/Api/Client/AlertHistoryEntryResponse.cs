// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Api.Client;

/// <summary>
/// Something that happened to an alert.
/// </summary>
public sealed record AlertHistoryEntryResponse
{
	/// <summary>Gets what happened.</summary>
	/// <value>What happened.</value>
	public required string Kind { get; init; }

	/// <summary>Gets the escalation run it happened in.</summary>
	/// <value>The escalation run it happened in.</value>
	public required int RunNumber { get; init; }

	/// <summary>Gets the user who did it.</summary>
	/// <value>The user who did it.</value>
	public Guid? ActorUserId { get; init; }

	/// <summary>Gets more about what happened.</summary>
	/// <value>More about what happened.</value>
	public string? Detail { get; init; }

	/// <summary>Gets when it was recorded, in UTC.</summary>
	/// <value>When it was recorded, in UTC.</value>
	public required DateTime RecordedAt { get; init; }
}
