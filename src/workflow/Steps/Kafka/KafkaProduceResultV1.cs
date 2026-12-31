// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Kafka;

/// <summary>A record that the cluster persisted.</summary>
/// <param name="Topic">The topic.</param>
/// <param name="Partition">The partition the record was written to.</param>
/// <param name="Offset">The offset of the record in its partition.</param>
/// <param name="MessageId">The id the record was sent with.</param>
public sealed record KafkaProduceResultV1(
	string Topic,
	int Partition,
	long Offset,
	string MessageId) : BaseResult;
