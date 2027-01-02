// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.S3;

/// <summary>Objects of a bucket.</summary>
/// <param name="Entries">The objects, in the order of the store.</param>
/// <param name="Truncated">Whether the store holds more keys with the prefix.</param>
/// <param name="ContinuationToken">What the next request passes on to go on, or <see langword="null"/> when nothing is left.</param>
public sealed record S3ListResultV1(
	IReadOnlyList<S3EntryV1> Entries,
	bool Truncated,
	string? ContinuationToken = null) : BaseResult;
