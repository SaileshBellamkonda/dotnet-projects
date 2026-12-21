// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api;

/// <summary>
/// An <see cref="IWorkflowNamedApiKeyStore"/> that answers every presented key with the grant a test names.
/// </summary>
/// <remarks>Only the grant validation is scripted. Creating, revoking and listing are not used by the tests that need it.</remarks>
internal sealed class FakeNamedApiKeyStore : IWorkflowNamedApiKeyStore
{
	/// <summary>Gets or sets the grant every presented key matches, or <see langword="null"/> for no match.</summary>
	public ApiKeyGrant? Grant { get; set; }

	/// <summary>Gets how often <see cref="ValidateKeyGrantAsync"/> was called.</summary>
	public int GrantLookups { get; private set; }

	/// <summary>Gets how often <see cref="ValidateKeyAsync"/> was called.</summary>
	public int ScopeLookups { get; private set; }

	/// <inheritdoc/>
	public Task<ApiKeyGrant?> ValidateKeyGrantAsync(string hubName, string presentedKey, CancellationToken cancellationToken = default)
	{
		GrantLookups++;
		return Task.FromResult(Grant);
	}

	// A store that holds restricted keys must not match one here, so the fake never matches.
	/// <inheritdoc/>
	public Task<string?> ValidateKeyAsync(string hubName, string presentedKey, CancellationToken cancellationToken = default)
	{
		ScopeLookups++;
		return Task.FromResult<string?>(null);
	}

	/// <inheritdoc/>
	public Task<ApiKeyCreated> CreateKeyAsync(string hubName, string name, string scopes, IReadOnlyList<string> workflowNames, CancellationToken cancellationToken = default)
		=> throw new NotSupportedException();

	/// <inheritdoc/>
	public Task<ApiKeyCreated> CreateKeyAsync(string hubName, string name, string scopes, CancellationToken cancellationToken = default)
		=> throw new NotSupportedException();

	/// <inheritdoc/>
	public Task RevokeKeyAsync(string hubName, Guid keyId, CancellationToken cancellationToken = default)
		=> throw new NotSupportedException();

	/// <inheritdoc/>
	public Task<IReadOnlyList<ApiKeyMetadata>> ListKeysAsync(string hubName, CancellationToken cancellationToken = default)
		=> throw new NotSupportedException();
}
