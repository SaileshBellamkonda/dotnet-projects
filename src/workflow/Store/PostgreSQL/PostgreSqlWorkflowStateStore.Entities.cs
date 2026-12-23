// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// This provider's <see cref="IWorkflowEntityStore"/> surface: the durable-entity read half.
/// </summary>
/// <remarks>
/// A durable entity is an ordinary workflow instance addressed <c>@name@key</c>, so none of this reads a
/// dedicated table. Existence, lock state and backlog are answered from fields the entity publishes into its
/// custom status, and the entity's state is the current execution's input — the value the perpetual
/// continue-as-new rotation carries forward.
/// <para>
/// <strong>Every predicate is evaluated in SQL, not here.</strong> Existence in particular: the routines return no
/// row for an entity that does not exist rather than a row this class then has to learn to discard, which is what
/// removes the empty-page retry loop a client-side existence test would need on the query path.
/// </para>
/// <para>
/// A separate facet from <see cref="IWorkflowStateStore"/>, and deliberately not on <see cref="IWorkflowStore"/> —
/// a provider with no entity support should not have to implement three methods that throw to say so.
/// </para>
/// </remarks>
internal partial class PostgreSqlWorkflowStateStore : IWorkflowEntityStore
{
	/// <inheritdoc />
	async Task<WorkflowEntityMetadata?> IWorkflowEntityStore.GetEntityAsync(string instanceId, bool includeState, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);

		const string sql = "SELECT * FROM WORKFLOW.FN_GET_ENTITY(@P_HUB, @P_INSTANCE_ID, @P_INCLUDE_STATE)";

