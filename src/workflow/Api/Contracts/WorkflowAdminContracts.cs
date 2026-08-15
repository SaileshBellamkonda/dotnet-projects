// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Contracts;

/// <summary>Asks to create a new API key authorizing the store plane for a task hub.</summary>
internal sealed record CreateApiKeyRequest
{
	/// <summary>Gets an operator-facing label for the key.</summary>
	public required string Name { get; init; }

	/// <summary>Gets the space-delimited scopes the new key should grant.</summary>
	public required string Scopes { get; init; }
}
