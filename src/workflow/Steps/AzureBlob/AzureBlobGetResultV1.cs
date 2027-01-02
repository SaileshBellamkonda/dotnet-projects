// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.AzureBlob;

/// <summary>A blob that was read.</summary>
/// <param name="Container">The container.</param>
/// <param name="Key">The key of the blob.</param>
/// <param name="Size">The size in bytes.</param>
/// <param name="Sha256">The SHA-256 digest of the content in lower case hex.</param>
/// <param name="ContentType">The content type the store reports.</param>
/// <param name="Content">The text or the Base64 of the blob, or <see langword="null"/> when a file was written.</param>
/// <param name="DestinationPath">The file that was written, or <see langword="null"/>.</param>
public sealed record AzureBlobGetResultV1(
	string Container,
	string Key,
	long Size,
	string Sha256,
	string? ContentType = null,
	string? Content = null,
	string? DestinationPath = null) : BaseResult;
