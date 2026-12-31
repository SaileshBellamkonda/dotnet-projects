// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Sqs;

/// <summary>A message for <c>Sqs/Send</c>.</summary>
/// <param name="Connection">The name of a connection of type <c>sqs</c>.</param>
/// <param name="Queue">The name of the queue; the name of a FIFO queue ends in <c>.fifo</c>.</param>
/// <param name="Body">The body.</param>
/// <param name="MessageId">
/// The id of the message, sent in the message attribute <c>goldbull-message-id</c> and, to a FIFO queue, as the deduplication id. A workflow
/// passes <c>context.NewGuid()</c>, so a retry sends the same id.
/// </param>
/// <param name="GroupId">The message group, which a FIFO queue needs, or <see langword="null"/> for none.</param>
/// <param name="Attributes">Further message attributes, sent as text, or <see langword="null"/> for none.</param>
/// <param name="Delay">
/// How long the message stays invisible, at most 15 minutes and not for a FIFO queue, or <see langword="null"/> for the delay of the queue.
/// </param>
public sealed record SqsSendRequestV1(
	[ConnectionName("sqs")] string Connection,
	string Queue,
	string Body,
	string MessageId,
	string? GroupId = null,
	IReadOnlyDictionary<string, string>? Attributes = null,
	TimeSpan? Delay = null) : BaseInput;
