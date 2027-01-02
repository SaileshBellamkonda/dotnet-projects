// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.AzureBlob;

/// <summary>The input of <c>AzureBlob/Get</c>.</summary>
/// <param name="Connection">The name of a connection of type <c>azure-storage</c>.</param>
/// <param name="Container">The container.</param>
/// <param name="Key">The key of the blob. It does not start with <c>/</c> and has no <c>..</c> segment.</param>
/// <param name="DestinationPath">A file of the worker to write, below one of <see cref="AzureBlobStepOptions.AllowedRoots"/>, or <see langword="null"/> to return the content in the result.</param>
/// <param name="AsBase64">Whether content in the result is Base64. Otherwise the blob has to hold UTF-8 text.</param>
/// <param name="Overwrite">Whether an existing file may be replaced.</param>
public sealed record AzureBlobGetRequestV1(
	[ConnectionName("azure-storage")] string Connection,
	string Container,
	string Key,
	string? DestinationPath = null,
	bool AsBase64 = false,
	bool Overwrite = false) : BaseInput;
