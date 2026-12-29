// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>One broker message, as a workflow or a waiting event receives it.</summary>
/// <param name="Source">The name of the subscription that received the message.</param>
/// <param name="MessageId">The id the broker or the sender gave the message, or an empty string when it has none.</param>
/// <param name="Subject">The subject of the message, or <see langword="null"/> when it has none.</param>
/// <param name="ContentType">The content type the sender named, or <see langword="null"/> when it names none.</param>
/// <param name="Body">The JSON body, or <see langword="null"/> when the body is empty or the JSON literal <c>null</c>.</param>
/// <param name="Headers">The message headers that the subscription passes on.</param>
/// <param name="SentAt">When the message was sent, or <see langword="null"/> when the broker does not say.</param>
public sealed record WorkflowMessageEvent(
	string Source,
	string MessageId,
	string? Subject,
	string? ContentType,
	JsonNode? Body,
	IReadOnlyDictionary<string, string> Headers,
	DateTimeOffset? SentAt);
