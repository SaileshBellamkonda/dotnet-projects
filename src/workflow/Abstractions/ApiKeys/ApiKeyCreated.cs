// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.ApiKeys;

/// <summary>A newly created API key, including its raw value.</summary>
/// <remarks>
/// <see cref="RawKey"/> is available only here — <see cref="IWorkflowApiKeyStore.CreateKeyAsync"/> is the one
/// moment a caller can ever see it. Every later read (<see cref="IWorkflowApiKeyStore.ListKeysAsync"/>) returns
/// <see cref="ApiKeyMetadata"/> instead, which carries no raw value or hash.
/// </remarks>
public sealed record ApiKeyCreated
{
	// One shared list, so that two records with the default stay equal.
	private static readonly IReadOnlyList<string> _allNames = ["*"];

	/// <summary>Gets the created key's ID.</summary>
	public required Guid Id { get; init; }

	/// <summary>Gets the hub this key authorizes.</summary>
	public required string HubName { get; init; }

	/// <summary>Gets the operator-facing label for this key.</summary>
	public required string Name { get; init; }

	/// <summary>Gets the raw key value. Never recoverable after this response — store it now or lose it.</summary>
	public required string RawKey { get; init; }

	/// <summary>Gets the public part of the raw key, which identifies it in listings and holds nothing of the secret.</summary>
	public required string KeyPrefix { get; init; }

	/// <summary>Gets the space-delimited scopes this key grants.</summary>
	public required string Scopes { get; init; }

	/// <summary>Gets the workflow name patterns this key is limited to.</summary>
	/// <remarks>Read as <see cref="WorkflowNamePatterns"/> describes. Unless set, the single pattern <c>*</c>, which is no restriction; an empty list allows no name.</remarks>
	public IReadOnlyList<string> WorkflowNames { get; init; } = _allNames;

	/// <summary>Gets when this key was created.</summary>
	public required DateTime CreatedAt { get; init; }
}
