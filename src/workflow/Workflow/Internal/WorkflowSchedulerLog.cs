// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Internal;

/// <summary>
/// Log messages <see cref="WorkflowSchedulerHostedService"/> emits.
/// </summary>
/// <remarks>They name schedules and workflows, never their input or tags.</remarks>
internal static partial class WorkflowSchedulerLog
{
	[LoggerMessage(EventId = 1601, Level = LogLevel.Warning, Message = "The workflow scheduler could not claim a due schedule; it will try again at the next look.")]
	public static partial void ClaimFailed(ILogger logger, Exception exception);

	[LoggerMessage(EventId = 1602, Level = LogLevel.Warning, Message = "The schedule '{ScheduleId}' could not be evaluated; it will be looked at again later.")]
	public static partial void EvaluationFailed(ILogger logger, string scheduleId, Exception exception);

	[LoggerMessage(EventId = 1603, Level = LogLevel.Warning, Message = "The round of schedule '{ScheduleId}' could not be completed; it is claimed again once its lease has ended.")]
	public static partial void CompletionFailed(ILogger logger, string scheduleId, Exception exception);

	[LoggerMessage(EventId = 1604, Level = LogLevel.Information, Message = "The round of schedule '{ScheduleId}' was not applied: the schedule was changed or claimed again meanwhile.")]
	public static partial void LeaseLost(ILogger logger, string scheduleId);

	[LoggerMessage(EventId = 1605, Level = LogLevel.Information, Message = "Schedule '{ScheduleId}' started {Count} instance(s) of workflow '{WorkflowName}'.")]
	public static partial void Started(ILogger logger, string scheduleId, int count, string workflowName);

	[LoggerMessage(EventId = 1606, Level = LogLevel.Information, Message = "Schedule '{ScheduleId}' skipped {Count} due time(s) of workflow '{WorkflowName}'.")]
	public static partial void Skipped(ILogger logger, string scheduleId, long count, string workflowName);

	[LoggerMessage(EventId = 1607, Level = LogLevel.Warning, Message = "Schedule '{ScheduleId}' missed {Count} due time(s) of workflow '{WorkflowName}' that were older than its catch-up window.")]
	public static partial void Missed(ILogger logger, string scheduleId, long count, string workflowName);

	[LoggerMessage(EventId = 1608, Level = LogLevel.Warning, Message = "Schedule '{ScheduleId}' could not start instance '{InstanceId}' of workflow '{WorkflowName}': another instance holds the id.")]
	public static partial void StartRefused(ILogger logger, string scheduleId, string instanceId, string workflowName);
}
