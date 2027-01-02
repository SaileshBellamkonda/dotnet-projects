// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Limits;

namespace GoldBull.Workflow.Store;

/// <summary>
/// This provider's <see cref="IWorkflowLimitStore"/> surface: step limits, fairness and the admission of waiting steps.
/// </summary>
internal sealed partial class PostgreSqlWorkflowStore : IWorkflowLimitStore
{
	/// <inheritdoc />
	bool IWorkflowMessageTransport.SupportsStepLimits => true;

	/// <inheritdoc />
	Task<bool> IWorkflowLimitStore.SetLimitAsync(WorkflowLimitDefinition definition, bool onlyIfAbsent, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(definition);
		definition.Validate();

		const string sql = "CALL WORKFLOW.SP_SET_LIMIT(@P_HUB, @P_NAME, @P_MAX_CONCURRENT, @P_RATE_PERMITS, @P_RATE_PERIOD, @P_BURST, @P_ONLY_IF_ABSENT, NULL)";

		return CallForFlagAsync(StoreMetrics.OPERATION_SET_LIMIT, sql, parameters =>
		{
			parameters.AddWithValue("P_NAME", definition.Name);
			parameters.AddWithValue("P_MAX_CONCURRENT", NpgsqlDbType.Integer, (object?)definition.MaxConcurrent ?? DBNull.Value);
			parameters.AddWithValue("P_RATE_PERMITS", NpgsqlDbType.Integer, (object?)definition.RatePermits ?? DBNull.Value);
			parameters.AddWithValue("P_RATE_PERIOD", NpgsqlDbType.Interval, (object?)definition.RatePeriod ?? DBNull.Value);
			parameters.AddWithValue("P_BURST", definition.Burst);
			parameters.AddWithValue("P_ONLY_IF_ABSENT", onlyIfAbsent);
		}, cancellationToken);
	}

	/// <inheritdoc />
	Task<bool> IWorkflowLimitStore.DeleteLimitAsync(string name, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		return CallForFlagAsync(StoreMetrics.OPERATION_DELETE_LIMIT, "CALL WORKFLOW.SP_DELETE_LIMIT(@P_HUB, @P_NAME, NULL)",
			parameters => parameters.AddWithValue("P_NAME", name), cancellationToken);
	}

	/// <inheritdoc />
	Task<IReadOnlyList<WorkflowLimitDefinition>> IWorkflowLimitStore.ListLimitsAsync(CancellationToken cancellationToken)
		=> ReadRowsAsync(StoreMetrics.OPERATION_LIST_LIMITS, "SELECT * FROM WORKFLOW.FN_LIST_LIMITS(@P_HUB)", static record => new WorkflowLimitDefinition
		{
			Name = record.GetFieldValue<string>(record.GetOrdinal("name")),
			MaxConcurrent = ReadOptionalValue<int>(record, "max_concurrent"),
			RatePermits = ReadOptionalValue<int>(record, "rate_permits"),
			RatePeriod = ReadOptionalValue<TimeSpan>(record, "rate_period"),
			Burst = record.GetFieldValue<int>(record.GetOrdinal("burst")),
		}, configure: null, cancellationToken);

	/// <inheritdoc />
	Task<IReadOnlyList<WorkflowLimitUsage>> IWorkflowLimitStore.GetLimitUsageAsync(string? name, CancellationToken cancellationToken)
		=> ReadRowsAsync(StoreMetrics.OPERATION_GET_LIMIT_USAGE, "SELECT * FROM WORKFLOW.FN_GET_LIMIT_USAGE(@P_HUB, @P_NAME)", static record => new WorkflowLimitUsage
		{
			Name = record.GetFieldValue<string>(record.GetOrdinal("name")),
			Key = ReadOptionalText(record, "limit_key"),
			IsDefined = record.GetFieldValue<bool>(record.GetOrdinal("is_defined")),
			Running = record.GetFieldValue<int>(record.GetOrdinal("running")),
			Waiting = record.GetFieldValue<int>(record.GetOrdinal("waiting")),
			OldestWaitingAt = ReadOptionalValue<DateTime>(record, "oldest_waiting_at"),
		}, parameters => parameters.AddWithValue("P_NAME", NpgsqlDbType.Text, (object?)name ?? DBNull.Value), cancellationToken);

	/// <inheritdoc />
	async Task<WorkflowFairnessSettings> IWorkflowLimitStore.GetFairnessSettingsAsync(CancellationToken cancellationToken)
	{
		IReadOnlyList<WorkflowFairnessSettings> stored = await ReadRowsAsync(
			StoreMetrics.OPERATION_GET_FAIRNESS_SETTINGS,
			"SELECT * FROM WORKFLOW.FN_GET_FAIRNESS_SETTINGS(@P_HUB)",
			static record => new WorkflowFairnessSettings
			{
				Enabled = record.GetFieldValue<bool>(record.GetOrdinal("is_enabled")),
				DefaultWeight = record.GetFieldValue<int>(record.GetOrdinal("default_weight")),
				DefaultMaxRunning = ReadOptionalValue<int>(record, "default_max_running"),
			},
			configure: null,
			cancellationToken).ConfigureAwait(false);

		return stored.Count == 0 ? new WorkflowFairnessSettings() : stored[0];
	}