		try
		{
			return await DataSource.ExecuteReaderFirstAsync(sql, ReadEntityMetadataAsync, parameterConfigurator: parameters =>
			{
				parameters.AddWithValue("P_HUB", HubName);
				parameters.AddWithValue("P_INSTANCE_ID", instanceId);
				parameters.AddWithValue("P_INCLUDE_STATE", includeState);
			}, cancellationToken: cancellationToken).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is PostgresException or NpgsqlException)
		{
			throw TranslateToWorkflowStoreException(ex);
		}
	}

	/// <inheritdoc />
	/// <remarks>
	/// Keyset-paginated on the instance id alone. That needs no tie-breaker, unlike the workflow query's
	/// <c>(created-at, instance-id)</c> cursor, because the instances primary key already makes the id unique
	/// within a hub.
	/// </remarks>
	async Task<WorkflowEntityQueryResult> IWorkflowEntityStore.QueryEntitiesAsync(WorkflowEntityQuery query, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(query);

		string? continuationInstanceId = DecodeEntityContinuationToken(query.ContinuationToken);
		int pageSize = Math.Min(query.PageSize > 0 ? query.PageSize : 100, Options.MaxPageSize);

		const string sql = """
			SELECT * FROM WORKFLOW.FN_QUERY_ENTITIES(
				@P_HUB, @P_INSTANCE_ID_PREFIX, @P_INCLUDE_STATE, @P_PAGE_SIZE, @P_CONTINUATION_INSTANCE_ID, @P_LOCKED_ONLY, @P_NAME_PATTERNS)
			""";

		try
		{
			List<WorkflowEntityMetadata> results = [];
			await foreach (WorkflowEntityMetadata entity in DataSource.ExecuteReaderStreamAsync(sql, ReadEntityMetadataAsync, parameterConfigurator: parameters =>
			{
				parameters.AddWithValue("P_HUB", HubName);
				parameters.AddWithValue("P_INSTANCE_ID_PREFIX", (object?)query.InstanceIdStartsWith ?? DBNull.Value);
				parameters.AddWithValue("P_INCLUDE_STATE", query.IncludeState);
				parameters.AddWithValue("P_PAGE_SIZE", pageSize);
				parameters.AddWithValue("P_CONTINUATION_INSTANCE_ID", (object?)continuationInstanceId ?? DBNull.Value);
				parameters.AddWithValue("P_LOCKED_ONLY", (object?)query.LockedOnly ?? DBNull.Value);
				parameters.Add(NamePatternsParameter("P_NAME_PATTERNS", query.AllowedNamePatterns));
			}, cancellationToken: cancellationToken).ConfigureAwait(false))
			{
				results.Add(entity);
			}

			// A full page is not proof there is another one, only that exhaustion has not been proven — the same
			// meaning a non-null continuation token carries on the workflow query.
			string? nextToken = results.Count == pageSize
				? EncodeEntityContinuationToken(results[^1].InstanceId)
				: null;

			return new WorkflowEntityQueryResult { Entities = results, ContinuationToken = nextToken };
		}
		catch (Exception ex) when (ex is PostgresException or NpgsqlException)
		{
			throw TranslateToWorkflowStoreException(ex);
		}
	}

	/// <inheritdoc />
	/// <remarks><c>FN_LIST_ENTITY_BACKLOG</c> is a peek — no <c>FOR UPDATE</c>, nothing consumed.</remarks>
	async Task<IReadOnlyList<EntityBacklogMessageEnvelope>> IWorkflowEntityStore.ListEntityBacklogAsync(string instanceId, int limit, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);

		const string sql = "SELECT * FROM WORKFLOW.FN_LIST_ENTITY_BACKLOG(@P_HUB, @P_TARGET_INSTANCE_ID, @P_LIMIT)";

		try
		{
			List<EntityBacklogMessageEnvelope> results = [];
			await foreach (EntityBacklogMessageEnvelope message in DataSource.ExecuteReaderStreamAsync(sql, ReadBacklogMessageAsync, parameterConfigurator: parameters =>
			{
				parameters.AddWithValue("P_HUB", HubName);
				parameters.AddWithValue("P_TARGET_INSTANCE_ID", instanceId);
				parameters.AddWithValue("P_LIMIT", Math.Clamp(limit, 1, Options.MaxPageSize));
			}, cancellationToken: cancellationToken).ConfigureAwait(false))
			{
				results.Add(message);
			}

			return results;
		}
		catch (Exception ex) when (ex is PostgresException or NpgsqlException)
		{
			throw TranslateToWorkflowStoreException(ex);
		}
	}

	/// <inheritdoc />
	/// <remarks>
	/// Both predicates run in one query and the routine labels each row, so a caller that asked for only one kind still
	/// pays for one. The routine answers a page at a time; the pages are read until a short one.
	/// </remarks>
	async Task<EntityCleanupResult> IWorkflowEntityStore.ListEntitiesForCleanupAsync(EntityCleanupRequest request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);

		const string sql = """
			SELECT * FROM WORKFLOW.FN_LIST_ENTITIES_FOR_CLEANUP(
				@P_HUB, @P_RELEASE_ORPHANED_LOCKS, @P_REMOVE_EMPTY_ENTITIES, @P_EMPTY_IDLE_WINDOW, @P_LIMIT, @P_AFTER_INSTANCE_ID, @P_NAME_PATTERNS)
			""";

		try
		{
			List<string> orphanedLocks = [];
			List<string> emptyEntities = [];

			string? after = null;
			int read;

			do
			{
				read = 0;

				await foreach ((string instanceId, string category) in DataSource.ExecuteReaderStreamAsync(sql, ReadCleanupCandidateAsync, parameterConfigurator: parameters =>
				{
					parameters.AddWithValue("P_HUB", HubName);
					parameters.AddWithValue("P_RELEASE_ORPHANED_LOCKS", request.ReleaseOrphanedLocks);
					parameters.AddWithValue("P_REMOVE_EMPTY_ENTITIES", request.RemoveEmptyEntities);
					parameters.AddWithValue("P_EMPTY_IDLE_WINDOW", (object?)request.EmptyEntityIdleWindow ?? DBNull.Value);
					parameters.AddWithValue("P_LIMIT", PostgreSqlWorkflowStoreOptions.MAX_ROUTINE_PAGE_SIZE);
					parameters.AddWithValue("P_AFTER_INSTANCE_ID", NpgsqlDbType.Text, (object?)after ?? DBNull.Value);
					parameters.Add(NamePatternsParameter("P_NAME_PATTERNS", request.AllowedNamePatterns));
				}, cancellationToken: cancellationToken).ConfigureAwait(false))
				{
					read++;
					after = instanceId;

					if (string.Equals(category, ORPHANED_LOCK_CATEGORY, StringComparison.Ordinal))
					{
						orphanedLocks.Add(instanceId);
					}
					else
					{
						emptyEntities.Add(instanceId);
					}
				}
			}
			while (read == PostgreSqlWorkflowStoreOptions.MAX_ROUTINE_PAGE_SIZE);

			return new EntityCleanupResult
			{
				InstanceIdsWithOrphanedLocks = orphanedLocks,
				EmptyEntityInstanceIds = emptyEntities,
			};
		}
		catch (Exception ex) when (ex is PostgresException or NpgsqlException)
		{
			throw TranslateToWorkflowStoreException(ex);
		}
	}

	/// <inheritdoc />
	/// <remarks>
	/// The one write this facet exposes. <c>SP_APPLY_ENTITY_CLEANUP</c> re-derives candidates and deletes them
	/// in the same transaction, so a stale instance id list from an earlier <see cref="IWorkflowEntityStore.ListEntitiesForCleanupAsync"/>
	/// call is never trusted: <see cref="EntityCleanupApplyRequest.InstanceIds"/> only narrows the candidates. The
	/// procedure reads a <see langword="null"/> list as "every entity that qualifies", so one is refused here, before any
	/// connection is opened, and an empty list is sent as such, which deletes nothing.
	/// </remarks>
	async Task<EntityCleanupApplyResult> IWorkflowEntityStore.ApplyEntityCleanupAsync(EntityCleanupApplyRequest request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(request.InstanceIds);

		const string sql = "CALL WORKFLOW.SP_APPLY_ENTITY_CLEANUP(@P_HUB, @P_EMPTY_IDLE_WINDOW, @P_LIMIT, NULL, @P_INSTANCE_IDS, @P_NAME_PATTERNS)";

		try
		{
			string[] deletedInstanceIds = await DataSource.ExecuteReaderFirstAsync(sql, ReadDeletedInstanceIdsAsync, parameterConfigurator: parameters =>
			{
				parameters.AddWithValue("P_HUB", HubName);
				parameters.AddWithValue("P_EMPTY_IDLE_WINDOW", (object?)request.EmptyEntityIdleWindow ?? DBNull.Value);
				parameters.AddWithValue("P_LIMIT", (object?)request.Limit ?? DBNull.Value);
				parameters.AddWithValue("P_INSTANCE_IDS", request.InstanceIds.ToArray());
				parameters.Add(NamePatternsParameter("P_NAME_PATTERNS", request.AllowedNamePatterns));
			}, cancellationToken: cancellationToken).ConfigureAwait(false) ?? [];

			return new EntityCleanupApplyResult { DeletedInstanceIds = deletedInstanceIds };
		}
		catch (Exception ex) when (ex is PostgresException or NpgsqlException)
		{
			throw TranslateToWorkflowStoreException(ex);
		}
	}

	/// <summary>The category label <c>FN_LIST_ENTITIES_FOR_CLEANUP</c> puts on a row it reported for holding a lock.</summary>
	private const string ORPHANED_LOCK_CATEGORY = "orphaned_lock";

	/// <summary>Reads one row of <c>FN_GET_ENTITY</c>/<c>FN_QUERY_ENTITIES</c>.</summary>
	/// <param name="record">The current row.</param>
	/// <returns>The entity the row describes.</returns>
	/// <remarks><c>STATE</c> is SQL <c>NULL</c> both when the caller did not ask for it and when the entity has none — the ambiguity the metadata record documents.</remarks>
	private static async Task<WorkflowEntityMetadata> ReadEntityMetadataAsync(IPostgreSqlRecord record) => new()
	{
		InstanceId = record.GetFieldValue<string>(record.GetOrdinal("instance_id")),
		LastModifiedTime = record.GetFieldValue<DateTime>(record.GetOrdinal("last_updated_at")),
		State = await ReadNullableStringAsync(record, "state").ConfigureAwait(false),
		LockedBy = await ReadNullableStringAsync(record, "locked_by").ConfigureAwait(false),
		BacklogQueueSize = record.GetFieldValue<int>(record.GetOrdinal("backlog_queue_size")),
	};

	/// <summary>Reads one row of <c>FN_LIST_ENTITY_BACKLOG</c>.</summary>
	/// <param name="record">The current row.</param>
	/// <returns>The queued message the row describes.</returns>
	private static Task<EntityBacklogMessageEnvelope> ReadBacklogMessageAsync(IPostgreSqlRecord record) => Task.FromResult(new EntityBacklogMessageEnvelope
	{
		MessageId = record.GetFieldValue<Guid>(record.GetOrdinal("message_id")).ToString(),
		Payload = record.GetFieldValue<string>(record.GetOrdinal("payload")),
		AvailableAt = record.GetFieldValue<DateTimeOffset>(record.GetOrdinal("available_at")),
		CreatedAt = record.GetFieldValue<DateTimeOffset>(record.GetOrdinal("created_at")),
	});

	/// <summary>Reads one row of <c>FN_LIST_ENTITIES_FOR_CLEANUP</c>.</summary>
	/// <param name="record">The current row.</param>
	/// <returns>The candidate's instance id and which predicate reported it.</returns>
	private static Task<(string InstanceId, string Category)> ReadCleanupCandidateAsync(IPostgreSqlRecord record)
		=> Task.FromResult((
			record.GetFieldValue<string>(record.GetOrdinal("instance_id")),
			record.GetFieldValue<string>(record.GetOrdinal("category"))));

	/// <summary>Reads <c>SP_APPLY_ENTITY_CLEANUP</c>'s <c>P_DELETED_INSTANCE_IDS</c> output column.</summary>
	/// <param name="record">The single result row the <c>CALL</c> statement returns.</param>
	/// <returns>The deleted instance ids, or an empty array if nothing matched.</returns>
	private static Task<string[]> ReadDeletedInstanceIdsAsync(IPostgreSqlRecord record)
		=> Task.FromResult(record.IsDBNull(0) ? [] : record.GetFieldValue<string[]>(0));

	/// <summary>Encodes an entity keyset cursor as an opaque, base64url continuation token.</summary>
	/// <param name="instanceId">The last returned row's instance id.</param>
	/// <returns>The encoded token.</returns>
	/// <remarks>
	/// Provider-side, like the workflow query's: the SPI documents a continuation token's encoding as the
	/// provider's business, so putting the codec in the engine's model would publish something callers are told
	/// not to parse.
	/// </remarks>
	private static string EncodeEntityContinuationToken(string instanceId)
		=> Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(instanceId)).Replace('+', '-').Replace('/', '_').TrimEnd('=');

	/// <summary>Decodes a token produced by <see cref="EncodeEntityContinuationToken"/>.</summary>
	/// <param name="token">The token to decode, or <see langword="null"/> for the first page.</param>
	/// <returns>The cursor, or <see langword="null"/> when <paramref name="token"/> is <see langword="null"/> or empty.</returns>
	/// <exception cref="WorkflowStoreException">The token is not one this provider issued.</exception>
	/// <remarks>
	/// A token arrives from outside the process — a paging client, a URL, an operator retyping one — so a mangled
	/// value is an ordinary input error rather than a bug. It is reported as the SPI's own exception type instead
	/// of leaking a <see cref="FormatException"/>.
	/// <para>
	/// Only one failure mode here, unlike the workflow query's codec: this token is a bare instance id, so once
	/// base64 succeeds there is nothing left to misparse.
	/// </para>
	/// </remarks>
	private static string? DecodeEntityContinuationToken(string? token)
	{
		if (string.IsNullOrEmpty(token))
		{
			return null;
		}

		try
		{
			string base64 = token.Replace('-', '+').Replace('_', '/');
			base64 = base64.PadRight(base64.Length + ((4 - (base64.Length % 4)) % 4), '=');
			return System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(base64));
		}
		catch (FormatException exception)
		{
			throw new WorkflowStoreException("The entity continuation token is not valid.", exception);
		}
	}
}
