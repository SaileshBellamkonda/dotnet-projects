// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.ApiKeys;

/// <summary>What a presented API key grants.</summary>
/// <remarks>Returned by <see cref="IWorkflowNamedApiKeyStore.ValidateKeyGrantAsync"/>.</remarks>
public sealed record ApiKeyGrant
{
	/// <summary>Gets the space-delimited scopes the key grants.</summary>
	public required string Scopes { get; init; }

	/// <summary>Gets the workflow name patterns the key is limited to.</summary>
	/// <remarks>Read as <see cref="WorkflowNamePatterns"/> describes. The single pattern <c>*</c> is no restriction; an empty list allows no name.</remarks>
	public required IReadOnlyList<string> WorkflowNames { get; init; }
}
