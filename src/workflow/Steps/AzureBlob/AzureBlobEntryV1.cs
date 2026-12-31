// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.AzureBlob;

/// <summary>A blob found by <c>AzureBlob/List</c>.</summary>
/// <param name="Key">The key of the blob.</param>
/// <param name="Size">The size in bytes.</param>
/// <param name="ModifiedAt">When the blob was last written.</param>
public sealed record AzureBlobEntryV1(
	string Key,
	long Size,
	DateTimeOffset ModifiedAt);
