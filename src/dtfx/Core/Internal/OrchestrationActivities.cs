// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Core.Internal;

/// <summary>
/// Implements orchestration instance state management and cleanup activities for the Durable Task Framework.
/// </summary>
/// <remarks>
/// <para>
/// This internal class provides implementation for the <see cref="IOrchestrationActivities"/> interface, offering orchestration
/// state retrieval with privacy controls and instance purging for storage maintenance. The implementation integrates with
/// OpenTelemetry for observability metrics and depends on <see cref="IOrchestrationServiceClient"/> for state queries and
/// <see cref="IOrchestrationServicePurgeClient"/> for cleanup operations.
/// </para>
/// <para>
/// The class is marked as internal and sealed as it's instantiated via reflection by the DTFx runtime during activity registration.
/// It should not be directly instantiated by application code.
/// </para>
/// </remarks>
/// <seealso cref="IOrchestrationActivities"/>
/// <seealso href="https://github.com/Azure/durabletask">Durable Task Framework Documentation</seealso>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via reflection by the DTFx runtime and used as the implementation of IOrchestrationActivities, so it is not actually unused.")]
internal sealed class OrchestrationActivities : IOrchestrationActivities
{
	#region Meters
	/// <summary>
	/// Gets the OpenTelemetry meter instance for metrics collection.
	/// </summary>
	/// <value>
	/// A <see cref="Meter"/> instance used for tracking activity execution metrics.
	/// </value>
	private readonly Meter _meterV1;
	#endregion

	#region Meter V1 Counters
	/// <summary>
	/// Gets the counter for tracking GetOrchestrationState activity executions.
	/// </summary>
	/// <value>
	/// A <see cref="Counter{T}"/> that increments for each GetOrchestrationState activity invocation.
	/// </value>
	private readonly Counter<long> _getOrchStateCountV1;

	/// <summary>
	/// Gets the up-down counter for tracking active GetOrchestrationState operations.
	/// </summary>
	/// <value>
	/// An <see cref="UpDownCounter{T}"/> that increments when operations start and decrements when they complete.
	/// </value>
	private readonly UpDownCounter<long> _activeGetOrchStateV1;

	/// <summary>
	/// Gets the counter for tracking PurgeOrchestrations activity executions.
	/// </summary>
	/// <value>
	/// A <see cref="Counter{T}"/> that increments for each PurgeOrchestrations activity invocation.
	/// </value>
	private readonly Counter<long> _purgeOrchCountV1;

	/// <summary>
	/// Gets the up-down counter for tracking active PurgeOrchestrations operations.
	/// </summary>
	/// <value>
	/// An <see cref="UpDownCounter{T}"/> that increments when operations start and decrements when they complete.
	/// </value>
	private readonly UpDownCounter<long> _activePurgeOrchV1;
	#endregion

	/// <summary>
	/// Gets the orchestration service client for state query operations.
	/// </summary>
	/// <value>
	/// An <see cref="IOrchestrationServiceClient"/> instance for querying orchestration instance states.
	/// </value>
	private readonly IOrchestrationServiceClient _orchestrationClient;

	/// <summary>
	/// Gets the orchestration service purge client for cleanup operations.
	/// </summary>
	/// <value>
	/// An <see cref="IOrchestrationServicePurgeClient"/> instance for deleting orchestration instance data from storage.
	/// </value>
	/// <remarks>
	/// This client implements the purge interface for all cleanup operations that remove historical orchestration data
	/// from the backend storage system.
	/// </remarks>
	private readonly IOrchestrationServicePurgeClient _orchestrationPurgeClient;

