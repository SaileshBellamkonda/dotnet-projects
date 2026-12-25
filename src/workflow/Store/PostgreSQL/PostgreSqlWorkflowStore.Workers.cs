// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Store.Internal;

namespace GoldBull.Workflow.Store;

/// <summary>
/// This provider's <see cref="IWorkflowWorkerRegistry"/> surface, over <c>SP_REGISTER_WORKER</c>,
/// <c>SP_HEARTBEAT_WORKER</c>, <c>SP_REMOVE_WORKER</c> and <c>FN_LIST_WORKERS</c>.
/// </summary>
internal sealed partial class PostgreSqlWorkflowStore : IWorkflowWorkerRegistry
{
	/// <inheritdoc />
	/// <exception cref="ArgumentNullException"><paramref name="registration"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="registration"/> exceeds the limits or is otherwise invalid.</exception>
	async Task IWorkflowWorkerRegistry.RegisterWorkerAsync(WorkflowWorkerRegistration registration, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(registration);
		if (WorkflowWorkerRegistryLimits.Validate(registration) is { } problem)
		{
			throw new ArgumentException(problem, nameof(registration));
		}

		WorkflowDefinitionDescriptor[] listed = [.. registration.Definitions];
		string definitions = JsonSerializer.Serialize(listed, WorkflowJsonSerializerContext.Default.WorkflowDefinitionDescriptorArray);
		// A registration without steps sends an empty array: the procedure's default does not cover a NULL argument.
		WorkflowStepDescriptor[] listedSteps = [.. registration.Steps];
		string steps = JsonSerializer.Serialize(listedSteps, WorkflowJsonSerializerContext.Default.WorkflowStepDescriptorArray);

		try
		{
			await Metrics.RecordCommandAsync(StoreMetrics.OPERATION_REGISTER_WORKER, () => DataSource.ExecuteNonQueryAsync(
				"CALL WORKFLOW.SP_REGISTER_WORKER(@P_HUB, @P_WORKER_ID, @P_HEARTBEAT_INTERVAL, @P_DEFINITIONS, @P_STEPS)",
				parameterConfigurator: parameters =>
				{
					parameters.AddWithValue("P_HUB", HubName);
					parameters.AddWithValue("P_WORKER_ID", registration.WorkerId);
					parameters.AddWithValue("P_HEARTBEAT_INTERVAL", NpgsqlDbType.Interval, registration.HeartbeatInterval);
					parameters.AddWithValue("P_DEFINITIONS", NpgsqlDbType.Jsonb, definitions);
					parameters.AddWithValue("P_STEPS", NpgsqlDbType.Jsonb, steps);
				},
				cancellationToken: cancellationToken)).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is PostgresException or NpgsqlException)
		{
			throw TranslateToWorkflowStoreException(ex);
		}
	}

	/// <inheritdoc />
	/// <exception cref="ArgumentException"><paramref name="workerId"/> is <see langword="null"/>, empty, or white space.</exception>
	async Task<bool> IWorkflowWorkerRegistry.HeartbeatWorkerAsync(string workerId, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(workerId);

		try
		{
			return await Metrics.RecordCommandAsync(StoreMetrics.OPERATION_HEARTBEAT_WORKER, () => DataSource.ExecuteReaderFirstAsync(
				"CALL WORKFLOW.SP_HEARTBEAT_WORKER(@P_HUB, @P_WORKER_ID, FALSE)",
				record => Task.FromResult(record.GetFieldValue<bool>(0)),
				parameterConfigurator: parameters =>
				{
					parameters.AddWithValue("P_HUB", HubName);
					parameters.AddWithValue("P_WORKER_ID", workerId);
				},
				cancellationToken: cancellationToken)).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is PostgresException or NpgsqlException)
		{
			throw TranslateToWorkflowStoreException(ex);
		}
	}

