// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api;

/// <summary>
/// An <see cref="IWorkflowNamedApiKeyStore"/> that records every key it is asked to create and answers with a scripted key.
/// </summary>
/// <remarks>
/// A test that expects a refusal asserts <see cref="Creations"/> is empty. The answer carries what <see cref="StoredNames"/> says,
/// not what the request asked, so a store that ignored the names shows in the response.
/// </remarks>
internal sealed class FakeRecordingNamedApiKeyStore : IWorkflowNamedApiKeyStore
{
	/// <summary>Gets what each create call received: the hub, label, scopes and names, or <see langword="null"/> names for the old path.</summary>
	public List<(string HubName, string Name, string Scopes, IReadOnlyList<string>? Names)> Creations { get; } = [];

	/// <summary>Gets or sets the names the stored key ends up with, whatever the request said, or <see langword="null"/> to store those asked for.</summary>
	public IReadOnlyList<string>? StoredNames { get; set; }

	/// <summary>Gets or sets the keys listed.</summary>
	public IReadOnlyList<ApiKeyMetadata> Keys { get; set; } = [];

	/// <inheritdoc/>
	public Task<ApiKeyCreated> CreateKeyAsync(string hubName, string name, string scopes, IReadOnlyList<string> workflowNames, CancellationToken cancellationToken = default)
	{
		Creations.Add((hubName, name, scopes, workflowNames));
		return Task.FromResult(Created(hubName, name, scopes, StoredNames ?? workflowNames));
	}

	/// <inheritdoc/>
	public Task<ApiKeyCreated> CreateKeyAsync(string hubName, string name, string scopes, CancellationToken cancellationToken = default)
	{
		Creations.Add((hubName, name, scopes, null));
		return Task.FromResult(Created(hubName, name, scopes, StoredNames ?? ["*"]));
	}

	/// <inheritdoc/>
	public Task RevokeKeyAsync(string hubName, Guid keyId, CancellationToken cancellationToken = default)
		=> Task.CompletedTask;

	/// <inheritdoc/>
	public Task<IReadOnlyList<ApiKeyMetadata>> ListKeysAsync(string hubName, CancellationToken cancellationToken = default)
		=> Task.FromResult(Keys);

	/// <inheritdoc/>
	public Task<string?> ValidateKeyAsync(string hubName, string presentedKey, CancellationToken cancellationToken = default)
		=> Task.FromResult<string?>(null);

	/// <inheritdoc/>
	public Task<ApiKeyGrant?> ValidateKeyGrantAsync(string hubName, string presentedKey, CancellationToken cancellationToken = default)
		=> Task.FromResult<ApiKeyGrant?>(null);

	private static ApiKeyCreated Created(string hubName, string name, string scopes, IReadOnlyList<string> names)
		=> new()
		{
			Id = Guid.NewGuid(),
			HubName = hubName,
			Name = name,
			RawKey = "wfk_raw",
			KeyPrefix = "wfk_raw",
			Scopes = scopes,
			WorkflowNames = names,
			CreatedAt = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc),
		};
}
