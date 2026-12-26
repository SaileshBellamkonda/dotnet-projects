// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// Implements version 2 of the cleanup workflow for automated purging of expired workflow instances.
/// </summary>
/// <remarks>
/// <para>
/// This workflow maintains Workflow instance storage health by periodically purging workflow records that exceed a configurable
/// age threshold. It implements a continuous cleanup loop that processes batches of expired instances and automatically continues
/// execution using the ContinueAsNew pattern to avoid workflow history growth.
/// </para>
/// <para>
/// Key features and capabilities:
/// <list type="bullet">
///   <item>Incremental, cursor-based purging for efficient scalability and resumption across executions</item>
///   <item>Fully configurable age threshold, execution frequency, and batch size through <see cref="CleanupWorkflowV2Input"/></item>
///   <item>OpenTelemetry integration for comprehensive observability and metrics tracking</item>
///   <item>Uses Workflow's ContinueAsNew pattern for long-running cleanup processes without history accumulation</item>
///   <item>Automatic timer-based scheduling for periodic execution intervals</item>
///   <item>Resilient error handling that continues cleanup even when individual purge operations fail</item>
/// </list>
/// </para>
/// <para>
/// The workflow executes up to 50 purge iterations per instance before continuing as new, balancing between progress
/// and preventing excessive workflow history growth.
/// </para>
/// </remarks>
/// <seealso cref="CleanupWorkflowV2Input"/>
/// <seealso cref="IWorkflowMaintenanceSteps"/>
/// <seealso cref="WorkflowConstants"/>
[Workflow(Name = WORKFLOW_CLEANUP_NAME, Version = WORKFLOW_CLEANUP_VERSION_2)]
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via reflection by the Workflow runtime, so it is not actually unused.")]
internal sealed class CleanupWorkflowV2 : WorkflowBase<CleanupWorkflowV2Input, EmptyResult>
{
	/// <summary>
	/// Records purged-entry and active-execution metrics through <see cref="EngineMetrics"/>'s own per-meter
	/// cache, never a per-instance <see cref="Meter"/>.
	/// </summary>
	/// <remarks>
	/// A fresh <see cref="CleanupWorkflowV2"/> instance is constructed on <strong>every turn</strong> — replay
	/// re-derives all workflow state from scratch, and this workflow's whole design is to run forever via
	/// <see cref="WorkflowRunContext.ContinueAsNew"/>, so "once per turn" is not a bounded number of times over an
	/// instance's life. Creating <c>Counter</c>/<c>UpDownCounter</c> objects in this class's own constructor (the
	/// pattern <c>docs/dev/code-standards.md</c> prescribes for steps, which really do run once per dispatch) would
	/// still mint fresh instruments on every one of those turns. Going through
	/// <see cref="EngineMetrics.For(Meter)"/>'s <see cref="ConditionalWeakTable{TKey, TValue}"/> cache instead —
	/// the same instrument set the dispatchers themselves use — means the actual <c>Counter</c>/<c>UpDownCounter</c>
	/// objects are created exactly once per <see cref="WorkflowEngineMeter"/>, no matter how many turns or
	/// instances run.
	/// </remarks>
	private static readonly EngineMetrics _metrics = EngineMetrics.For(WorkflowEngineMeter.Instance);

