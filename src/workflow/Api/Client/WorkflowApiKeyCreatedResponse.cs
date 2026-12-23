// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Client;

/// <summary>A newly created API key, including the raw value that is never reported again.</summary>
public sealed record WorkflowApiKeyCreatedResponse
{
	/// <summary>Gets the key's identifier.</summary>
	public required Guid Id { get; init; }

	/// <summary>Gets the task hub the key authorizes.</summary>
	public required string HubName { get; init; }

	/// <summary>Gets the key's label.</summary>
	public required string Name { get; init; }

	/// <summary>Gets the raw key. A secret: show it to the operator once and keep no copy.</summary>
	public required string RawKey { get; init; }

	/// <summary>Gets the raw key's leading characters, which identify it in a listing.</summary>
	public required string KeyPrefix { get; init; }

	/// <summary>Gets the space-delimited scopes the key grants.</summary>
	public required string Scopes { get; init; }

	/// <summary>Gets the workflow name patterns the key is limited to, as the server stored them.</summary>
	/// <remarks>The single pattern <c>*</c> is no limit, and is what a response from a server older than this property reads as.</remarks>
	public IReadOnlyList<string> WorkflowNames { get; init; } = ["*"];

	/// <summary>Gets when the key was created.</summary>
	public required DateTimeOffset CreatedAt { get; init; }
}
