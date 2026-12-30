// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Kafka.Internal;

/// <summary>A record as the client gives it out.</summary>
/// <param name="Partition">The partition.</param>
/// <param name="Offset">The offset in the partition.</param>
/// <param name="Key">The key read as UTF-8, or <see langword="null"/> when it has none.</param>
/// <param name="Value">The value; empty for a record without one.</param>
/// <param name="Headers">The headers read as UTF-8; of a repeated name the last one.</param>
/// <param name="Timestamp">When the record was written, or <see langword="null"/> when the broker does not say.</param>
internal sealed record KafkaRecord(
	int Partition,
	long Offset,
	string? Key,
	ReadOnlyMemory<byte> Value,
	IReadOnlyDictionary<string, string> Headers,
	DateTimeOffset? Timestamp);
