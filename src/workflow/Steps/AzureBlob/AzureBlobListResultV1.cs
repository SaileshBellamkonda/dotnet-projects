// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.AzureBlob;

/// <summary>Blobs of a container.</summary>
/// <param name="Entries">The blobs, in the order of the store.</param>
/// <param name="Truncated">Whether the store holds more keys with the prefix.</param>
/// <param name="ContinuationToken">What the next request passes on to go on, or <see langword="null"/> when nothing is left.</param>
public sealed record AzureBlobListResultV1(
	IReadOnlyList<AzureBlobEntryV1> Entries,
	bool Truncated,
	string? ContinuationToken = null) : BaseResult;
