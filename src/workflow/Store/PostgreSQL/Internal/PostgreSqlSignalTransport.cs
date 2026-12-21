// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Internal;

/// <summary>
/// Sends a batch of notifications with one statement, in a transaction of its own.
/// </summary>
/// <remarks>
/// <c>pg_notify</c> runs over the two arrays in the order of the signals: <c>WITH ORDINALITY</c> numbers them and
/// <c>ORDER BY</c> keeps that order, because PostgreSQL evaluates a volatile function of the select list after the sort.
/// PostgreSQL itself delivers a transaction's notifications in the order they were sent.
/// </remarks>
/// <param name="dataSource">The source of connections.</param>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated by PostgreSqlWorkflowStore, so it is not actually unused.")]
internal sealed class PostgreSqlSignalTransport(NpgsqlDataSource dataSource) : ISignalTransport
{
	private const string SQL = "SELECT pg_notify(s.channel, s.payload) FROM unnest(@P_CHANNELS, @P_PAYLOADS) WITH ORDINALITY AS s(channel, payload, ordinal) ORDER BY s.ordinal";

	/// <inheritdoc />
	public async Task SendAsync(IReadOnlyList<(string Channel, string Payload)> signals, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(signals);

		string[] channels = new string[signals.Count];
		string[] payloads = new string[signals.Count];
		for (int index = 0; index < signals.Count; index++)
		{
			(channels[index], payloads[index]) = signals[index];
		}

		NpgsqlCommand command = dataSource.CreateCommand(SQL);
		await using (command.ConfigureAwait(false))
		{
			command.Parameters.Add(new NpgsqlParameter("P_CHANNELS", NpgsqlDbType.Array | NpgsqlDbType.Text) { Value = channels });
			command.Parameters.Add(new NpgsqlParameter("P_PAYLOADS", NpgsqlDbType.Array | NpgsqlDbType.Text) { Value = payloads });
			_ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}
	}
}
