// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.AzureBlob;

/// <summary>The input of <c>AzureBlob/Delete</c>.</summary>
/// <param name="Connection">The name of a connection of type <c>azure-storage</c>.</param>
/// <param name="Container">The container.</param>
/// <param name="Key">The key of the blob. It does not start with <c>/</c> and has no <c>..</c> segment.</param>
public sealed record AzureBlobDeleteRequestV1(
	[ConnectionName("azure-storage")] string Connection,
	string Container,
	string Key) : BaseInput;
