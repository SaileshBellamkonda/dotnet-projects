// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Internal;

/// <summary>
/// A message in the inbox of an instance, a timer included.
/// </summary>
/// <param name="Id">The id of the message.</param>
/// <param name="Sequence">The place of the message among those of its hub, which keeps the order they were sent in.</param>
/// <param name="Payload">The serialized message.</param>
/// <param name="AvailableAt">When the message can be delivered.</param>
/// <param name="CreatedAt">When the message was queued.</param>
/// <param name="RevivesTerminalInstance">Whether the message makes a failed instance claimable again.</param>
/// <param name="RevivesForRerun">Whether the message makes a finished instance claimable for a rerun.</param>
/// <param name="ApprovalId">The approval the message times out, or <see langword="null"/> for any other message.</param>
internal sealed record InMemoryMessage(
	Guid Id,
	long Sequence,
	string Payload,
	DateTime AvailableAt,
	DateTime CreatedAt,
	bool RevivesTerminalInstance,
	bool RevivesForRerun,
	string? ApprovalId);