	/// <summary>
	/// Executes the cleanup workflow logic, purging old workflow instances in batches with automatic continuation.
	/// </summary>
	/// <param name="context">The enhanced workflow context providing access to steps, timers, and workflow state.</param>
	/// <param name="input">Configuration parameters specifying cleanup behavior including age limits, frequency, batch size, and cursor position.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns an <see cref="EmptyResult"/> indicating successful completion of the current cleanup batch.</returns>
	/// <remarks>
	/// <para>
	/// This method implements the core cleanup workflow. It performs the following operations:
	/// </para>
	/// <para>
	/// <list type="number">
	///   <item>Marks this generation active via <see cref="EngineMetrics"/>'s cached instruments</item>
	///   <item>Creates a dynamic proxy client for invoking <see cref="IWorkflowMaintenanceSteps"/> methods</item>
	///   <item>Parses the MaxAge and Frequency ISO 8601 duration strings from the input configuration</item>
	///   <item>Determines the starting cursor position (either from input or calculated from current time minus MaxAge)</item>
	///   <item>Executes up to 50 purge iterations, each performing:
	///     <list type="bullet">
	///       <item>Waits until workflows at the cursor position exceed the MaxAge threshold</item>
	///       <item>Invokes the purge step to remove up to Limit instances older than the cursor</item>
	///       <item>Records metrics for purged instance counts</item>
	///       <item>Advances the cursor by Frequency if fewer than Limit instances were purged</item>
	///     </list>
	///   </item>
	///   <item>Continues the workflow as new with updated cursor position to maintain long-running execution</item>
	/// </list>
	/// </para>
	/// <para>
	/// The workflow uses Workflow timers to implement waiting periods and handles purge step failures gracefully by catching
	/// and suppressing exceptions, ensuring the cleanup loop continues even when individual operations fail.
	/// </para>
	/// </remarks>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Workflow must catch all exceptions to ensure durable workflow reliability.")]
	[SuppressMessage("GoldBull.Workflow", "GBWF008:Static state used in workflow code", Justification = "The static instrument set only records metrics. The workflow reads nothing from it, so a replay cannot take another path.")]
	protected override async Task<EmptyResult> ExecuteAsync(WorkflowRunContext context, CleanupWorkflowV2Input input)
	{
		// Create maintenance-steps client for invoking purge operations
		IWorkflowMaintenanceSteps steps = context.CreateClient<IWorkflowMaintenanceSteps>();

		// Parse max age and frequency from input (ISO 8601 duration format)
		TimeSpan maxAge = XmlConvert.ToTimeSpan(input.MaxAge);
		TimeSpan frequency = XmlConvert.ToTimeSpan(input.Frequency);

		// Determine the starting cursor for purging (either from input or based on current time minus maxAge)
		DateTime cursor = input.Cursor ?? context.CurrentUtcDateTime.Add(-maxAge);

		// Guarded by IsReplaying: this method runs from the top on every turn, not once per generation -- a
		// generation with N real waits (a CreateTimer that genuinely suspends) replays this line N times before
		// the loop below finally completes and the matching CleanupFinished() below runs. An unguarded call here
		// would grow the active gauge by N-1 per generation instead of net zero.
		if (!context.IsReplaying)
		{
			_metrics.CleanupStarted();
		}

		try
		{
			// Perform up to 50 purge iterations per workflow instance
			for (int i = 0; i < 50; i++)
			{
				// Calculate the next time to wait until before purging
				DateTime waitUntil = cursor.Add(maxAge);
				// If the waitUntil time is in the future, create a timer to delay execution
				if (waitUntil > context.CurrentUtcDateTime)
				{
					await context.CreateTimer(waitUntil, true).ConfigureAwait(true);
				}

				int purgeCount = 0;

				try
				{
					// Attempt to purge workflows older than the cursor
					purgeCount = await steps.PurgeWorkflowsV1Async(cursor, input.Limit).ConfigureAwait(true);
				}
				catch (StepFailedException)
				{
					// Swallow a declared step failure to ensure the cleanup loop continues past it. Narrowed from
					// a bare catch: that also swallowed OperationCanceledException, which WorkflowReplayExecutor.Execute
					// relies on propagating out of the body to distinguish a canceled turn from a genuine failure.
				}

				// Recorded once per generation, not once per replay of the same historical purge count -- see the
				// IsReplaying guard on CleanupStarted() above for why an unguarded call here double-counts.
				if (!context.IsReplaying)
				{
					_metrics.RecordCleanupPurged(purgeCount);
				}

				// If fewer than the limit were purged, advance the cursor by frequency
				if (purgeCount < input.Limit)
				{
					cursor = cursor.Add(frequency);
				}
			}

			// Continue as new to keep the workflow running and maintain state
			context.ContinueAsNew(new CleanupWorkflowV2Input
			{
				Cursor = cursor,
				MaxAge = input.MaxAge,
				Frequency = input.Frequency,
				Limit = input.Limit
			});

			// Return an empty result to indicate completion of this batch
			return new();
		}
		finally
		{
			// Mark this workflow as inactive. Not IsReplaying-guarded like the two calls above: this runs exactly
			// once per generation regardless -- ExecuteAsync only reaches its own completion (return or an
			// unhandled exception) on the turn that genuinely finishes the loop, never during a replay pass that
			// resolves an already-recorded past event.
			_metrics.CleanupFinished();
		}
	}
}