	/// <summary>
	/// Initializes a new instance of the <see cref="OrchestrationActivities"/> class with required clients and optional telemetry support.
	/// </summary>
	/// <param name="orchestrationClient">The orchestration service client for querying instance states.</param>
	/// <param name="orchestrationPurgeClient">The orchestration service purge client for cleanup operations.</param>
	/// <param name="meterFactory">Optional meter factory for creating OpenTelemetry meters. If <see langword="null"/>, uses <see cref="DTFxMeter.Instance"/>.</param>
	/// <remarks>
	/// <para>
	/// This constructor wires up all required dependencies and initializes OpenTelemetry counters for activity tracking and resource monitoring.
	/// The constructor performs the following initialization:
	/// </para>
	/// <para>
	/// <list type="bullet">
	///   <item>Stores the <paramref name="orchestrationClient"/> for orchestration state queries</item>
	///   <item>Stores the <paramref name="orchestrationPurgeClient"/> for orchestration cleanup and purge operations</item>
	///   <item>Creates or reuses a meter for OpenTelemetry metrics collection</item>
	///   <item>Initializes activity-specific counters for execution tracking and active operation monitoring</item>
	/// </list>
	/// </para>
	/// <para>
	/// The <paramref name="meterFactory"/> parameter allows custom telemetry integration. When <see langword="null"/>, the implementation
	/// falls back to <see cref="DTFxMeter.Instance"/> for default telemetry support.
	/// </para>
	/// </remarks>
	public OrchestrationActivities(
		IOrchestrationServiceClient orchestrationClient,
		IOrchestrationServicePurgeClient orchestrationPurgeClient,
		IMeterFactory? meterFactory
		)
	{
		_orchestrationClient = orchestrationClient;
		_orchestrationPurgeClient = orchestrationPurgeClient;
		// Use provided meter factory or fallback to shared instance
		_meterV1 = meterFactory?.Create(DTFxMeter.Instance.Name, "V1") ?? DTFxMeter.Instance;
		// Initialize counters for telemetry
		_getOrchStateCountV1 = _meterV1.CreateCounter<long>("activity.get_orchestration_state.runs");
		_activeGetOrchStateV1 = _meterV1.CreateUpDownCounter<long>("activity.get_orchestration_state.active");
		_purgeOrchCountV1 = _meterV1.CreateCounter<long>("activity.purge_orchestrations.runs");
		_activePurgeOrchV1 = _meterV1.CreateUpDownCounter<long>("activity.purge_orchestrations.active");
	}

	/// <inheritdoc />
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="instanceId"/> is <see langword="null"/> or empty.</exception>
	public async Task<OrchestrationState?> GetOrchestrationStateActivityV1Async(
		string instanceId, string? executionId = null,
		bool clearInput = true, bool clearOutput = true)
	{
		// The queried IDs are unbounded, so they go on the ambient span and never on a metric as a tag
		DTFxTracing.TagCurrent(instanceId, executionId);

		// Increment active and run counters for telemetry
		_activeGetOrchStateV1.Add(1);
		_getOrchStateCountV1.Add(1);
		try
		{
			OrchestrationState? orchestrationState = null;
			// If executionId is not provided, get the latest state for the instance
			if (string.IsNullOrWhiteSpace(executionId))
			{
				IList<OrchestrationState> result = await _orchestrationClient.GetOrchestrationStateAsync(instanceId, false).ConfigureAwait(false);
				if (result.Count > 0)
				{
					orchestrationState = result[0];
				}
			}
			else
			{
				// If executionId is provided, get the specific execution state
				orchestrationState = await _orchestrationClient.GetOrchestrationStateAsync(instanceId, executionId).ConfigureAwait(false);
			}
			// Optionally clear input/output fields for privacy before returning
			return orchestrationState?.ClearFieldsImmutably(clearInput, clearOutput);
		}
		finally
		{
			// Decrement active counter after operation completes
			_activeGetOrchStateV1.Add(-1);
		}
	}

	/// <inheritdoc />
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="limit"/> is less than or equal to zero.</exception>
	public async Task<int> PurgeOrchestrationsActivityV1Async(DateTime threshold, int limit)
	{
		// Increment active and run counters for telemetry
		_activePurgeOrchV1.Add(1);
		_purgeOrchCountV1.Add(1);
		try
		{
			// Build filter to purge orchestrations older than threshold and with specific statuses
			PurgeInstanceFilterExtended filter = new(DateTime.UnixEpoch, threshold, [
				OrchestrationStatus.Completed,
				OrchestrationStatus.ContinuedAsNew,
				OrchestrationStatus.Failed,
				OrchestrationStatus.Canceled,
				OrchestrationStatus.Terminated,
				OrchestrationStatus.Suspended,
			])
			{
				Limit = limit // Set maximum number of instances to purge
			};

			// Execute purge operation and get result
			PurgeResult result = await _orchestrationPurgeClient.PurgeInstanceStateAsync(filter).ConfigureAwait(false);
			// Return the count of deleted instances
			return result.DeletedInstanceCount;
		}
		finally
		{
			// Decrement active counter after operation completes
			_activePurgeOrchV1.Add(-1);
		}
	}
}
