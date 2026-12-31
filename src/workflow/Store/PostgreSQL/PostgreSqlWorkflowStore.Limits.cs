// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Limits;

namespace GoldBull.Workflow.Store;

/// <summary>
/// This provider's <see cref="IWorkflowLimitStore"/> surface: step limits, fairness and the admission of waiting steps.
/// </summary>
internal sealed partial class PostgreSqlWorkflowStore : IWorkflowLimitStore
{
	/// <inheritdoc />
	bool IWorkflowMessageTransport.SupportsStepLimits => true;

	/// <inheritdoc />
	Task<bool> IWorkflowLimitStore.SetLimitAsync(WorkflowLimitDefinition definition, bool onlyIfAbsent, CancellationToken cancellationToken)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	Task<bool> IWorkflowLimitStore.DeleteLimitAsync(string name, CancellationToken cancellationToken)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	Task<IReadOnlyList<WorkflowLimitDefinition>> IWorkflowLimitStore.ListLimitsAsync(CancellationToken cancellationToken)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	Task<IReadOnlyList<WorkflowLimitUsage>> IWorkflowLimitStore.GetLimitUsageAsync(string? name, CancellationToken cancellationToken)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	Task<WorkflowFairnessSettings> IWorkflowLimitStore.GetFairnessSettingsAsync(CancellationToken cancellationToken)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	Task<bool> IWorkflowLimitStore.SetFairnessSettingsAsync(WorkflowFairnessSettings settings, bool onlyIfAbsent, CancellationToken cancellationToken)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	Task<WorkflowFairnessKey?> IWorkflowLimitStore.GetFairnessKeyAsync(string key, CancellationToken cancellationToken)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	Task<bool> IWorkflowLimitStore.SetFairnessKeyAsync(WorkflowFairnessKey configuration, bool onlyIfAbsent, CancellationToken cancellationToken)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	Task<bool> IWorkflowLimitStore.DeleteFairnessKeyAsync(string key, CancellationToken cancellationToken)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	Task<IReadOnlyList<WorkflowFairnessUsage>> IWorkflowLimitStore.GetFairnessUsageAsync(CancellationToken cancellationToken)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	Task<int> IWorkflowLimitStore.AdmitWaitingStepsAsync(CancellationToken cancellationToken)
		=> throw new NotImplementedException();
}
