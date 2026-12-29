// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Internal;

/// <summary>Classifies what the driver and this schema's routines raise.</summary>
internal static class PostgreSqlExceptions
{
	/// <summary>SQLSTATE this schema's routines raise when a claim's lease has lapsed or been reassigned.</summary>
	private const string LEASE_LOST_SQL_STATE = "DT001";

	/// <summary>SQLSTATE this schema's routines raise when an instance already exists and may not be replaced.</summary>
	private const string INSTANCE_ALREADY_EXISTS_SQL_STATE = "DT002";

	/// <summary>SQLSTATE this schema's routines raise when the addressed hub does not exist.</summary>
	private const string HUB_NOT_FOUND_SQL_STATE = "DT003";

	/// <summary>SQLSTATE this schema's routines raise when a create request's dedupe statuses name a non-terminal status.</summary>
	private const string INVALID_DEDUPE_STATUS_SQL_STATE = "DT005";

	/// <summary>SQLSTATE this schema's routines raise when a schedule is created under an id the hub already has.</summary>
	private const string SCHEDULE_ALREADY_EXISTS_SQL_STATE = "DT006";

	/// <summary>SQLSTATE this schema's routines raise when a hub already holds as many schedules as it may.</summary>
	private const string SCHEDULE_LIMIT_SQL_STATE = "DT007";

	/// <summary>SQLSTATE this schema's routines raise when a schedule is at another revision than the caller named.</summary>
	private const string SCHEDULE_REVISION_CONFLICT_SQL_STATE = "DT008";

	/// <summary>SQLSTATE this schema's routines raise when a hub already holds a connector version.</summary>
	private const string CONNECTOR_ALREADY_EXISTS_SQL_STATE = "DT009";

	/// <summary>SQLSTATE this schema's routines raise when a hub has no room for a connector version.</summary>
	private const string CONNECTOR_LIMIT_SQL_STATE = "DT010";

	/// <summary>SQLSTATE this schema's routines raise when a connector version would move back in status.</summary>
	private const string CONNECTOR_STATUS_CONFLICT_SQL_STATE = "DT011";

	/// <summary>Translates a driver exception into the engine SPI's exception family.</summary>
	/// <param name="exception">The driver exception.</param>
	/// <returns>The translated exception.</returns>
	/// <remarks>
	/// Classifies by SQL state directly; the mapping table below is the only copy of the classification.
	/// <para>
	/// The <c>DT0*</c> states below are raised by this schema's own routines rather than by PostgreSQL; the rest
	/// are standard classes — serialization failure, deadlock, lock timeout, statement cancellation and
	/// out-of-resources are all retryable, while a missing table or denied privilege is a deployment problem no
	/// retry will fix.
	/// </para>
	/// </remarks>
	internal static WorkflowStoreException Translate(Exception exception)
	{
		ArgumentNullException.ThrowIfNull(exception);

		if (exception is not PostgresException postgres)
		{
			// A non-PostgresException NpgsqlException (connection failure, timeout, pool exhaustion) is always
			// transient from the caller's perspective — there is no SQLSTATE to branch on.
			return exception is NpgsqlException npgsql
				? new TransientWorkflowStoreException(npgsql.Message, providerErrorCode: null, npgsql)
				: new WorkflowStoreException(exception.Message, providerErrorCode: null, exception);
		}

		return postgres.SqlState switch
		{
			LEASE_LOST_SQL_STATE => new LeaseLostException(postgres.MessageText, postgres.SqlState, postgres),
			INSTANCE_ALREADY_EXISTS_SQL_STATE => new WorkflowInstanceAlreadyExistsException(postgres.MessageText, postgres.SqlState, postgres),
			HUB_NOT_FOUND_SQL_STATE => new HubNotFoundException(postgres.MessageText, postgres.SqlState, postgres),
			INVALID_DEDUPE_STATUS_SQL_STATE => new InvalidDedupeStatusException(postgres.MessageText, postgres.SqlState, postgres),
			SCHEDULE_ALREADY_EXISTS_SQL_STATE => new WorkflowScheduleAlreadyExistsException(postgres.MessageText, postgres.SqlState, postgres),
			SCHEDULE_LIMIT_SQL_STATE => new WorkflowScheduleLimitExceededException(postgres.MessageText, postgres.SqlState, postgres),
			SCHEDULE_REVISION_CONFLICT_SQL_STATE => new WorkflowScheduleRevisionConflictException(postgres.MessageText, postgres.SqlState, postgres),
			CONNECTOR_ALREADY_EXISTS_SQL_STATE => new WorkflowConnectorAlreadyExistsException(postgres.MessageText, postgres.SqlState, postgres),
			CONNECTOR_LIMIT_SQL_STATE => new WorkflowConnectorLimitExceededException(postgres.MessageText, postgres.SqlState, postgres),
			CONNECTOR_STATUS_CONFLICT_SQL_STATE => new WorkflowConnectorStatusConflictException(postgres.MessageText, postgres.SqlState, postgres),
			"40001" or "40P01" or "55P03" or "57014" or "53300" => new TransientWorkflowStoreException(postgres.MessageText, postgres.SqlState, postgres),
			"42501" or "3F000" or "42P01" => new WorkflowStoreConfigurationException(postgres.MessageText, postgres.SqlState, postgres),
			_ when postgres.SqlState.StartsWith("08", StringComparison.Ordinal)
				=> new TransientWorkflowStoreException(postgres.MessageText, postgres.SqlState, postgres),
			_ when postgres.SqlState.StartsWith("28", StringComparison.Ordinal)
				=> new WorkflowStoreConfigurationException(postgres.MessageText, postgres.SqlState, postgres),
			_ => new WorkflowStoreException(postgres.MessageText, postgres.SqlState, postgres),
		};
	}
}
