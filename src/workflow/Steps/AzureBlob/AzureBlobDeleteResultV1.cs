// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.AzureBlob;

/// <summary>A blob that is gone, whether or not it was there before.</summary>
/// <param name="Container">The container.</param>
/// <param name="Key">The key of the blob.</param>
public sealed record AzureBlobDeleteResultV1(
	string Container,
	string Key) : BaseResult;
