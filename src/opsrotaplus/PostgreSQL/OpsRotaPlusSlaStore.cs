// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Store;

/// <summary>Keeps the SLA targets of assignment groups in PostgreSQL.</summary>
/// <remarks>The unique index keeps one active target per group and severity, also between concurrent writers.</remarks>
internal sealed class OpsRotaPlusSlaStore : IOpsRotaPlusSlaStore
{
	private const string ACTIVE_TARGET_INDEX = "idx_sla_targets_group_severity";

	private const string SELECT_TARGET = """
		SELECT id, assignment_group_id, severity, resolve_minutes, warn_percent, is_active, created_at, updated_at
		FROM opsrotaplus.sla_targets
		""";

	private readonly ILogger<OpsRotaPlusSlaStore>? _logger;

	/// <summary>Initializes a new instance of the <see cref="OpsRotaPlusSlaStore"/> class.</summary>
	/// <param name="dataSource">The data source of the database that holds the <c>opsrotaplus</c> schema.</param>
	/// <param name="logger">Receives the failures of the store, or <see langword="null"/>.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="dataSource"/> is <see langword="null"/>.</exception>
	public OpsRotaPlusSlaStore(NpgsqlDataSource dataSource, ILogger<OpsRotaPlusSlaStore>? logger = null)
	{
		ArgumentNullException.ThrowIfNull(dataSource);

		DataSource = dataSource;
		_logger = logger;
	}

	/// <summary>Gets the data source of the database that holds the <c>opsrotaplus</c> schema.</summary>
	/// <value>The data source; the caller owns it.</value>
	internal NpgsqlDataSource DataSource { get; }

	/// <inheritdoc/>
	public Task<IReadOnlyList<SlaTarget>> ListAsync(Guid? assignmentGroupId = null, CancellationToken cancellationToken = default)
		=> QueryAsync(
			$"""
			{SELECT_TARGET}
			WHERE @group_id IS NULL OR assignment_group_id = @group_id
			ORDER BY assignment_group_id, array_position(ARRAY['low', 'medium', 'high', 'critical'], severity), id
			""",
			parameters => parameters.AddWithValue("@group_id", NpgsqlDbType.Uuid, assignmentGroupId is Guid groupId ? groupId : DBNull.Value),
			"Failed to list SLA targets",
			cancellationToken);

	/// <inheritdoc/>
	public async Task<SlaTarget?> GetAsync(Guid id, CancellationToken cancellationToken = default)
	{
		IReadOnlyList<SlaTarget> targets = await QueryAsync(
			$"{SELECT_TARGET} WHERE id = @id",
			parameters => parameters.AddWithValue("@id", id),
			"Failed to read an SLA target",
			cancellationToken).ConfigureAwait(false);

		return targets.Count == 0 ? null : targets[0];
	}

	/// <inheritdoc/>
	public async Task<SlaTarget?> FindActiveAsync(Guid assignmentGroupId, AlertSeverity severity, CancellationToken cancellationToken = default)
	{
		string label = OpsRotaPlusAlertStore.ToLabel(severity);
		IReadOnlyList<SlaTarget> targets = await QueryAsync(
			$"{SELECT_TARGET} WHERE assignment_group_id = @group_id AND severity = @severity AND is_active",
			parameters =>
			{
				parameters.AddWithValue("@group_id", assignmentGroupId);
				parameters.AddWithValue("@severity", label);
			},
			"Failed to find the active SLA target",
			cancellationToken).ConfigureAwait(false);

		return targets.Count == 0 ? null : targets[0];
	}

	/// <inheritdoc/>
	public Task<Guid> CreateAsync(SlaTargetCreateRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		ThrowIfOutOfRange(request.ResolveMinutes, request.WarnPercent, nameof(request));
		string severity = OpsRotaPlusAlertStore.ToLabel(request.Severity);

		return ExecuteAsync(
			"""
			INSERT INTO opsrotaplus.sla_targets (assignment_group_id, severity, resolve_minutes, warn_percent, is_active)
			VALUES (@group_id, @severity, @resolve_minutes, @warn_percent, @is_active)
			RETURNING id
			""",
			parameters =>
			{
				parameters.AddWithValue("@group_id", request.AssignmentGroupId);
				parameters.AddWithValue("@severity", severity);
				parameters.AddWithValue("@resolve_minutes", request.ResolveMinutes);
				parameters.AddWithValue("@warn_percent", NpgsqlDbType.Integer, request.WarnPercent is int percent ? percent : DBNull.Value);
				parameters.AddWithValue("@is_active", request.IsActive);
			},
			async command => await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is Guid id
				? id
				: throw new DataException("The new SLA target has no identifier."),
			"Failed to create an SLA target",
			cancellationToken);
	}