	/// <inheritdoc />
	Task<bool> IWorkflowLimitStore.SetFairnessSettingsAsync(WorkflowFairnessSettings settings, bool onlyIfAbsent, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(settings);
		settings.Validate();

		const string sql = "CALL WORKFLOW.SP_SET_FAIRNESS_SETTINGS(@P_HUB, @P_ENABLED, @P_DEFAULT_WEIGHT, @P_DEFAULT_MAX_RUNNING, @P_ONLY_IF_ABSENT, NULL)";

		return CallForFlagAsync(StoreMetrics.OPERATION_SET_FAIRNESS_SETTINGS, sql, parameters =>
		{
			parameters.AddWithValue("P_ENABLED", settings.Enabled);
			parameters.AddWithValue("P_DEFAULT_WEIGHT", settings.DefaultWeight);
			parameters.AddWithValue("P_DEFAULT_MAX_RUNNING", NpgsqlDbType.Integer, (object?)settings.DefaultMaxRunning ?? DBNull.Value);
			parameters.AddWithValue("P_ONLY_IF_ABSENT", onlyIfAbsent);
		}, cancellationToken);
	}

	/// <inheritdoc />
	async Task<WorkflowFairnessKey?> IWorkflowLimitStore.GetFairnessKeyAsync(string key, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(key);

		IReadOnlyList<WorkflowFairnessKey> configured = await ReadRowsAsync(
			StoreMetrics.OPERATION_GET_FAIRNESS_KEY,
			"SELECT * FROM WORKFLOW.FN_GET_FAIRNESS_KEY(@P_HUB, @P_FAIRNESS_KEY)",
			static record => new WorkflowFairnessKey
			{
				Key = record.GetFieldValue<string>(record.GetOrdinal("fairness_key")),
				Weight = ReadOptionalValue<int>(record, "weight"),
				MaxRunning = ReadOptionalValue<int>(record, "max_running"),
			},
			parameters => parameters.AddWithValue("P_FAIRNESS_KEY", key),
			cancellationToken).ConfigureAwait(false);

		return configured.Count == 0 ? null : configured[0];
	}

	/// <inheritdoc />
	Task<bool> IWorkflowLimitStore.SetFairnessKeyAsync(WorkflowFairnessKey configuration, bool onlyIfAbsent, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(configuration);
		configuration.Validate();

		const string sql = "CALL WORKFLOW.SP_SET_FAIRNESS_KEY(@P_HUB, @P_FAIRNESS_KEY, @P_WEIGHT, @P_MAX_RUNNING, @P_ONLY_IF_ABSENT, NULL)";

		return CallForFlagAsync(StoreMetrics.OPERATION_SET_FAIRNESS_KEY, sql, parameters =>
		{
			parameters.AddWithValue("P_FAIRNESS_KEY", configuration.Key);
			parameters.AddWithValue("P_WEIGHT", NpgsqlDbType.Integer, (object?)configuration.Weight ?? DBNull.Value);
			parameters.AddWithValue("P_MAX_RUNNING", NpgsqlDbType.Integer, (object?)configuration.MaxRunning ?? DBNull.Value);
			parameters.AddWithValue("P_ONLY_IF_ABSENT", onlyIfAbsent);
		}, cancellationToken);
	}

	/// <inheritdoc />
	Task<bool> IWorkflowLimitStore.DeleteFairnessKeyAsync(string key, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(key);

		return CallForFlagAsync(StoreMetrics.OPERATION_DELETE_FAIRNESS_KEY, "CALL WORKFLOW.SP_DELETE_FAIRNESS_KEY(@P_HUB, @P_FAIRNESS_KEY, NULL)",
			parameters => parameters.AddWithValue("P_FAIRNESS_KEY", key), cancellationToken);
	}

	/// <inheritdoc />
	Task<IReadOnlyList<WorkflowFairnessUsage>> IWorkflowLimitStore.GetFairnessUsageAsync(CancellationToken cancellationToken)
		=> ReadRowsAsync(StoreMetrics.OPERATION_GET_FAIRNESS_USAGE, "SELECT * FROM WORKFLOW.FN_GET_FAIRNESS_USAGE(@P_HUB)", static record => new WorkflowFairnessUsage
		{
			Key = record.GetFieldValue<string>(record.GetOrdinal("fairness_key")),
			Weight = record.GetFieldValue<int>(record.GetOrdinal("weight")),
			MaxRunning = ReadOptionalValue<int>(record, "max_running"),
			Running = record.GetFieldValue<int>(record.GetOrdinal("running")),
			Waiting = record.GetFieldValue<int>(record.GetOrdinal("waiting")),
			OldestWaitingAt = ReadOptionalValue<DateTime>(record, "oldest_waiting_at"),
		}, configure: null, cancellationToken);

