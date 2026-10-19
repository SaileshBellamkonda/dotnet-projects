// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui;

/// <summary>
/// Answers every <see cref="IWorkflowAdminApiClient"/> call with a settable, per-test <see cref="ApiResponse{T}"/>.
/// </summary>
/// <remarks>The admin plane's counterpart of <see cref="FakeWorkflowApiClient"/>.</remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "Public for consistency with FakeWorkflowApiClient, so a public test base class can expose it.")]
public sealed class FakeWorkflowAdminApiClient : IWorkflowAdminApiClient
{
	/// <summary>Gets the calls made, as <c>operation:taskHub</c>.</summary>
	[SuppressMessage("Design", "CA1002:Do not expose generic lists", Justification = "Test-only fake; a test appends to and asserts against this list directly.")]
	public List<string> Calls { get; } = [];

	/// <summary>Gets or sets the response <see cref="CreateHubAsync"/>, <see cref="DeleteHubAsync"/>, <see cref="RevokeApiKeyAsync"/> and <see cref="RunMaintenanceAsync"/> return.</summary>
	public ApiResponse<string> CommandResponse { get; set; } = FakeWorkflowApiClient.Ok(string.Empty);

	/// <summary>Gets or sets the response <see cref="CreateApiKeyAsync"/> returns.</summary>
	public ApiResponse<WorkflowApiKeyCreatedResponse> CreateApiKeyResponse { get; set; } = FakeWorkflowApiClient.NotFound<WorkflowApiKeyCreatedResponse>();

	/// <summary>Gets or sets the response <see cref="ListApiKeysAsync"/> returns.</summary>
	public ApiResponse<IReadOnlyList<WorkflowApiKeyResponse>> ListApiKeysResponse { get; set; } = FakeWorkflowApiClient.Ok<IReadOnlyList<WorkflowApiKeyResponse>>([]);

	/// <summary>Gets the most recent <see cref="CreateApiKeyAsync"/> call's request, or <see langword="null"/> before the first call.</summary>
	public CreateWorkflowApiKeyRequest? LastCreateApiKeyRequest { get; private set; }

	/// <inheritdoc/>
	public Task<ApiResponse<string>> CreateHubAsync(string taskHub, CancellationToken cancellationToken = default)
		=> Command($"create-hub:{taskHub}");

	/// <inheritdoc/>
	public Task<ApiResponse<string>> DeleteHubAsync(string taskHub, CancellationToken cancellationToken = default)
		=> Command($"delete-hub:{taskHub}");

	/// <inheritdoc/>
	public Task<ApiResponse<WorkflowApiKeyCreatedResponse>> CreateApiKeyAsync(string taskHub, CreateWorkflowApiKeyRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		Calls.Add($"create-key:{taskHub}");
		LastCreateApiKeyRequest = request;
		return Task.FromResult(CreateApiKeyResponse);
	}

	/// <inheritdoc/>
	public Task<ApiResponse<IReadOnlyList<WorkflowApiKeyResponse>>> ListApiKeysAsync(string taskHub, CancellationToken cancellationToken = default)
	{
		Calls.Add($"keys:{taskHub}");
		return Task.FromResult(ListApiKeysResponse);
	}

	/// <inheritdoc/>
	public Task<ApiResponse<string>> RevokeApiKeyAsync(string taskHub, Guid keyId, CancellationToken cancellationToken = default)
		=> Command($"revoke-key:{taskHub}:{keyId}");

	/// <inheritdoc/>
	public Task<ApiResponse<string>> RunMaintenanceAsync(string taskHub, CancellationToken cancellationToken = default)
		=> Command($"maintenance:{taskHub}");

	/// <summary>Gets or sets an answer the calls of <see cref="CommandResponse"/> wait for instead of it.</summary>
	public Task<ApiResponse<string>>? CommandPending { get; set; }

	private Task<ApiResponse<string>> Command(string call)
	{
		Calls.Add(call);
		return CommandPending ?? Task.FromResult(CommandResponse);
	}
}
