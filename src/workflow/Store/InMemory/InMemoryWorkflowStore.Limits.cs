// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Limits;

namespace GoldBull.Workflow.Store;

/// <content>Step limits and fairness.</content>
internal sealed partial class InMemoryWorkflowStore : IWorkflowLimitStore
{
	/// <inheritdoc />
	public bool SupportsStepLimits => true;

	/// <inheritdoc />
	public Task<bool> SetLimitAsync(WorkflowLimitDefinition definition, bool onlyIfAbsent = false, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<bool> DeleteLimitAsync(string name, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<IReadOnlyList<WorkflowLimitDefinition>> ListLimitsAsync(CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<IReadOnlyList<WorkflowLimitUsage>> GetLimitUsageAsync(string? name = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<WorkflowFairnessSettings> GetFairnessSettingsAsync(CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<bool> SetFairnessSettingsAsync(WorkflowFairnessSettings settings, bool onlyIfAbsent = false, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<WorkflowFairnessKey?> GetFairnessKeyAsync(string key, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<bool> SetFairnessKeyAsync(WorkflowFairnessKey configuration, bool onlyIfAbsent = false, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<bool> DeleteFairnessKeyAsync(string key, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<IReadOnlyList<WorkflowFairnessUsage>> GetFairnessUsageAsync(CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<int> AdmitWaitingStepsAsync(CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();
}
