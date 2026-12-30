// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Kafka.Internal;

/// <summary>A record as the client gives it out.</summary>
/// <param name="Partition">The partition.</param>
/// <param name="Offset">The offset in the partition.</param>
/// <param name="Key">The key as written, or <see langword="null"/> when it has none.</param>
/// <param name="Value">The value as written, or <see langword="null"/> when it has none.</param>
/// <param name="Headers">The headers as written and in their order; a name can repeat.</param>
/// <param name="Timestamp">When the record was written, or <see langword="null"/> when the broker does not say.</param>
internal sealed record KafkaRecord(
	int Partition,
	long Offset,
	byte[]? Key,
	byte[]? Value,
	IReadOnlyList<(string Name, byte[]? Value)> Headers,
	DateTimeOffset? Timestamp);
