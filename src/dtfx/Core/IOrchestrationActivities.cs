// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Core;

/// <summary>
/// Defines activities for managing orchestration instance lifecycle operations within Durable Task Framework workflows.
/// </summary>
/// <remarks>
/// <para>
/// This interface defines activity contracts for orchestration instance management including state inspection, monitoring,
/// and cleanup operations. These activities enable orchestrations to query and manage other orchestration instances,
/// supporting patterns such as parent-child orchestrations, monitoring workflows, and maintenance operations.
/// </para>
/// <para>
/// All methods in this interface are decorated with <see cref="ActivityAttribute"/> to enable automatic registration
/// with the DTFx worker builder through the annotation-based discovery mechanism.
/// </para>
/// </remarks>
/// <seealso cref="IOrchestrationServiceClient"/>
/// <seealso cref="IOrchestrationServicePurgeClient"/>
public interface IOrchestrationActivities
{
	/// <summary>
	/// Retrieves the current state of a specific orchestration instance including status, timestamps, and optional input/output data.
	/// </summary>
	/// <param name="instanceId">The unique identifier of the orchestration instance to query.</param>
	/// <param name="executionId">Optional execution identifier for a specific execution. If <see langword="null"/>, retrieves the latest execution state.</param>
	/// <param name="clearInput">If <see langword="true"/>, excludes input data from the returned state to reduce payload size and protect sensitive information.</param>
	/// <param name="clearOutput">If <see langword="true"/>, excludes output data from the returned state to reduce payload size and protect sensitive information.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns the <see cref="OrchestrationState"/> if the instance exists, or <see langword="null"/> if the instance was not found.
	/// </returns>
	/// <remarks>
	/// <para>
	/// This activity queries the DTFx storage backend to retrieve orchestration instance state information including execution status,
	/// creation time, completion time, and optionally the input and output data. The activity is useful for monitoring workflows,
	/// implementing parent-child orchestration patterns, and building orchestration management tools.
	/// </para>
	/// <para>
	/// The <paramref name="clearInput"/> and <paramref name="clearOutput"/> parameters enable privacy controls and payload optimization.
	/// When set to <see langword="true"/>, the corresponding data fields are excluded from the result, which is recommended when the
	/// data is not needed or contains sensitive information.
	/// </para>
	/// </remarks>
	/// <seealso cref="OrchestrationState"/>
	[Activity(Name = "Orchestration/GetState", Version = "V1")]
	Task<OrchestrationState?> GetOrchestrationStateActivityV1Async(
		string instanceId, string? executionId = null,
		bool clearInput = true, bool clearOutput = true);

	/// <summary>
	/// Purges orchestration instances that completed before the specified threshold, removing up to the specified limit of instances.
	/// </summary>
	/// <param name="threshold">The <see cref="DateTime"/> threshold in UTC. Orchestrations that completed before this timestamp will be eligible for purging.</param>
	/// <param name="limit">The maximum number of orchestration instances to purge in a single operation. Must be a positive integer.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns the number of orchestration instances successfully purged from storage.
	/// </returns>
	/// <remarks>
	/// <para>
	/// This maintenance activity removes historical orchestration instance data from the DTFx storage backend to reduce storage usage
	/// and improve system performance. It targets orchestrations in terminal states (Completed, Failed, Canceled, Terminated, Suspended,
	/// ContinuedAsNew) that completed before the specified threshold timestamp.
	/// </para>
	/// <para>
	/// The purge operation is batched according to the <paramref name="limit"/> parameter to prevent resource exhaustion. The actual
	/// number of instances purged may be less than the limit if fewer eligible instances exist in storage.
	/// </para>
	/// <para>
	/// Important considerations:
	/// <list type="bullet">
	///   <item>Schedule purge operations during off-peak hours to minimize impact on active workflows</item>
	///   <item>Ensure compliance with organizational audit and retention policies before purging orchestration data</item>
	///   <item>Purged data cannot be recovered, so verify threshold settings carefully</item>
	///   <item>Monitor storage metrics to determine appropriate purge frequency and batch sizes</item>
	/// </list>
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// // Purge orchestrations older than 30 days, up to 1000 instances
	/// var cutoff = DateTime.UtcNow.AddDays(-30);
	/// int purgedCount = await orchestrationActivities.PurgeOrchestrationsActivityV1Async(cutoff, 1000);
	/// Console.WriteLine($"Purged {purgedCount} orchestration instances");
	/// </code>
	/// </example>
	/// <seealso cref="PurgeInstanceFilterExtended"/>
	/// <seealso href="https://docs.microsoft.com/azure/durable-functions-instance-management">Durable Functions Instance Management</seealso>
	[Activity(Name = "Orchestration/Purge", Version = "V1")]
	Task<int> PurgeOrchestrationsActivityV1Async(DateTime threshold, int limit);
}
