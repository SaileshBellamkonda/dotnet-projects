// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>One accepted webhook delivery, as a workflow or a waiting event receives it.</summary>
/// <param name="Hook">The configured name of the hook that received the delivery.</param>
/// <param name="DeliveryId">The key of the delivery: the same for a repeated delivery of the same content.</param>
/// <param name="EventType">The kind of event the sender named, or <see langword="null"/> when it names none.</param>
/// <param name="ReceivedAt">When the delivery was received.</param>
/// <param name="Body">The JSON body, or <see langword="null"/> when the body is the JSON literal <c>null</c>.</param>
/// <param name="Headers">The request headers that the hook passes on. They never include one that carries a secret.</param>
public sealed record WorkflowWebhookEvent(
	string Hook,
	string DeliveryId,
	string? EventType,
	DateTimeOffset ReceivedAt,
	JsonNode? Body,
	IReadOnlyDictionary<string, string> Headers);
