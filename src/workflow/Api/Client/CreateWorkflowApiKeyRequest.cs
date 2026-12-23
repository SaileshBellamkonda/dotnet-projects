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

	/// <summary>Gets the workflow name patterns the key is limited to, or <see langword="null"/> for a key with no limit.</summary>
	/// <remarks>
	/// <c>*</c> matches any run of characters, <c>?</c> one character, everything else is literal. Omitted or exactly <c>*</c>
	/// is an unrestricted key. A list that holds <c>*</c> beside other entries is refused, because <c>*</c> alone allows every name.
	/// A list of names without <c>*</c> must not be empty, holds at most 64 entries of 1 to 256 characters, and cannot go
	/// with the <c>workflow.store</c> or <c>workflow.admin</c> scope. A server whose key store keeps no names answers 501.
	/// A server older than this property ignores it and creates an unrestricted key, which the response then shows.
	/// </remarks>
	public IReadOnlyList<string>? WorkflowNames { get; init; }
}