	/// <inheritdoc/>
	public Task<bool> UpdateAsync(SlaTargetUpdateRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		if (request.WarnPercent is not null && request.ClearWarnPercent)
		{
			throw new ArgumentException($"{nameof(request.WarnPercent)} has a value and its clear flag is set; give one of the two.", nameof(request));
		}

		ThrowIfOutOfRange(request.ResolveMinutes, request.WarnPercent, nameof(request));

		return ExecuteAsync(
			"""
			UPDATE opsrotaplus.sla_targets
			SET resolve_minutes = COALESCE(@resolve_minutes, resolve_minutes),
				warn_percent = CASE WHEN @clear_warn_percent THEN NULL ELSE COALESCE(@warn_percent, warn_percent) END,
				is_active = COALESCE(@is_active, is_active)
			WHERE id = @id
			""",
			parameters =>
			{
				parameters.AddWithValue("@id", request.Id);
				parameters.AddWithValue("@resolve_minutes", NpgsqlDbType.Integer, request.ResolveMinutes is int minutes ? minutes : DBNull.Value);
				parameters.AddWithValue("@clear_warn_percent", request.ClearWarnPercent);
				parameters.AddWithValue("@warn_percent", NpgsqlDbType.Integer, request.WarnPercent is int percent ? percent : DBNull.Value);
				parameters.AddWithValue("@is_active", NpgsqlDbType.Boolean, request.IsActive is bool active ? active : DBNull.Value);
			},
			async command => await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) > 0,
			"Failed to update an SLA target",
			cancellationToken);
	}

	/// <inheritdoc/>
	public Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
		=> ExecuteAsync(
			"DELETE FROM opsrotaplus.sla_targets WHERE id = @id",
			parameters => parameters.AddWithValue("@id", id),
			async command => await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) > 0,
			"Failed to delete an SLA target",
			cancellationToken);

	// The bounds of the check constraints in 00002-alerts.pgsql.
	private static void ThrowIfOutOfRange(int? resolveMinutes, int? warnPercent, string paramName)
	{
		if (resolveMinutes <= 0)
		{
			throw new ArgumentOutOfRangeException(paramName, resolveMinutes, "The minutes to resolve must be above zero.");
		}

		if (warnPercent is < 1 or > 99)
		{
			throw new ArgumentOutOfRangeException(paramName, warnPercent, "The warning point must be 1 to 99 percent.");
		}
	}

	private Task<IReadOnlyList<SlaTarget>> QueryAsync(string sql, Action<NpgsqlParameterCollection> bind, string failureMessage, CancellationToken cancellationToken)
		=> ExecuteAsync<IReadOnlyList<SlaTarget>>(
			sql,
			bind,
			async command =>
			{
				List<SlaTarget> targets = [];
				NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
				await using (reader.ConfigureAwait(false))
				{
					while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
					{
						targets.Add(new SlaTarget
						{
							Id = reader.GetGuid(0),
							AssignmentGroupId = reader.GetGuid(1),
							Severity = OpsRotaPlusAlertStore.ParseSeverity(reader.GetString(2)),
							ResolveMinutes = reader.GetInt32(3),
							WarnPercent = await reader.IsDBNullAsync(4, cancellationToken).ConfigureAwait(false) ? null : reader.GetInt32(4),
							IsActive = reader.GetBoolean(5),
							CreatedAt = reader.GetDateTime(6),
							UpdatedAt = reader.GetDateTime(7)
						});
					}
				}

				return targets;
			},
			failureMessage,
			cancellationToken);

	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
		Justification = "Every caller passes a literal statement of this class; values travel as parameters.")]
	private async Task<TResult> ExecuteAsync<TResult>(
		string sql,
		Action<NpgsqlParameterCollection> bind,
		Func<NpgsqlCommand, Task<TResult>> run,
		string failureMessage,
		CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();

		NpgsqlCommand command = DataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			bind(command.Parameters);
			try
			{
				return await run(command).ConfigureAwait(false);
			}
			catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation && ex.ConstraintName == ACTIVE_TARGET_INDEX)
			{
				throw new InvalidOperationException("The group already has an active SLA target for the severity.", ex);
			}
			catch (Exception ex)
			{
				_logger?.LogException(failureMessage, ex);
				throw;
			}
		}
	}
}
