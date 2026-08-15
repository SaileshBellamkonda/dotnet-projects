// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Internal;

/// <summary>
/// Log messages <see cref="WorkflowStoreMaintenanceHostedService"/> emits.
/// </summary>
/// <remarks>Source-generated, mirroring <c>Engine.EngineLog</c>'s own convention, even off the engine's hot path — one log call site here runs at most once per <see cref="WorkflowStoreMaintenanceOptions.Interval"/>, but consistency with the rest of the solution's logging still wins over a plain <see cref="ILogger"/> call.</remarks>
internal static partial class WorkflowStoreMaintenanceLog
{
	[LoggerMessage(EventId = 1, Level = LogLevel.Warning, Message = "Workflow store maintenance's provider-specific round failed; it will retry at the next interval.")]
	public static partial void StoreMaintenanceRoundFailed(ILogger logger, Exception exception);

	[LoggerMessage(EventId = 2, Level = LogLevel.Warning, Message = "Workflow store maintenance's terminal-instance purge failed after deleting {DeletedSoFar} instance(s) this round; it will retry at the next interval.")]
	public static partial void PurgeRoundFailed(ILogger logger, int deletedSoFar, Exception exception);
}
