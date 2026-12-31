// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Sqs;

/// <summary>A message that the service accepted.</summary>
/// <param name="Queue">The queue.</param>
/// <param name="MessageId">The id the message was sent with.</param>
/// <param name="ServiceMessageId">The id the service gave the message.</param>
/// <param name="SequenceNumber">The sequence number of a FIFO queue, or <see langword="null"/> for a standard queue.</param>
public sealed record SqsSendResultV1(
	string Queue,
	string MessageId,
	string ServiceMessageId,
	string? SequenceNumber = null) : BaseResult;
