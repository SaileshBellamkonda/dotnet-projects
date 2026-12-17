// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Client;

/// <summary>Asks for a new API key authorizing the store plane of a task hub.</summary>
public sealed record CreateWorkflowApiKeyRequest
{
	/// <summary>Gets an operator-facing label for the key.</summary>
	public required string Name { get; init; }

	/// <summary>Gets the space-delimited scopes the key grants.</summary>
	public required string Scopes { get; init; }
}
