// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Provides Workflow storage provider-specific logging extension methods for structured logging of PostgreSQL
/// <c>LISTEN</c>/<c>NOTIFY</c> connectivity and partition maintenance.
/// </summary>
/// <remarks>
/// <para>
/// This class holds the source-generated logging methods for <c>Workflow.Store.PostgreSQL</c>'s work-available signal,
/// change feed and retention maintenance.
/// </para>
/// <para>
/// All methods leverage <see cref="LoggerMessageAttribute"/> for compile-time code generation, providing
/// zero-allocation logging with minimal runtime overhead.
/// </para>
/// </remarks>
/// <seealso cref="LoggerMessageAttribute"/>
public static partial class LogExtensions
{
	/// <summary>
	/// Logs that a workflow-store <c>LISTEN</c> connection was lost and a reconnect attempt will follow.
	/// </summary>
	/// <param name="logger">The logger instance used for recording the event.</param>
	/// <param name="workItemKind">The work-item pool (<c>Workflow</c> or <c>Entity</c>) the connection served.</param>
	/// <param name="exception">The exception that caused the connection to be lost.</param>
	/// <remarks>
	/// <para>
	/// Logs at <see cref="LogLevel.Warning"/> — a lost <c>LISTEN</c> connection only degrades work-available
	/// signal latency; the dispatch loop falls back to polling until reconnection succeeds, so this never
	/// indicates a correctness problem.
	/// </para>
	/// </remarks>
	[LoggerMessage(LogLevel.Warning, "Workflow store LISTEN connection for work-item kind {WorkItemKind} was lost; reconnecting.")]
	public static partial void LogWorkflowStoreListenConnectionLost(this ILogger logger, string workItemKind, Exception exception);

	/// <summary>
	/// Logs that the <c>LISTEN</c> connection of the workflow store's change feed was lost and a reconnect attempt will follow.
	/// </summary>
	/// <param name="logger">The logger instance used for recording the event.</param>
	/// <param name="exception">The exception that caused the connection to be lost.</param>
	/// <remarks>
	/// <para>
	/// Logs at <see cref="LogLevel.Warning"/> — a lost connection only stops watchers from being told of changes until
	/// it is back, when each of them is asked to read again; no workflow is affected.
	/// </para>
	/// </remarks>
	[LoggerMessage(LogLevel.Warning, "Workflow store change feed LISTEN connection was lost; reconnecting.")]
	public static partial void LogWorkflowStoreChangeFeedConnectionLost(this ILogger logger, Exception exception);

	/// <summary>
	/// Logs that one partition's detach-and-drop step failed during retention maintenance.
	/// </summary>
	/// <param name="logger">The logger instance used for recording the event.</param>
	/// <param name="partitionSuffix">The partition's month suffix (for example, <c>2026_08</c>).</param>
	/// <param name="exception">The exception raised while detaching or dropping the partition.</param>
	/// <remarks>
	/// <para>
	/// Logs at <see cref="LogLevel.Error"/>. A single partition's failure does not stop the maintenance pass —
	/// the remaining droppable partitions are still attempted, and this partition is retried on the next pass.
	/// </para>
	/// </remarks>
	[LoggerMessage(LogLevel.Error, "Workflow store partition maintenance failed to detach/drop partition suffix {PartitionSuffix}.")]
	public static partial void LogWorkflowStorePartitionMaintenanceFailed(this ILogger logger, string partitionSuffix, Exception exception);

	/// <summary>
	/// Logs that a store opens its <c>LISTEN</c> connections from its own data source, because it was given no other.
	/// </summary>
	/// <param name="logger">The logger instance used for recording the event.</param>
	/// <param name="hubName">The hub the store is bound to.</param>
	/// <remarks>
	/// <para>
	/// Logs at <see cref="LogLevel.Information"/>, once per store. Nothing is wrong: the connections then count against
	/// the pool the store's commands use, which a small pool can run out of.
	/// </para>
	/// </remarks>
	[LocalizedLoggerMessage(LogLevel.Information, "Workflow store for hub {HubName} has no listener data source; its LISTEN connections come from the main connection pool.")]
	public static partial void LogWorkflowStoreListenerDataSourceMissing(this ILogger logger, string hubName);

	/// <summary>
	/// Logs that an interrupted partition detach was left alone, because the table is not a monthly partition of the schema.
	/// </summary>
	/// <param name="logger">The logger instance used for recording the event.</param>
	/// <param name="partitionName">The table whose detach is pending.</param>
	/// <remarks>
	/// <para>
	/// Logs at <see cref="LogLevel.Warning"/>. The store finalizes only the partitions the schema creates. A pending
	/// detach keeps every further concurrent detach of the same table from starting, so an operator has to finalize it.
	/// </para>
	/// </remarks>
	[LocalizedLoggerMessage(LogLevel.Warning, "Workflow store partition maintenance left the pending detach of {PartitionName} alone: it is not a monthly partition of the schema.")]
	public static partial void LogWorkflowStoreForeignPartitionSkipped(this ILogger logger, string partitionName);

	/// <summary>
	/// Logs that the database refused to let partition maintenance detach or drop a partition.
	/// </summary>
	/// <param name="logger">The logger instance used for recording the event.</param>
	/// <param name="partitionName">The partition the statement was about.</param>
	/// <param name="exception">The refusal.</param>
	/// <remarks>
	/// <para>
	/// Logs at <see cref="LogLevel.Error"/>. No later round succeeds until the role of the maintenance connection is a
	/// member of <c>goldbull_owner</c>; the partition and the ones after it stay, and the tables keep growing.
	/// </para>
	/// </remarks>
	[LocalizedLoggerMessage(LogLevel.Error, "Workflow store partition maintenance was refused permission on {PartitionName}: the role of the maintenance connection must be a member of goldbull_owner.")]
	public static partial void LogWorkflowStorePartitionMaintenanceRefused(this ILogger logger, string partitionName, Exception exception);

	/// <summary>
	/// Logs that the store could not send its notifications after a commit, or waited too long for the send when it ended.
	/// </summary>
	/// <param name="logger">The logger instance used for recording the event.</param>
	/// <param name="exception">What stopped the send.</param>
	/// <remarks>
	/// <para>
	/// Logs at <see cref="LogLevel.Warning"/>. The writes the notifications follow have committed. A worker that waits also
	/// polls, so a lost work-available signal costs latency only, and the change feed tells its watchers to read again once a
	/// send succeeds.
	/// </para>
	/// </remarks>
	[LocalizedLoggerMessage(LogLevel.Warning, "Workflow store could not send its notifications after a commit; workers poll for work, and change feed watchers are told to read again.")]
	public static partial void LogWorkflowStoreSignalSendFailed(this ILogger logger, Exception exception);
}
