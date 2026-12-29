// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Triggers;

/// <summary>One broker message as a consumer hands it over, before anything of it is parsed or checked.</summary>
/// <param name="MessageId">The id of the message, or <see langword="null"/> when it has none.</param>
/// <param name="Subject">The subject of the message, or <see langword="null"/> when it has none.</param>
/// <param name="ContentType">The content type the sender named, or <see langword="null"/> when it names none.</param>
/// <param name="Body">The body as received.</param>
/// <param name="Headers">All headers of the message. The subscription decides which of them are passed on.</param>
/// <param name="SentAt">When the message was sent, or <see langword="null"/> when the broker does not say.</param>
public sealed record WorkflowTriggerMessage(
	string? MessageId,
	string? Subject,
	string? ContentType,
	ReadOnlyMemory<byte> Body,
	IReadOnlyDictionary<string, string> Headers,
	DateTimeOffset? SentAt);
