// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.AzureBlob;

/// <summary>The input of <c>AzureBlob/Put</c>. Exactly one of <paramref name="Text"/>, <paramref name="ContentBase64"/> and <paramref name="LocalPath"/> is set.</summary>
/// <param name="Connection">The name of a connection of type <c>azure-storage</c>.</param>
/// <param name="Container">The container.</param>
/// <param name="Key">The key of the blob. It does not start with <c>/</c> and has no <c>..</c> segment.</param>
/// <param name="Text">Text to store as UTF-8 without a byte order mark.</param>
/// <param name="ContentBase64">Bytes to store, as Base64.</param>
/// <param name="LocalPath">A file of the worker to store, below one of <see cref="AzureBlobStepOptions.AllowedRoots"/>.</param>
/// <param name="ContentType">The content type of the blob, or <see langword="null"/> for that of the store.</param>
/// <param name="Overwrite">Whether an existing blob may be replaced.</param>
public sealed record AzureBlobPutRequestV1(
	[ConnectionName("azure-storage")] string Connection,
	string Container,
	string Key,
	string? Text = null,
	string? ContentBase64 = null,
	string? LocalPath = null,
	string? ContentType = null,
	bool Overwrite = false) : BaseInput;
