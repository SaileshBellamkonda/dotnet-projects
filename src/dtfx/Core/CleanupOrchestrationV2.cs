// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Core;

/// <summary>
/// Implements version 2 of the cleanup orchestration for automated purging of expired Durable Task Framework orchestration instances.
/// </summary>
/// <param name="meterFactory">Optional factory for creating OpenTelemetry meters to track orchestration execution metrics. If <see langword="null"/>, uses <see cref="DTFxMeter.Instance"/>.</param>
/// <remarks>
/// <para>
/// This orchestration maintains DTFx instance storage health by periodically purging orchestration records that exceed a configurable
/// age threshold. It implements a continuous cleanup loop that processes batches of expired instances and automatically continues
/// execution using the ContinueAsNew pattern to avoid orchestration history growth.
/// </para>
/// <para>
/// Key features and capabilities:
/// <list type="bullet">
///   <item>Incremental, cursor-based purging for efficient scalability and resumption across executions</item>
///   <item>Fully configurable age threshold, execution frequency, and batch size through <see cref="CleanupOrchestrationV2Input"/></item>
///   <item>OpenTelemetry integration for comprehensive observability and metrics tracking</item>
///   <item>Uses DTFx's ContinueAsNew pattern for long-running cleanup processes without history accumulation</item>
///   <item>Automatic timer-based scheduling for periodic execution intervals</item>
///   <item>Resilient error handling: a failed purge is counted and retried for the same range after one <see cref="CleanupOrchestrationV2Input.Frequency"/>, so no range is skipped</item>
///   <item>Replay-safe telemetry: metrics are recorded only on the live pass, never while the engine replays the history</item>
/// </list>
/// </para>
/// <para>
/// The orchestration executes up to 50 purge iterations per instance before continuing as new, balancing between progress
/// and preventing excessive orchestration history growth.
/// </para>
/// <para>
/// The input is validated before anything is scheduled: <see cref="CleanupOrchestrationV2Input.MaxAge"/> must be a non-negative ISO 8601 duration,
/// <see cref="CleanupOrchestrationV2Input.Frequency"/> a positive one and <see cref="CleanupOrchestrationV2Input.Limit"/> greater than zero. An input that is not
/// valid fails the instance with one <see cref="ArgumentException"/> that names every fault.
/// </para>
/// </remarks>
/// <seealso cref="CleanupOrchestrationV2Input"/>
/// <seealso cref="IOrchestrationActivities"/>
/// <seealso cref="DTFxCoreConstants"/>
/// <seealso href="https://learn.microsoft.com/en-us/azure/durable-task/">Durable Task Framework Documentation</seealso>
[Orchestration(Name = ORCHESTRATION_CLEANUP_NAME, Version = ORCHESTRATION_CLEANUP_VERSION_2)]
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via reflection by the DTFx runtime, so it is not actually unused.")]
internal sealed class CleanupOrchestrationV2(IMeterFactory? meterFactory) : OrchestrationBase<CleanupOrchestrationV2Input, EmptyResult>
{
	#region Meters
	/// <summary>
	/// Gets the OpenTelemetry meter instance for telemetry metrics collection.
	/// </summary>
	/// <value>
	/// A <see cref="Meter"/> instance used to track purged entries and active orchestration executions.
	/// </value>
	/// <remarks>
	/// The meter is created from the provided <see cref="IMeterFactory"/> or falls back to <see cref="DTFxMeter.Instance"/>
	/// if no factory is available. It's configured with the version identifier from <see cref="ORCHESTRATION_CLEANUP_VERSION_2"/>.
	/// </remarks>
	private readonly Meter _meter = meterFactory?.Create(DTFxMeter.Instance.Name, ORCHESTRATION_CLEANUP_VERSION_2) ?? DTFxMeter.Instance;
	#endregion

