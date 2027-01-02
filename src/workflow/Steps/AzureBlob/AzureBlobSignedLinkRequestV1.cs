// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.AzureBlob;

/// <summary>The input of <c>AzureBlob/SignedLink</c>.</summary>
/// <param name="Connection">The name of a connection of type <c>azure-storage</c>.</param>
/// <param name="Container">The container.</param>
/// <param name="Key">The key of the blob. It does not start with <c>/</c> and has no <c>..</c> segment.</param>
/// <param name="Write">Whether the link writes the blob instead of reading it, which <see cref="AzureBlobStepOptions.AllowWriteLinks"/> has to allow.</param>
/// <param name="LifetimeSeconds">How long the link works, at most <see cref="AzureBlobStepOptions.MaxLinkLifetime"/>, or <see langword="null"/> for <see cref="AzureBlobStepOptions.DefaultLinkLifetime"/>.</param>
public sealed record AzureBlobSignedLinkRequestV1(
	[ConnectionName("azure-storage")] string Connection,
	string Container,
	string Key,
	bool Write = false,
	int? LifetimeSeconds = null) : BaseInput;
