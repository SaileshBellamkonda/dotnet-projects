// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Internal;

/// <summary>
/// Log messages <see cref="WorkflowSchedulerHostedService"/> emits.
/// </summary>
/// <remarks>They name schedules and never their input.</remarks>
internal static partial class WorkflowSchedulerLog
{
	[LoggerMessage(EventId = 1601, Level = LogLevel.Warning, Message = "A store call of the workflow scheduler failed; it will try again at the next look.")]
	public static partial void RoundFailed(ILogger logger, Exception exception);

	[LoggerMessage(EventId = 1602, Level = LogLevel.Warning, Message = "The schedule '{ScheduleId}' could not be evaluated; it will be looked at again later.")]
	public static partial void EvaluationFailed(ILogger logger, string scheduleId, Exception exception);
}