	/// <summary>
	/// Executes the cleanup orchestration logic, purging old orchestration instances in batches with automatic continuation.
	/// </summary>
	/// <param name="context">The enhanced orchestration context providing access to activities, timers, and orchestration state.</param>
	/// <param name="input">Configuration parameters specifying cleanup behavior including age limits, frequency, batch size, and cursor position.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns an <see cref="EmptyResult"/> indicating successful completion of the current cleanup batch.</returns>
	/// <remarks>
	/// <para>
	/// This method implements the core cleanup orchestration workflow. It performs the following operations:
	/// </para>
	/// <para>
	/// <list type="number">
	///   <item>Validates the input and parses the MaxAge and Frequency ISO 8601 duration strings, failing fast with an <see cref="ArgumentException"/> when they cannot be used</item>
	///   <item>Initializes OpenTelemetry counters for tracking purged entries, purge failures and active executions (untagged: instance and execution IDs go on the ambient span, never on a metric)</item>
	///   <item>Creates a dynamic proxy client for invoking <see cref="IOrchestrationActivities"/> methods</item>
	///   <item>Determines the starting cursor position (either from input or calculated from current time minus MaxAge)</item>
	///   <item>Executes up to 50 purge iterations, each performing:
	///     <list type="bullet">
	///       <item>Waits until orchestrations at the cursor position exceed the MaxAge threshold</item>
	///       <item>Invokes the purge activity to remove up to Limit instances older than the cursor</item>
	///       <item>Records metrics for purged instance counts</item>
	///       <item>Advances the cursor by Frequency if fewer than Limit instances were purged</item>
	///       <item>When the purge activity fails: counts the failure, waits one Frequency and retries the same range; the cursor does not move</item>
	///     </list>
	///   </item>
	///   <item>Continues the orchestration as new with updated cursor position to maintain long-running execution</item>
	/// </list>
	/// </para>
	/// <para>
	/// The orchestration uses DTFx timers to implement waiting periods. A purge activity that fails (<see cref="DurableTaskFailedException"/>) does not
	/// end the orchestration and does not skip its range: the failure is counted on <c>orchestration.cleanup.purge_failures</c>, the orchestration waits one
	/// frequency, and the next iteration purges the same cursor again. The iteration that failed still counts towards the 50 per generation, so a purge that
	/// keeps failing retries at most once per frequency and never runs hot.
	/// </para>
	/// <para>
	/// Metrics are recorded only when the engine is not replaying: the engine runs this method from the top on every turn, so an unguarded call would
	/// record the same purge again on every later turn.
	/// </para>
	/// </remarks>
	/// <exception cref="ArgumentException">The input has a <c>MaxAge</c> or <c>Frequency</c> that is not a valid duration, a negative <c>MaxAge</c>, a <c>Frequency</c> that is not positive, or a <c>Limit</c> that is not greater than zero.</exception>
	protected override async Task<EmptyResult> ExecuteAsync(EOrchestrationContext context, CleanupOrchestrationV2Input input)
	{
		// Reject an input the loop cannot run before anything is scheduled or counted
		(TimeSpan maxAge, TimeSpan frequency) = ParseInput(input);

		// Counter to track the number of purged orchestration entries
		Counter<long> purgedRecordCount = _meter.CreateCounter<long>("orchestration.cleanup.purged_entries");
		// Counter to track the purge activities that failed and are retried
		Counter<long> purgeFailureCount = _meter.CreateCounter<long>("orchestration.cleanup.purge_failures");
		// UpDownCounter to track active orchestration executions
		UpDownCounter<long> activeOrch = _meter.CreateUpDownCounter<long>("orchestration.cleanup.active");

		// Instance and execution IDs are unbounded, so they go on the ambient span (replay-safe) and never on a metric as a tag
		DTFxTracing.TagCurrent(context.OrchestrationInstance.InstanceId, context.OrchestrationInstance.ExecutionId);

		// Create orchestration activities client for invoking purge operations
		IOrchestrationActivities activities = context.CreateClient<IOrchestrationActivities>();

		// Determine the starting cursor for purging (either from input or based on current time minus maxAge)
		DateTime cursor = input.Cursor ?? context.CurrentUtcDateTime.Add(-maxAge);
		// Mark this orchestration as active. This method runs from the top on every turn, so only the live pass records it: a replay would add it once more per turn.
		if (!context.BaseContext.IsReplaying)
		{
			activeOrch.Add(1);
		}

		try
		{
			// Perform up to 50 purge iterations per orchestration instance
			for (int i = 0; i < 50; i++)
			{
				// Calculate the next time to wait until before purging
				DateTime waitUntil = cursor.Add(maxAge);
				// If the waitUntil time is in the future, create a timer to delay execution
				if (waitUntil > context.CurrentUtcDateTime)
				{
					await context.CreateTimer(waitUntil, true).ConfigureAwait(true);
				}

				int purgeCount;

				try
				{
					// Attempt to purge orchestrations older than the cursor
					purgeCount = await activities.PurgeOrchestrationsActivityV1Async(cursor, input.Limit).ConfigureAwait(true);
				}
				catch (DurableTaskFailedException)
				{
					// The purge activity failed: count it, wait one frequency and try the same range again. The cursor must not move, or the range would be skipped for good.
					if (!context.BaseContext.IsReplaying)
					{
						purgeFailureCount.Add(1);
					}

					await context.CreateTimer(context.CurrentUtcDateTime.Add(frequency), true).ConfigureAwait(true);
					continue;
				}

				// Record the number of purged entries for telemetry (live pass only, as above)
				if (!context.BaseContext.IsReplaying)
				{
					purgedRecordCount.Add(purgeCount);
				}

				// If fewer than the limit were purged, advance the cursor by frequency
				if (purgeCount < input.Limit)
				{
					cursor = cursor.Add(frequency);
				}
			}

			// Continue as new to keep the orchestration running and maintain state
			context.ContinueAsNew(new CleanupOrchestrationV2Input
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
			// Mark this orchestration as inactive (live pass only, like the increment)
			if (!context.BaseContext.IsReplaying)
			{
				activeOrch.Add(-1);
			}
		}
	}

	/// <summary>
	/// Checks the input and parses its two durations.
	/// </summary>
	/// <param name="input">The orchestration input.</param>
	/// <returns>The maximum age and the frequency.</returns>
	/// <exception cref="ArgumentException">The input cannot be run; the message names every fault.</exception>
	private static (TimeSpan MaxAge, TimeSpan Frequency) ParseInput(CleanupOrchestrationV2Input input)
	{
		List<string> problems = [];
		TimeSpan? maxAge = ParseDuration(input.MaxAge, nameof(CleanupOrchestrationV2Input.MaxAge), problems);
		TimeSpan? frequency = ParseDuration(input.Frequency, nameof(CleanupOrchestrationV2Input.Frequency), problems);

		if (maxAge < TimeSpan.Zero)
		{
			problems.Add($"{nameof(CleanupOrchestrationV2Input.MaxAge)} must not be negative.");
		}

		if (frequency <= TimeSpan.Zero)
		{
			problems.Add($"{nameof(CleanupOrchestrationV2Input.Frequency)} must be greater than zero.");
		}

		if (input.Limit <= 0)
		{
			problems.Add($"{nameof(CleanupOrchestrationV2Input.Limit)} must be greater than zero.");
		}

		if (problems.Count > 0)
		{
			throw new ArgumentException(string.Join(" ", problems), nameof(input));
		}

		return (maxAge!.Value, frequency!.Value);
	}

	private static TimeSpan? ParseDuration(string? value, string name, List<string> problems)
	{
		try
		{
			return XmlConvert.ToTimeSpan(value!);
		}
		catch (Exception ex) when (ex is FormatException or OverflowException or ArgumentNullException)
		{
			problems.Add($"{name} '{value}' is not an ISO 8601 duration (for example P7D or PT30M).");
			return null;
		}
	}
}
