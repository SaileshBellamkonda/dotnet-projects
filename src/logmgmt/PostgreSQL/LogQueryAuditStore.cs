// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt;

/// <summary>PostgreSQL implementation of <see cref="ILogQueryAuditStore"/> over <c>logging.query_audit</c>.</summary>
/// <param name="dataSource">The database, whose <c>logging</c> schema is at version 2 or later.</param>
internal sealed class LogQueryAuditStore(NpgsqlDataSource dataSource) : ILogQueryAuditStore
{
	/// <inheritdoc/>
	public async Task RecordAsync(LogQueryAudit audit, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(audit);

		NpgsqlCommand command = dataSource.CreateCommand(
			"INSERT INTO LOGGING.QUERY_AUDIT (ACTOR, FILTER, ROW_COUNT) VALUES (@ACTOR, @FILTER, @ROW_COUNT)");
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("ACTOR", NpgsqlDbType.Text, audit.Actor);
			_ = command.Parameters.AddWithValue("FILTER", NpgsqlDbType.Jsonb, audit.Filter);
			_ = command.Parameters.AddWithValue("ROW_COUNT", NpgsqlDbType.Integer, audit.RowCount);
			_ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}
	}
}
