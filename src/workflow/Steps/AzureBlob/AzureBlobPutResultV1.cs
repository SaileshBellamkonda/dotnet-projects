// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.AzureBlob;

/// <summary>A blob that is stored.</summary>
/// <param name="Container">The container.</param>
/// <param name="Key">The key of the blob.</param>
/// <param name="Size">The size in bytes.</param>
/// <param name="Sha256">The SHA-256 digest of the content in lower case hex.</param>
public sealed record AzureBlobPutResultV1(
	string Container,
	string Key,
	long Size,
	string Sha256) : BaseResult;
