// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui;

/// <summary>A limit API that answers what a test sets and records what was sent.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "Exposed by the public base class of the test classes.")]
public sealed class FakeWorkflowLimitApiClient : IWorkflowLimitApiClient
{
	/// <summary>Gets the calls made, as <c>operation:hub</c> with the name or key where one is sent.</summary>
	[SuppressMessage("Design", "CA1002:Do not expose generic lists", Justification = "Test-only fake; a test asserts against this list directly.")]
	public List<string> Calls { get; } = [];

	/// <summary>Gets the limit definitions sent.</summary>
	[SuppressMessage("Design", "CA1002:Do not expose generic lists", Justification = "Test-only fake; a test asserts against this list directly.")]
	public List<WorkflowLimitDefinitionModel> SavedLimits { get; } = [];

	/// <summary>Gets the fairness settings sent.</summary>
	[SuppressMessage("Design", "CA1002:Do not expose generic lists", Justification = "Test-only fake; a test asserts against this list directly.")]
	public List<WorkflowFairnessSettingsModel> SavedSettings { get; } = [];

	/// <summary>Gets the fairness keys sent.</summary>
	[SuppressMessage("Design", "CA1002:Do not expose generic lists", Justification = "Test-only fake; a test asserts against this list directly.")]
	public List<WorkflowFairnessKeyModel> SavedKeys { get; } = [];

	/// <summary>Gets or sets the response of the limit list.</summary>
	public ApiResponse<IReadOnlyList<WorkflowLimitDefinitionModel>> ListResponse { get; set; } = FakeWorkflowApiClient.Ok<IReadOnlyList<WorkflowLimitDefinitionModel>>([]);

	/// <summary>Gets or sets the usage answered for every limit.</summary>
	public IReadOnlyList<WorkflowLimitUsageResponse> LimitUsage { get; set; } = [];

	/// <summary>Gets or sets the response of the fairness settings.</summary>
	public ApiResponse<WorkflowFairnessSettingsModel> SettingsResponse { get; set; } = FakeWorkflowApiClient.Ok(new WorkflowFairnessSettingsModel());

	/// <summary>Gets or sets the response of the fairness usage.</summary>
	public ApiResponse<IReadOnlyList<WorkflowFairnessUsageResponse>> UsageResponse { get; set; } = FakeWorkflowApiClient.Ok<IReadOnlyList<WorkflowFairnessUsageResponse>>([]);

	/// <inheritdoc/>
	public Task<ApiResponse<IReadOnlyList<WorkflowLimitDefinitionModel>>> ListLimitsAsync(string taskHub, CancellationToken cancellationToken = default)
		=> Answer($"list:{taskHub}", ListResponse);

	/// <inheritdoc/>
	public Task<ApiResponse<WorkflowLimitStatusResponse>> GetLimitAsync(string taskHub, string name, CancellationToken cancellationToken = default)
		=> Answer($"get:{taskHub}:{name}", FakeWorkflowApiClient.Ok(new WorkflowLimitStatusResponse { Usage = LimitUsage }));

	/// <inheritdoc/>
	public Task<ApiResponse<string>> SetLimitAsync(string taskHub, string name, WorkflowLimitDefinitionModel definition, CancellationToken cancellationToken = default)
	{
		SavedLimits.Add(definition);
		return Answer($"set:{taskHub}:{name}", FakeWorkflowApiClient.Ok(string.Empty));
	}

	/// <inheritdoc/>
	public Task<ApiResponse<string>> DeleteLimitAsync(string taskHub, string name, CancellationToken cancellationToken = default)
		=> Answer($"delete:{taskHub}:{name}", FakeWorkflowApiClient.Ok(string.Empty));

	/// <inheritdoc/>
	public Task<ApiResponse<WorkflowFairnessSettingsModel>> GetFairnessSettingsAsync(string taskHub, CancellationToken cancellationToken = default)
		=> Answer($"settings:{taskHub}", SettingsResponse);

	/// <inheritdoc/>
	public Task<ApiResponse<string>> SetFairnessSettingsAsync(string taskHub, WorkflowFairnessSettingsModel settings, CancellationToken cancellationToken = default)
	{
		SavedSettings.Add(settings);
		return Answer($"setsettings:{taskHub}", FakeWorkflowApiClient.Ok(string.Empty));
	}

	/// <inheritdoc/>
	public Task<ApiResponse<string>> SetFairnessKeyAsync(string taskHub, string key, WorkflowFairnessKeyModel configuration, CancellationToken cancellationToken = default)
	{
		SavedKeys.Add(configuration);
		return Answer($"setkey:{taskHub}:{key}", FakeWorkflowApiClient.Ok(string.Empty));
	}

	/// <inheritdoc/>
	public Task<ApiResponse<string>> DeleteFairnessKeyAsync(string taskHub, string key, CancellationToken cancellationToken = default)
		=> Answer($"deletekey:{taskHub}:{key}", FakeWorkflowApiClient.Ok(string.Empty));

	/// <inheritdoc/>
	public Task<ApiResponse<IReadOnlyList<WorkflowFairnessUsageResponse>>> GetFairnessUsageAsync(string taskHub, CancellationToken cancellationToken = default)
		=> Answer($"usage:{taskHub}", UsageResponse);

	private Task<T> Answer<T>(string call, T response)
	{
		Calls.Add(call);
		return Task.FromResult(response);
	}
}
