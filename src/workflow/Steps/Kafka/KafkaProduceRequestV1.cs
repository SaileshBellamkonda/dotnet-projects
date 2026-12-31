// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Kafka;

/// <summary>A record for <c>Kafka/Produce</c>.</summary>
/// <param name="Connection">The name of a connection of type <c>kafka</c>.</param>
/// <param name="Topic">The topic.</param>
/// <param name="Value">The value, sent as UTF-8 text.</param>
/// <param name="MessageId">
/// The id of the message, sent in the header <c>goldbull-message-id</c>. A workflow passes <c>context.NewGuid()</c>, so a retry sends the same id.
/// </param>
/// <param name="Key">The key, which chooses the partition, sent as UTF-8 text, or <see langword="null"/> for none.</param>
/// <param name="Headers">Further headers, sent as UTF-8 text, or <see langword="null"/> for none.</param>
public sealed record KafkaProduceRequestV1(
	[ConnectionName("kafka")] string Connection,
	string Topic,
	string Value,
	string MessageId,
	string? Key = null,
	IReadOnlyDictionary<string, string>? Headers = null) : BaseInput;