	/// <inheritdoc />
	async Task<int> IWorkflowLimitStore.AdmitWaitingStepsAsync(CancellationToken cancellationToken)
	{
		try
		{
			return await Metrics.RecordCommandAsync(StoreMetrics.OPERATION_ADMIT_WAITING_STEPS, () => DataSource.ExecuteReaderFirstAsync(
				"CALL WORKFLOW.SP_ADMIT_WAITING_STEPS(@P_HUB, 0)",
				static record => Task.FromResult(record.GetFieldValue<int>(0)),
				parameterConfigurator: parameters => parameters.AddWithValue("P_HUB", HubName),
				cancellationToken: cancellationToken)).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is PostgresException or NpgsqlException)
		{
			throw TranslateToWorkflowStoreException(ex);
		}
	}

	/// <summary>Removes the key rows, of every hub, that no step has needed for a day.</summary>
	/// <param name="cancellationToken">The token to observe for cancellation.</param>
	/// <remarks>A failure is logged and does not stop the rest of the maintenance round.</remarks>
	private async Task RemoveUnusedLimitKeysAsync(CancellationToken cancellationToken)
	{
		try
		{
			_ = await DataSource.ExecuteReaderFirstAsync(
				"CALL WORKFLOW.SP_REMOVE_UNUSED_LIMIT_KEYS()",
				static record => Task.FromResult(record.GetFieldValue<int>(0)),
				cancellationToken: cancellationToken).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is PostgresException or NpgsqlException)
		{
			Logger.LogWorkflowStorePartitionMaintenanceFailed("limit-keys", ex);
		}
	}

	/// <summary>Calls a routine that changes limits or fairness and returns whether it wrote.</summary>
	/// <param name="operation">The <see cref="StoreMetrics"/> operation to time.</param>
	/// <param name="sql">The call, whose only column is the outcome.</param>
	/// <param name="configure">Adds the parameters other than the hub.</param>
	/// <param name="cancellationToken">A token to observe while calling.</param>
	/// <returns>A task that returns what the routine reported.</returns>
	private async Task<bool> CallForFlagAsync(string operation, string sql, Action<NpgsqlParameterCollection> configure, CancellationToken cancellationToken)
	{
		try
		{
			return await Metrics.RecordCommandAsync(operation, () => DataSource.ExecuteReaderFirstAsync(
				sql,
				static record => Task.FromResult(record.GetFieldValue<bool>(0)),
				parameterConfigurator: parameters =>
				{
					parameters.AddWithValue("P_HUB", HubName);
					configure(parameters);
				},
				cancellationToken: cancellationToken)).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is PostgresException or NpgsqlException)
		{
			throw TranslateToWorkflowStoreException(ex);
		}
	}

	/// <summary>Reads every row of a function of the limits of the hub.</summary>
	/// <typeparam name="TRow">What a row reads as.</typeparam>
	/// <param name="operation">The <see cref="StoreMetrics"/> operation to time.</param>
	/// <param name="sql">The query.</param>
	/// <param name="read">Reads one row.</param>
	/// <param name="configure">Adds the parameters other than the hub, or <see langword="null"/> when there are none.</param>
	/// <param name="cancellationToken">A token to observe while reading.</param>
	/// <returns>A task that returns the rows in the order the function gave them.</returns>
	private async Task<IReadOnlyList<TRow>> ReadRowsAsync<TRow>(
		string operation,
		string sql,
		Func<IPostgreSqlRecord, TRow> read,
		Action<NpgsqlParameterCollection>? configure,
		CancellationToken cancellationToken)
		where TRow : notnull
	{
		long start = Stopwatch.GetTimestamp();
		try
		{
			List<TRow> rows = [];
			await foreach (TRow row in DataSource.ExecuteReaderStreamAsync(sql, record => Task.FromResult(read(record)), parameterConfigurator: parameters =>
			{
				parameters.AddWithValue("P_HUB", HubName);
				configure?.Invoke(parameters);
			}, cancellationToken: cancellationToken).ConfigureAwait(false))
			{
				rows.Add(row);
			}

			return rows;
		}
		catch (Exception ex) when (ex is PostgresException or NpgsqlException)
		{
			throw TranslateToWorkflowStoreException(ex);
		}
		finally
		{
			Metrics.RecordCommand(operation, start);
		}
	}
}
