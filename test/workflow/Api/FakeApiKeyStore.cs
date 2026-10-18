// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api;

/// <summary>
/// A scriptable fake <see cref="IWorkflowApiKeyStore"/> for <c>ApiKeyAuthenticationTests</c> and
/// <c>WorkflowAdminEndpointTests</c> — the dynamic-key counterpart to <see cref="FakeWorkflowStore"/>.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "Instantiated directly by test classes in this assembly; public for consistency with the other Fake* fixtures.")]
public sealed class FakeApiKeyStore : IWorkflowApiKeyStore
{
	/// <summary>Gets or sets the failure <see cref="CreateKeyAsync"/> ends in, or <see langword="null"/> for none.</summary>
	public Exception? CreateException { get; set; }

	/// <summary>Gets or sets the result returned by <see cref="CreateKeyAsync"/>.</summary>
	public ApiKeyCreated CreatedResult { get; set; } = new()
	{
		Id = Guid.Empty,
		HubName = string.Empty,
		Name = string.Empty,
		RawKey = string.Empty,
		KeyPrefix = string.Empty,
		Scopes = string.Empty,
		CreatedAt = default,
	};

	/// <summary>Gets the last hub, name and scopes <see cref="CreateKeyAsync"/> was asked to create.</summary>
	public (string HubName, string Name, string Scopes)? LastCreateRequest { get; private set; }

	/// <summary>Gets or sets an exception <see cref="RevokeKeyAsync"/> throws instead of completing, or <see langword="null"/> for the ordinary scripted-return behaviour.</summary>
	public Exception? RevokeException { get; set; }

	/// <summary>Gets or sets a per-key-id override of <see cref="RevokeException"/>, for scripting one call among several to fail.</summary>
	public Dictionary<Guid, Exception> RevokeExceptionsByKeyId { get; } = [];

	/// <summary>Gets the last key ID <see cref="RevokeKeyAsync"/> was asked to revoke.</summary>
	public Guid? LastRevokedKeyId { get; private set; }

	/// <summary>Gets the hub of the last <see cref="RevokeKeyAsync"/> call.</summary>
	public string? LastRevokedHub { get; private set; }

	/// <summary>Gets every key ID <see cref="RevokeKeyAsync"/> was asked to revoke, in call order.</summary>
	public IReadOnlyList<Guid> RevokedKeyIds => _revokedKeyIds;

	private readonly List<Guid> _revokedKeyIds = [];

	/// <summary>Gets or sets the keys returned by <see cref="ListKeysAsync"/>.</summary>
	public IReadOnlyList<ApiKeyMetadata> Keys { get; set; } = [];

	/// <summary>Gets the last hub <see cref="ListKeysAsync"/> was asked to list.</summary>
	public string? LastListedHub { get; private set; }

	/// <summary>Gets or sets the scopes <see cref="ValidateKeyAsync"/> returns for any presented key, or <see langword="null"/> for "no match".</summary>
	public string? ValidateScopesResult { get; set; }

	/// <summary>Gets the last hub and presented key <see cref="ValidateKeyAsync"/> was asked to validate.</summary>
	public (string HubName, string PresentedKey)? LastValidateRequest { get; private set; }

	/// <summary>Gets every key <see cref="ValidateKeyAsync"/> was asked to validate, in call order.</summary>
	public IReadOnlyList<string> ValidatedKeys => _validatedKeys;

	private readonly List<string> _validatedKeys = [];

	/// <inheritdoc/>
	public Task<ApiKeyCreated> CreateKeyAsync(string hubName, string name, string scopes, CancellationToken cancellationToken = default)
	{
		LastCreateRequest = (hubName, name, scopes);
		return CreateException is not null ? Task.FromException<ApiKeyCreated>(CreateException) : Task.FromResult(CreatedResult);
	}

	/// <inheritdoc/>
	public Task RevokeKeyAsync(string hubName, Guid keyId, CancellationToken cancellationToken = default)
	{
		LastRevokedHub = hubName;
		LastRevokedKeyId = keyId;
		_revokedKeyIds.Add(keyId);

		Exception? exception = RevokeExceptionsByKeyId.GetValueOrDefault(keyId) ?? RevokeException;
		return exception is not null ? Task.FromException(exception) : Task.CompletedTask;
	}

	/// <inheritdoc/>
	public Task<IReadOnlyList<ApiKeyMetadata>> ListKeysAsync(string hubName, CancellationToken cancellationToken = default)
	{
		LastListedHub = hubName;
		return Task.FromResult(Keys);
	}

	/// <inheritdoc/>
	public Task<string?> ValidateKeyAsync(string hubName, string presentedKey, CancellationToken cancellationToken = default)
	{
		LastValidateRequest = (hubName, presentedKey);
		_validatedKeys.Add(presentedKey);
		return Task.FromResult(ValidateScopesResult);
	}
}
