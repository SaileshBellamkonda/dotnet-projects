// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Store.Internal;

namespace GoldBull.Workflow.Store;

/// <summary>
/// This provider's <see cref="IWorkflowConnectorPublishingStore"/> surface, over <c>WORKFLOW.CONNECTOR_DEFINITIONS</c>.
/// </summary>
internal sealed partial class PostgreSqlWorkflowStore : IWorkflowConnectorPublishingStore
{
	// The routines that write a version return no row, so it is read in the same command, which is one transaction.
	private const string SELECT_CONNECTOR_SQL = "SELECT * FROM WORKFLOW.FN_GET_CONNECTOR(@P_HUB, @P_NAME, @P_VERSION, @P_KNOWN_SHA256)";

	/// <inheritdoc />
	/// <exception cref="ArgumentException"><paramref name="name"/> is <see langword="null"/>, empty, or white space.</exception>
	async Task<WorkflowConnectorVersion?> IWorkflowConnectorStore.GetConnectorAsync(string name, int version, string? knownSha256, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		// No version has such a name, and the server refuses some of them as text.
		if (!WorkflowConnectorLimits.IsValidName(name))
		{
			return null;
		}

		return await ReadOneConnectorAsync(StoreMetrics.OPERATION_GET_CONNECTOR, SELECT_CONNECTOR_SQL,
			parameters => AddConnectorParameters(parameters, name, version, knownSha256), cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc />
	async Task<IReadOnlyList<WorkflowConnectorVersion>> IWorkflowConnectorStore.ListConnectorsAsync(CancellationToken cancellationToken)
	{
		long start = Stopwatch.GetTimestamp();
		try
		{
			List<WorkflowConnectorVersion> results = [];
			await foreach (WorkflowConnectorVersion version in DataSource.ExecuteReaderStreamAsync(
				"SELECT * FROM WORKFLOW.FN_LIST_CONNECTORS(@P_HUB)",
				record => Task.FromResult(ReadConnector(record)),
				parameterConfigurator: parameters => parameters.AddWithValue("P_HUB", HubName),
				cancellationToken: cancellationToken).ConfigureAwait(false))
			{
				results.Add(version);
			}

			return results;
		}
		catch (Exception ex) when (ex is PostgresException or NpgsqlException)
		{
			throw TranslateToWorkflowStoreException(ex);
		}
		finally
		{
			Metrics.RecordCommand(StoreMetrics.OPERATION_LIST_CONNECTORS, start);
		}
	}

	/// <inheritdoc />
	/// <exception cref="ArgumentNullException"><paramref name="publication"/> is <see langword="null"/>.</exception>
	async Task<WorkflowConnectorVersion> IWorkflowConnectorPublishingStore.PublishConnectorAsync(WorkflowConnectorPublication publication, string? actor, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(publication);
		if (WorkflowConnectorLimits.Validate(publication) is { } problem)
		{
			throw new ArgumentException(problem, nameof(publication));
		}

		const string sql = $"""
			CALL WORKFLOW.SP_PUBLISH_CONNECTOR(@P_HUB, @P_NAME, @P_VERSION, @P_DOCUMENT, @P_STEP_COUNT, @P_SCHEMA_BYTES,
				@P_MAX_ACTIVE_STEPS, @P_MAX_ACTIVE_SCHEMA_BYTES, @P_ACTOR);
			{SELECT_CONNECTOR_SQL}
			""";

		// The caller holds the document, so it is not sent back.
		string sha256 = WorkflowConnectorVersion.ComputeSha256(publication.Document);

		WorkflowConnectorVersion? published = await ReadOneConnectorAsync(StoreMetrics.OPERATION_PUBLISH_CONNECTOR, sql, parameters =>
		{
			AddConnectorParameters(parameters, publication.Name, publication.Version, sha256);
			parameters.AddWithValue("P_DOCUMENT", publication.Document);
			parameters.AddWithValue("P_STEP_COUNT", publication.StepCount);
			parameters.AddWithValue("P_SCHEMA_BYTES", publication.SchemaBytes);
			parameters.AddWithValue("P_MAX_ACTIVE_STEPS", publication.MaxActiveSteps);
			parameters.AddWithValue("P_MAX_ACTIVE_SCHEMA_BYTES", publication.MaxActiveSchemaBytes);
			parameters.AddWithValue("P_ACTOR", NpgsqlDbType.Text, (object?)actor ?? DBNull.Value);
		}, cancellationToken).ConfigureAwait(false);

		return published ?? throw new WorkflowStoreException($"Version {publication.Version} of the connector '{publication.Name}' was not there after it was published.");
	}

	/// <inheritdoc />
	/// <exception cref="ArgumentException"><paramref name="name"/> is <see langword="null"/>, empty, or white space.</exception>
	async Task<WorkflowConnectorVersion?> IWorkflowConnectorPublishingStore.SetConnectorStatusAsync(string name, int version, WorkflowConnectorStatus status, string? actor, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		if (!Enum.IsDefined(status))
		{
			throw new ArgumentOutOfRangeException(nameof(status), status, "The status is not a connector status.");
		}

		if (!WorkflowConnectorLimits.IsValidName(name))
		{
			return null;
		}

		const string sql = $"""
			CALL WORKFLOW.SP_SET_CONNECTOR_STATUS(@P_HUB, @P_NAME, @P_VERSION, @P_STATUS, @P_ACTOR);
			{SELECT_CONNECTOR_SQL}
			""";

		WorkflowConnectorVersion? changed = await ReadOneConnectorAsync(StoreMetrics.OPERATION_SET_CONNECTOR_STATUS, sql, parameters =>
		{
			AddConnectorParameters(parameters, name, version, knownSha256: null);
			parameters.AddWithValue("P_STATUS", status.ToString());
			parameters.AddWithValue("P_ACTOR", NpgsqlDbType.Text, (object?)actor ?? DBNull.Value);
		}, cancellationToken).ConfigureAwait(false);

		return changed is null ? null : changed with { Document = null };
	}

	/// <summary>Adds the parameters of <c>FN_GET_CONNECTOR</c>, which the routines that write a version share in part.</summary>
	private void AddConnectorParameters(NpgsqlParameterCollection parameters, string name, int version, string? knownSha256)
	{
		parameters.AddWithValue("P_HUB", HubName);
		parameters.AddWithValue("P_NAME", name);
		parameters.AddWithValue("P_VERSION", version);
		parameters.AddWithValue("P_KNOWN_SHA256", NpgsqlDbType.Text, (object?)knownSha256 ?? DBNull.Value);
	}

	private async Task<WorkflowConnectorVersion?> ReadOneConnectorAsync(string operation, string sql, Action<NpgsqlParameterCollection> configure, CancellationToken cancellationToken)
	{
		try
		{
			return await Metrics.RecordCommandAsync(operation, () => DataSource.ExecuteReaderFirstAsync(
				sql, static record => Task.FromResult(ReadConnector(record)), parameterConfigurator: configure, cancellationToken: cancellationToken)).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is PostgresException or NpgsqlException)
		{
			throw TranslateToWorkflowStoreException(ex);
		}
	}

	/// <summary>Reads one row of <c>FN_GET_CONNECTOR</c> or <c>FN_LIST_CONNECTORS</c>.</summary>
	private static WorkflowConnectorVersion ReadConnector(IPostgreSqlRecord record) => new()
	{
		Name = record.GetFieldValue<string>(record.GetOrdinal("name")),
		Version = record.GetFieldValue<int>(record.GetOrdinal("version")),
		Status = Enum.Parse<WorkflowConnectorStatus>(record.GetFieldValue<string>(record.GetOrdinal("status"))),
		Sha256 = record.GetFieldValue<string>(record.GetOrdinal("document_sha256")),
		Document = ReadOptionalText(record, "document"),
		CreatedAt = record.GetFieldValue<DateTime>(record.GetOrdinal("created_at")),
		CreatedBy = ReadOptionalText(record, "created_by"),
		UpdatedAt = record.GetFieldValue<DateTime>(record.GetOrdinal("updated_at")),
		UpdatedBy = ReadOptionalText(record, "updated_by"),
	};
}
