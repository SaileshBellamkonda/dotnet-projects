// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// This provider's <see cref="IWorkflowScheduleStore"/> surface.
/// </summary>
internal sealed partial class PostgreSqlWorkflowStore : IWorkflowScheduleStore
{
	/// <inheritdoc />
	Task<WorkflowSchedule> IWorkflowScheduleStore.CreateScheduleAsync(WorkflowScheduleDefinition definition, DateTime? nextDueAt, string? actor, CancellationToken cancellationToken)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	Task<WorkflowSchedule?> IWorkflowScheduleStore.GetScheduleAsync(string scheduleId, CancellationToken cancellationToken)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	Task<WorkflowScheduleQueryResult> IWorkflowScheduleStore.QuerySchedulesAsync(WorkflowScheduleQuery query, CancellationToken cancellationToken)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	Task<WorkflowSchedule?> IWorkflowScheduleStore.UpdateScheduleAsync(WorkflowScheduleDefinition definition, long expectedRevision, DateTime? nextDueAt, string? actor, CancellationToken cancellationToken)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	Task<WorkflowSchedule?> IWorkflowScheduleStore.SetSchedulePausedAsync(string scheduleId, bool paused, DateTime? nextDueAt, long? expectedRevision, string? actor, CancellationToken cancellationToken)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	Task<bool> IWorkflowScheduleStore.DeleteScheduleAsync(string scheduleId, CancellationToken cancellationToken)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	Task<WorkflowScheduleClaim?> IWorkflowScheduleStore.TryClaimDueScheduleAsync(TimeSpan leaseDuration, CancellationToken cancellationToken)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	Task<IReadOnlyDictionary<string, WorkflowScheduleStartStatus>?> IWorkflowScheduleStore.CompleteScheduleRoundAsync(WorkflowScheduleRound round, CancellationToken cancellationToken)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	Task<IReadOnlyDictionary<string, WorkflowScheduleStartStatus>> IWorkflowScheduleStore.StartScheduledAsync(string scheduleId, IReadOnlyList<CreateWorkflowRequest> requests, CancellationToken cancellationToken)
		=> throw new NotImplementedException();
}
