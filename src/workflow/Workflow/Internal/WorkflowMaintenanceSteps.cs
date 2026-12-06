// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Internal;

/// <summary>
/// Implements workflow instance inspection and cleanup as steps a workflow can schedule.
/// </summary>
/// <remarks>
/// <para>
/// Reads and purges through a <see cref="WorkflowClient"/> rather than through the storage contract directly. A
/// domain step holding the store SPI is precisely the coupling the provider collapse removes: the client is the
/// supported outside-the-engine surface, and it already carries exactly the two members these steps need.
/// </para>
/// <para>
/// Internal and sealed: it is resolved by the registration in
/// <c>WorkflowWorkerRegistrationExtensions.AddWorkflowMaintenanceSteps</c> and invoked reflectively as a
/// step, never constructed by application code.
/// </para>
/// </remarks>
/// <seealso cref="IWorkflowMaintenanceSteps"/>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "Registered as the implementation of IWorkflowMaintenanceSteps and invoked reflectively as a step, so it is not actually unused.")]
internal sealed class WorkflowMaintenanceSteps : IWorkflowMaintenanceSteps
{
	#region Meters
	/// <summary>
	/// The OpenTelemetry meter instance for metrics collection.
	/// </summary>
	private readonly Meter _meterV1;
	#endregion

	#region Meter V1 Counters
	/// <summary>
	/// Counts GetWorkflowState step executions.
	/// </summary>
	private readonly Counter<long> _getStateCountV1;

	/// <summary>
	/// Tracks in-flight GetWorkflowState operations.
	/// </summary>
	private readonly UpDownCounter<long> _activeGetStateV1;

	/// <summary>
	/// Counts PurgeWorkflows step executions.
	/// </summary>
	private readonly Counter<long> _purgeCountV1;

	/// <summary>
	/// Tracks in-flight PurgeWorkflows operations.
	/// </summary>
	private readonly UpDownCounter<long> _activePurgeV1;
	#endregion

	/// <summary>
	/// The client these steps read and purge through.
	/// </summary>
	private readonly WorkflowClient _client;

	/// <summary>
	/// Initializes a new instance of the <see cref="WorkflowMaintenanceSteps"/> class.
	/// </summary>
	/// <param name="client">The workflow client used to read instance state and purge completed instances.</param>
	/// <param name="meterFactory">Optional factory for creating OpenTelemetry meters. If <see langword="null"/>, uses <see cref="WorkflowEngineMeter.Instance"/>.</param>
	public WorkflowMaintenanceSteps(WorkflowClient client, IMeterFactory? meterFactory)
	{
		_client = client;
		// Use provided meter factory or fallback to shared instance
		_meterV1 = meterFactory?.Create(WorkflowEngineMeter.Instance.Name, "V1") ?? WorkflowEngineMeter.Instance;
		// Initialize counters for telemetry
		_getStateCountV1 = _meterV1.CreateCounter<long>("step.get_workflow_state.runs");
		_activeGetStateV1 = _meterV1.CreateUpDownCounter<long>("step.get_workflow_state.active");
		_purgeCountV1 = _meterV1.CreateCounter<long>("step.purge_workflows.runs");
		_activePurgeV1 = _meterV1.CreateUpDownCounter<long>("step.purge_workflows.active");
	}

	/// <inheritdoc />
	/// <exception cref="ArgumentException">Thrown when <paramref name="instanceId"/> is <see langword="null"/>, empty, or whitespace.</exception>
	public async Task<WorkflowSnapshot?> GetWorkflowStateV1Async(
		string instanceId, string? executionId = null,
		bool clearInput = true, bool clearOutput = true)
	{
		// Increment active and run counters for telemetry
		_activeGetStateV1.Add(1);
		_getStateCountV1.Add(1);
		try
		{
			WorkflowSnapshot? snapshot = await _client.GetStateAsync(instanceId, executionId).ConfigureAwait(false);

			// Optionally clear input/output before returning, for payload size and to keep whatever the workflow
			// carried out of a caller's reach. A `with` expression rather than a helper: the snapshot is a record
			// with init-only properties, so this is already the non-mutating clear the old helper's name promised.
			return snapshot is null
				? null
				: snapshot with
				{
					Input = clearInput ? null : snapshot.Input,
					Output = clearOutput ? null : snapshot.Output,
				};
		}
		finally
		{
			// Decrement active counter after operation completes
			_activeGetStateV1.Add(-1);
		}
	}

	/// <inheritdoc />
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="limit"/> is less than or equal to zero.</exception>
	public async Task<int> PurgeWorkflowsV1Async(DateTime threshold, int limit)
	{
		// Increment active and run counters for telemetry
		_activePurgeV1.Add(1);
		_purgeCountV1.Add(1);
		try
		{
			// Every terminal status, plus ContinuedAsNew — a superseded generation is finished even though the
			// instance it belongs to may not be. Suspended is deliberately excluded: it is not terminal, and an
			// operator can resume it at any time, so purging it would destroy history a later turn still replays
			// from — the same reasoning the REST bulk-purge route enforces on every caller-supplied filter.
			WorkflowPurgeFilter filter = new()
			{
				CreatedTimeFrom = DateTime.UnixEpoch,
				CreatedTimeTo = threshold,
				CompletedTimeTo = threshold,
				RuntimeStatus =
				[
					WorkflowStatus.Completed,
					WorkflowStatus.ContinuedAsNew,
					WorkflowStatus.Failed,
					WorkflowStatus.Canceled,
					WorkflowStatus.Terminated,
				],
				Limit = limit,
			};

			WorkflowPurgeResult result = await _client.PurgeAsync(filter).ConfigureAwait(false);
			// Return the count of deleted instances
			return result.DeletedInstanceCount;
		}
		finally
		{
			// Decrement active counter after operation completes
			_activePurgeV1.Add(-1);
		}
	}
}