	/// <inheritdoc />
	/// <exception cref="ArgumentException"><paramref name="workerId"/> is <see langword="null"/>, empty, or white space.</exception>
	async Task IWorkflowWorkerRegistry.RemoveWorkerAsync(string workerId, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(workerId);

		try
		{
			await Metrics.RecordCommandAsync(StoreMetrics.OPERATION_REMOVE_WORKER, () => DataSource.ExecuteNonQueryAsync(
				"CALL WORKFLOW.SP_REMOVE_WORKER(@P_HUB, @P_WORKER_ID)",
				parameterConfigurator: parameters =>
				{
					parameters.AddWithValue("P_HUB", HubName);
					parameters.AddWithValue("P_WORKER_ID", workerId);
				},
				cancellationToken: cancellationToken)).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is PostgresException or NpgsqlException)
		{
			throw TranslateToWorkflowStoreException(ex);
		}
	}

	/// <inheritdoc />
	async Task<IReadOnlyList<WorkflowWorkerInfo>?> IWorkflowWorkerRegistry.ListWorkersAsync(CancellationToken cancellationToken)
	{
		long start = Stopwatch.GetTimestamp();
		try
		{
			List<WorkflowWorkerInfo> results = [];
			await foreach (WorkflowWorkerInfo worker in DataSource.ExecuteReaderStreamAsync(
				"SELECT * FROM WORKFLOW.FN_LIST_WORKERS(@P_HUB)",
				record => Task.FromResult(ReadWorker(record)),
				parameterConfigurator: parameters => parameters.AddWithValue("P_HUB", HubName),
				cancellationToken: cancellationToken).ConfigureAwait(false))
			{
				results.Add(worker);
			}

			return results;
		}
		catch (Exception ex) when (ex is PostgresException or NpgsqlException)
		{
			throw TranslateToWorkflowStoreException(ex);
		}
		finally
		{
			Metrics.RecordCommand(StoreMetrics.OPERATION_LIST_WORKERS, start);
		}
	}

	/// <summary>Reads one row of <c>FN_LIST_WORKERS</c>.</summary>
	/// <param name="record">The current row.</param>
	/// <returns>The worker.</returns>
	private static WorkflowWorkerInfo ReadWorker(IPostgreSqlRecord record)
		=> new()
		{
			WorkerId = record.GetFieldValue<string>(record.GetOrdinal("worker_id")),
			HeartbeatInterval = record.GetFieldValue<TimeSpan>(record.GetOrdinal("heartbeat_interval")),
			RegisteredAt = record.GetFieldValue<DateTime>(record.GetOrdinal("registered_at")),
			LastHeartbeatAt = record.GetFieldValue<DateTime>(record.GetOrdinal("last_heartbeat_at")),
			IsStale = record.GetFieldValue<bool>(record.GetOrdinal("is_stale")),
			Definitions = JsonSerializer.Deserialize(
				record.GetFieldValue<string>(record.GetOrdinal("definitions")),
				WorkflowJsonSerializerContext.Default.WorkflowDefinitionDescriptorArray) ?? [],
			Steps = JsonSerializer.Deserialize(
				record.GetFieldValue<string>(record.GetOrdinal("steps")),
				WorkflowJsonSerializerContext.Default.WorkflowStepDescriptorArray) ?? [],
		};

	/// <summary>Removes the workers, of every hub, that have been silent for longer than the configured retention.</summary>
	/// <param name="cancellationToken">The token to observe for cancellation.</param>
	/// <remarks>A failure is logged and does not stop the rest of the maintenance round.</remarks>
	private async Task PruneWorkersAsync(CancellationToken cancellationToken)
	{
		try
		{
			_ = await DataSource.ExecuteReaderFirstAsync(
				"CALL WORKFLOW.SP_PRUNE_WORKERS(@P_RETENTION, 0)",
				record => Task.FromResult(record.GetFieldValue<int>(0)),
				parameterConfigurator: parameters => parameters.AddWithValue("P_RETENTION", NpgsqlDbType.Interval, Options.WorkerRetention),
				cancellationToken: cancellationToken).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is PostgresException or NpgsqlException)
		{
			Logger.LogWorkflowStorePartitionMaintenanceFailed("workers", ex);
		}
	}
}
