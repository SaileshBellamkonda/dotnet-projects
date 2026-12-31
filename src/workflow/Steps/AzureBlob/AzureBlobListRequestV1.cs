// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.AzureBlob;

/// <summary>The input of <c>AzureBlob/List</c>.</summary>
/// <param name="Connection">The name of a connection of type <c>azure-storage</c>.</param>
/// <param name="Container">The container.</param>
/// <param name="Prefix">What the keys start with; <c>{Container}/{Prefix}</c> has to be an allowed destination.</param>
/// <param name="MaxEntries">The most entries to return, at most <see cref="AzureBlobStepOptions.MaxListEntries"/>.</param>
/// <param name="ContinuationToken">The token of the result before, or <see langword="null"/> to start at the first key.</param>
public sealed record AzureBlobListRequestV1(
	[ConnectionName("azure-storage")] string Connection,
	string Container,
	string Prefix = "",
	int? MaxEntries = null,
	string? ContinuationToken = null) : BaseInput;
