// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Schedules;

namespace GoldBull.Workflow.Store;

/// <content>The schedules of the hub.</content>
internal sealed partial class InMemoryWorkflowStore : IWorkflowScheduleStore
{
	/// <inheritdoc />
	public Task<WorkflowSchedule> CreateScheduleAsync(WorkflowScheduleDefinition definition, DateTime? nextDueAt, string? actor, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<WorkflowSchedule?> GetScheduleAsync(string scheduleId, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<WorkflowScheduleQueryResult> QuerySchedulesAsync(WorkflowScheduleQuery query, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<WorkflowSchedule?> UpdateScheduleAsync(WorkflowScheduleDefinition definition, long expectedRevision, DateTime? nextDueAt, string? actor, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<WorkflowSchedule?> SetSchedulePausedAsync(string scheduleId, bool paused, DateTime? nextDueAt, long? expectedRevision, string? actor, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<bool> DeleteScheduleAsync(string scheduleId, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<WorkflowScheduleClaim?> TryClaimDueScheduleAsync(TimeSpan leaseDuration, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<IReadOnlyDictionary<string, WorkflowScheduleStartStatus>?> CompleteScheduleRoundAsync(WorkflowScheduleRound round, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<IReadOnlyDictionary<string, WorkflowScheduleStartStatus>> StartScheduledAsync(string scheduleId, IReadOnlyList<CreateWorkflowRequest> requests, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();
}
