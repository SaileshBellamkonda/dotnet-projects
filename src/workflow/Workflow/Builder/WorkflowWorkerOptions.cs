// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Builder;

/// <summary>
/// Tuning knobs for a <see cref="WorkflowWorker"/> registered via <see cref="WorkflowServiceCollectionExtensions.AddWorkflowWorker"/>.
/// </summary>
/// <remarks>
/// <see cref="WorkflowWorker"/> itself is configured through <see langword="init"/>-only properties set once at
/// construction — the shape a caller wiring a worker up directly (outside DI) uses. This class exists for the DI
/// path instead: <see cref="WorkflowWorkerBuilder.Build"/> resolves the named <see cref="IOptionsMonitor{TOptions}"/>
/// instance for the worker's own <c>serviceKey</c> (or <see cref="Options.DefaultName"/> when unkeyed) and copies
/// each value onto the worker it builds, so a host configures a worker the same way it configures everything else
/// registered through <c>IServiceCollection</c> — <c>services.Configure&lt;WorkflowWorkerOptions&gt;(o =&gt; ...)</c>
/// or a bound configuration section — rather than through a builder-time delegate.
/// <para>
/// Every default here matches <see cref="WorkflowWorker"/>'s own property default exactly, so a host that never
/// configures this type at all sees identical behavior to constructing a <see cref="WorkflowWorker"/> directly.
/// </para>
/// </remarks>
public sealed class WorkflowWorkerOptions
{
	/// <summary>Gets or sets the maximum number of workflow instances dispatched concurrently.</summary>
	public int MaxConcurrentWorkflows { get; set; } = 20;

	/// <summary>Gets or sets the maximum number of steps run concurrently.</summary>
	public int MaxConcurrentSteps { get; set; } = 20;

	/// <summary>Gets or sets the maximum number of durable entities dispatched concurrently.</summary>
	public int MaxConcurrentEntities { get; set; } = 20;

	/// <summary>Gets or sets the number of independent fetch loops claiming workflow work.</summary>
	public int WorkflowDispatcherCount { get; set; } = 1;

	/// <summary>Gets or sets the number of independent fetch loops claiming step work.</summary>
	public int StepDispatcherCount { get; set; } = 1;

	/// <summary>Gets or sets the number of independent fetch loops claiming entity work.</summary>
	public int EntityDispatcherCount { get; set; } = 1;

	/// <summary>Gets or sets the maximum time a graceful stop waits for in-flight work to finish, on each dispatcher, before aborting it.</summary>
	public TimeSpan GracefulStopTimeout { get; set; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets or sets the shortest delay between successive lock-renewal attempts on any dispatcher.</summary>
	public TimeSpan MinRenewalInterval { get; set; } = TimeSpan.FromSeconds(5);

	/// <summary>Gets or sets the longest delay between successive lock-renewal attempts on any dispatcher.</summary>
	public TimeSpan MaxRenewalInterval { get; set; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets or sets how far ahead of a lock's expiry a renewal is attempted, on any dispatcher.</summary>
	public TimeSpan RenewalSafetyMargin { get; set; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets or sets the maximum number of times a work item may be claimed before it is failed outright instead of run again. Zero disables the cutoff.</summary>
	/// <remarks>A step under a published step name (see <see cref="WorkflowPublishedSteps"/>) is failed only after the larger of this and 300 claims.</remarks>
	public int MaxDeliveryAttempts { get; set; } = 10;

	/// <summary>Gets or sets the longest a single dispatch loop's own backoff delay is allowed to grow to, on any dispatcher.</summary>
	public TimeSpan MaxBackoff { get; set; } = TimeSpan.FromMinutes(1);

	/// <summary>Gets or sets the starting delay before a failing item's first retry.</summary>
	public TimeSpan RetryDelayBase { get; set; } = TimeSpan.FromSeconds(1);

	/// <summary>Gets or sets the longest a failing item's retry delay is allowed to grow to.</summary>
	public TimeSpan RetryDelayMax { get; set; } = TimeSpan.FromMinutes(5);

	/// <summary>Gets or sets whether this worker periodically publishes an instance-count-by-status gauge.</summary>
	/// <remarks>See <see cref="WorkflowWorker.CollectInstanceCountMetrics"/> for the query cost this opts into.</remarks>
	public bool CollectInstanceCountMetrics { get; set; }

	/// <summary>Gets or sets how often <see cref="CollectInstanceCountMetrics"/>'s gauge is refreshed.</summary>
	public TimeSpan InstanceCountRefreshInterval { get; set; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets or sets whether what workflows and steps log is kept in the workflow log store. Defaults to <see langword="true"/>.</summary>
	/// <remarks>
	/// Set it to <see langword="false"/> to keep nothing. What is kept is stored with the instance and readable through the
	/// REST API by whoever may read logs. See <see cref="WorkflowWorker.CaptureLogs"/>.
	/// </remarks>
	public bool CaptureLogs { get; set; } = true;

	/// <summary>Gets or sets the most UTF-8 bytes one kept entry's message and exception text hold together.</summary>
	/// <remarks>A worker that logs through the REST API can lower this but not raise it above the default.</remarks>
	public int MaxLogEntryBytes { get; set; } = WorkflowLogLimits.DEFAULT_MAX_ENTRY_BYTES;

	/// <summary>Gets or sets the most entries one execution keeps, after which a marker says the rest were dropped.</summary>
	/// <remarks>A worker that logs through the REST API can lower this but not raise it above the default.</remarks>
	public int MaxLogEntriesPerExecution { get; set; } = WorkflowLogLimits.DEFAULT_MAX_ENTRIES_PER_EXECUTION;

	/// <summary>Gets or sets whether the worker lists itself in the worker registry while it runs.</summary>
	/// <remarks>
	/// On by default; set <see langword="false"/> to keep the host name and the registrations private. See
	/// <see cref="WorkflowWorker.PublishRegistry"/>.
	/// </remarks>
	public bool PublishRegistry { get; set; } = true;

	/// <summary>Gets or sets how often the worker tells the worker registry it is still there. At most one day.</summary>
	/// <remarks>A worker silent for three intervals is listed as stale.</remarks>
	public TimeSpan HeartbeatInterval { get; set; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets or sets the id the worker is listed under, or <see langword="null"/> for one made of the host name and process id.</summary>
	/// <remarks>See <see cref="WorkflowWorker.WorkerId"/>.</remarks>
	public string? WorkerId { get; set; }
}
