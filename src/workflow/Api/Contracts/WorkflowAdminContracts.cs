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

	/// <summary>Gets the workflow name patterns the new key is limited to, or <see langword="null"/> for a key with no limit.</summary>
	/// <remarks>
	/// Read as <c>WorkflowNamePatterns</c> describes: <c>*</c> matches any run, <c>?</c> one code point, everything else is literal.
	/// Omitted or exactly <c>*</c> is the old unrestricted key. A list that holds <c>*</c> beside other entries is refused, because
	/// <c>*</c> alone allows every name. A list of names without <c>*</c> needs a key store that keeps names, must not be empty, holds at
	/// most 64 entries of 1 to 256 characters, and cannot go with the <c>workflow.store</c> or <c>workflow.admin</c> scope.
	/// </remarks>
	public IReadOnlyList<string>? WorkflowNames { get; init; }
}
