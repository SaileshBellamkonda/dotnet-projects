// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// Defines steps for managing workflow instance lifecycle operations within workflows.
/// </summary>
/// <remarks>
/// <para>
/// This interface defines step contracts for workflow instance management including state inspection, monitoring,
/// and cleanup operations. These steps enable workflows to query and manage other workflow instances,
/// supporting patterns such as parent-child workflows, monitoring workflows, and maintenance operations.
/// </para>
/// <para>
/// All methods in this interface are decorated with <see cref="StepAttribute"/> to enable automatic registration
/// with the Workflow worker builder through the annotation-based discovery mechanism.
/// </para>
/// </remarks>
/// <seealso cref="WorkflowClient"/>
public interface IWorkflowMaintenanceSteps
{
	/// <summary>
	/// Retrieves the current state of a specific workflow instance including status, timestamps, and optional input/output data.
	/// </summary>
	/// <param name="instanceId">The unique identifier of the workflow instance to query.</param>
	/// <param name="executionId">Optional execution identifier for a specific execution. If <see langword="null"/>, retrieves the latest execution state.</param>
	/// <param name="clearInput">If <see langword="true"/>, excludes input data from the returned state to reduce payload size and protect sensitive information.</param>
	/// <param name="clearOutput">If <see langword="true"/>, excludes output data from the returned state to reduce payload size and protect sensitive information.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns the <see cref="WorkflowSnapshot"/> if the instance exists, or <see langword="null"/> if the instance was not found.
	/// </returns>
	/// <remarks>
	/// <para>
	/// This step queries the Workflow storage backend to retrieve workflow instance state information including execution status,
	/// creation time, completion time, and optionally the input and output data. The step is useful for monitoring workflows,
	/// implementing parent-child workflow patterns, and building workflow management tools.
	/// </para>
	/// <para>
	/// The <paramref name="clearInput"/> and <paramref name="clearOutput"/> parameters enable privacy controls and payload optimization.
	/// When set to <see langword="true"/>, the corresponding data fields are excluded from the result, which is recommended when the
	/// data is not needed or contains sensitive information.
	/// </para>
	/// </remarks>
	/// <seealso cref="WorkflowSnapshot"/>
	[Step(Name = "Workflow/GetState", Version = "V1")]
	Task<WorkflowSnapshot?> GetWorkflowStateV1Async(
		string instanceId, string? executionId = null,
		bool clearInput = true, bool clearOutput = true);

	/// <summary>
	/// Purges finished workflow instances that were created before the specified threshold, removing up to the specified limit of instances.
	/// </summary>
	/// <param name="threshold">The <see cref="DateTime"/> threshold in UTC. Finished workflows that were created before this timestamp are eligible for purging.</param>
	/// <param name="limit">The maximum number of workflow instances to purge in a single operation. Must be a positive integer.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns the number of workflow instances successfully purged from storage.
	/// </returns>
	/// <remarks>
	/// <para>
	/// This maintenance step removes historical workflow instance data from the Workflow storage backend to reduce storage usage
	/// and improve system performance. It targets workflows in terminal states (Completed, Failed, Canceled, Terminated,
	/// ContinuedAsNew) that were created before the specified threshold timestamp: the age is counted from creation, not from completion, so a long-running instance can be purged soon after it finishes. Suspended is deliberately excluded: it is not
	/// terminal, and an operator can resume a suspended instance at any time, so purging it would destroy history a later turn
	/// still replays from.
	/// </para>
	/// <para>
	/// The purge operation is batched according to the <paramref name="limit"/> parameter to prevent resource exhaustion. The actual
	/// number of instances purged may be less than the limit if fewer eligible instances exist in storage.
	/// </para>
	/// <para>
	/// Important considerations:
	/// <list type="bullet">
	///   <item>Schedule purge operations during off-peak hours to minimize impact on active workflows</item>
	///   <item>Ensure compliance with organizational audit and retention policies before purging workflow data</item>
	///   <item>Purged data cannot be recovered, so verify threshold settings carefully</item>
	///   <item>Monitor storage metrics to determine appropriate purge frequency and batch sizes</item>
	/// </list>
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// // Purge workflows older than 30 days, up to 1000 instances
	/// var cutoff = DateTime.UtcNow.AddDays(-30);
	/// int purgedCount = await workflowMaintenanceSteps.PurgeWorkflowsV1Async(cutoff, 1000);
	/// Console.WriteLine($"Purged {purgedCount} workflow instances");
	/// </code>
	/// </example>
	/// <seealso cref="WorkflowPurgeFilter"/>
	[Step(Name = "Workflow/Purge", Version = "V1")]
	Task<int> PurgeWorkflowsV1Async(DateTime threshold, int limit);
}
