// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.AzureBlob;

/// <summary>A signed link. Whoever holds it can use it until it expires, and the workflow history keeps it as it is.</summary>
/// <param name="Url">The link.</param>
/// <param name="ExpiresAt">When the link stops working.</param>
public sealed record AzureBlobSignedLinkResultV1(
	[SecretValue] Uri Url,
	DateTimeOffset ExpiresAt) : BaseResult;
