// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Confluent.Kafka;

namespace GoldBull.Workflow.Steps.Kafka.Internal;

/// <summary>What a consumer reads.</summary>
/// <param name="Topic">The topic.</param>
/// <param name="GroupId">The consumer group.</param>
/// <param name="AutoOffsetReset">Where to start in a partition without a committed offset.</param>
internal sealed record KafkaSource(string Topic, string GroupId, AutoOffsetReset AutoOffsetReset);
