// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Internal;

/// <summary>
/// Log messages about step limits.
/// </summary>
/// <remarks>They never name a limit key or a fairness key.</remarks>
internal static partial class WorkflowLimitLog
{
	[LoggerMessage(EventId = 1701, Level = LogLevel.Warning, Message = "The waiting steps could not be admitted; the next pass tries again.")]
	public static partial void AdmissionFailed(ILogger logger, Exception exception);

	[LoggerMessage(EventId = 1702, Level = LogLevel.Warning, Message = "Steps of task hub {HubName} wait for the limit {LimitName}, which is not defined; they run once it is.")]
	public static partial void LimitUndefined(ILogger logger, string limitName, string hubName);

	[LoggerMessage(EventId = 1703, Level = LogLevel.Warning, Message = "The limit usage could not be read; the next pass tries again.")]
	public static partial void UsageReadFailed(ILogger logger, Exception exception);
}
