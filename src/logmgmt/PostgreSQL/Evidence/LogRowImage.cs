// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Evidence;

// The stored columns of one log entry, as a checkpoint hashes them.
internal sealed record LogRowImage(
	Guid Id,
	Guid ApplicationId,
	DateTimeOffset Timestamp,
	string Level,
	string? TraceId,
	string? SpanId,
	string? Exception,
	string Message,
	IReadOnlyDictionary<string, string?> Properties,
	DateTimeOffset CreatedAt,
	string CreatedBy);
