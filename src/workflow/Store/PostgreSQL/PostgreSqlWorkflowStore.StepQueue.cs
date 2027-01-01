// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>This provider's <see cref="IWorkflowStepQueueStore"/> surface, over <c>FN_GET_STEP_QUEUE</c>.</summary>
internal sealed partial class PostgreSqlWorkflowStore : IWorkflowStepQueueStore
{
	/// <inheritdoc />
	/// <exception cref="ArgumentException"><paramref name="instanceId"/> is <see langword="null"/>, empty, or white space.</exception>
	async Task<IReadOnlyList<WorkflowStepQueueEntry>?> IWorkflowStepQueueStore.GetStepQueueAsync(string instanceId, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);

		const string sql = "SELECT * FROM WORKFLOW.FN_GET_STEP_QUEUE(@P_HUB, @P_INSTANCE_ID)";

		long start = Stopwatch.GetTimestamp();
		try
		{
			List<WorkflowStepQueueEntry> results = [];
			await foreach (WorkflowStepQueueEntry entry in DataSource.ExecuteReaderStreamAsync(sql, ReadStepQueueEntryAsync, parameterConfigurator: parameters =>
			{
				parameters.AddWithValue("P_HUB", HubName);
				parameters.AddWithValue("P_INSTANCE_ID", instanceId);
			}, cancellationToken: cancellationToken).ConfigureAwait(false))
			{
				results.Add(entry);
			}

			return results;
		}
		catch (Exception ex) when (ex is PostgresException or NpgsqlException)
		{
			throw TranslateToWorkflowStoreException(ex);
		}
		finally
		{
			Metrics.RecordCommand(StoreMetrics.OPERATION_GET_STEP_QUEUE, start);
		}
	}

	/// <summary>Reads one row of <c>FN_GET_STEP_QUEUE</c>.</summary>
	/// <param name="record">The current row.</param>
	/// <returns>The queued step message.</returns>
	private static Task<WorkflowStepQueueEntry> ReadStepQueueEntryAsync(IPostgreSqlRecord record) =>
		Task.FromResult(new WorkflowStepQueueEntry
		{
			ExecutionId = record.GetFieldValue<string>(record.GetOrdinal("execution_id")),
			IsRunning = record.GetFieldValue<bool>(record.GetOrdinal("is_running")),
			Payload = record.GetFieldValue<string>(record.GetOrdinal("payload")),
			IsWaiting = record.GetFieldValue<bool>(record.GetOrdinal("is_waiting")),
			LimitName = ReadOptionalText(record, "limit_name"),
			FairnessKey = ReadOptionalText(record, "fairness_key"),
		});
}
