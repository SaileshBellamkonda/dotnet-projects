// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Store.Internal;

namespace GoldBull.Workflow.Store;

internal sealed partial class PostgreSqlWorkflowStore
{
	#region Parameter builders

	/// <summary>
	/// Builds a <c>TEXT[]</c> parameter, always a real (possibly empty) array.
	/// </summary>
	/// <param name="name">The parameter name.</param>
	/// <param name="values">The values to send.</param>
	/// <returns>The configured parameter.</returns>
	private static NpgsqlParameter TextArrayParameter(string name, IEnumerable<string> values) =>
		new(name, NpgsqlDbType.Array | NpgsqlDbType.Text) { Value = values.ToArray() };

	/// <summary>
	/// Builds a <c>TEXT[]</c> parameter that is <c>NULL</c> when there is no list, as distinct from an empty one.
	/// </summary>
	/// <param name="name">The parameter name.</param>
	/// <param name="values">The values to send, or <see langword="null"/> for <c>NULL</c>.</param>
	/// <returns>The configured parameter.</returns>
	private static NpgsqlParameter OptionalTextArrayParameter(string name, IEnumerable<string>? values) =>
		new(name, NpgsqlDbType.Array | NpgsqlDbType.Text) { Value = (object?)values?.ToArray() ?? DBNull.Value };

	/// <summary>
	/// Builds a <c>VARCHAR[]</c> parameter of nullable strings, always a real (possibly empty) array — used for
	/// the parallel bootstrap-identity arrays, where <see langword="null"/> at a given position means "this
	/// message doesn't start a new instance."
	/// </summary>
	/// <param name="name">The parameter name.</param>
	/// <param name="values">The values to send; each element may itself be <see langword="null"/>.</param>
	/// <returns>The configured parameter.</returns>
	private static NpgsqlParameter NullableTextArrayParameter(string name, IEnumerable<string?> values) =>
		new(name, NpgsqlDbType.Array | NpgsqlDbType.Text) { Value = values.ToArray() };

	/// <summary>
	/// Builds a <c>BIGINT[]</c> parameter, always a real (possibly empty) array.
	/// </summary>
	/// <param name="name">The parameter name.</param>
	/// <param name="values">The values to send.</param>
	/// <returns>The configured parameter.</returns>
	private static NpgsqlParameter BigIntArrayParameter(string name, IEnumerable<long> values) =>
		new(name, NpgsqlDbType.Array | NpgsqlDbType.Bigint) { Value = values.ToArray() };

	/// <summary>
	/// Builds an <c>INTEGER[]</c> parameter, always a real (possibly empty) array.
	/// </summary>
	/// <param name="name">The parameter name.</param>
	/// <param name="values">The values to send.</param>
	/// <returns>The configured parameter.</returns>
	private static NpgsqlParameter IntegerArrayParameter(string name, IEnumerable<int> values) =>
		new(name, NpgsqlDbType.Array | NpgsqlDbType.Integer) { Value = values.ToArray() };

	/// <summary>
	/// Builds an <c>INTEGER[]</c> parameter of nullable integers, always a real (possibly empty) array — used for the
	/// parallel bootstrap-parent array, where <see langword="null"/> at a given position means "this message names no
	/// parent task."
	/// </summary>
	/// <param name="name">The parameter name.</param>
	/// <param name="values">The values to send; each element may itself be <see langword="null"/>.</param>
	/// <returns>The configured parameter.</returns>
	private static NpgsqlParameter NullableIntegerArrayParameter(string name, IEnumerable<int?> values) =>
		new(name, NpgsqlDbType.Array | NpgsqlDbType.Integer) { Value = values.ToArray() };

	/// <summary>
	/// Builds a <c>UUID[]</c> parameter, always a real (possibly empty) array.
	/// </summary>
	/// <param name="name">The parameter name.</param>
	/// <param name="values">The values to send.</param>
	/// <returns>The configured parameter.</returns>
	private static NpgsqlParameter UuidArrayParameter(string name, IEnumerable<Guid> values) =>
		new(name, NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = values.ToArray() };

	/// <summary>Gets the data source the <c>LISTEN</c> connections are opened from, saying once when it is the store's own.</summary>
	/// <returns>The listener data source.</returns>
	private NpgsqlDataSource GetListenerDataSource()
	{
		if (ListenerDataSource is { } listenerDataSource)
		{
			return listenerDataSource;
		}

		if (Interlocked.Exchange(ref _listenerFallbackLogged, 1) == 0)
		{
			Logger.LogWorkflowStoreListenerDataSourceMissing(HubName);
		}

		return DataSource;
	}

	/// <summary>
	/// Builds a <c>TIMESTAMPTZ[]</c> parameter of nullable timestamps, always a real (possibly empty) array, each value
	/// normalized to UTC.
	/// </summary>
	/// <param name="name">The parameter name.</param>
	/// <param name="values">The values to send; each element may itself be <see langword="null"/>.</param>
	/// <returns>The configured parameter.</returns>
	private static NpgsqlParameter TimestampArrayParameter(string name, IEnumerable<DateTime?> values) =>
		new(name, NpgsqlDbType.Array | NpgsqlDbType.TimestampTz) { Value = values.Select(value => AsUtc(value)).ToArray() };

	/// <summary>
	/// Builds a <c>BOOLEAN[]</c> parameter, always a real (possibly empty) array.
	/// </summary>
	/// <param name="name">The parameter name.</param>
	/// <param name="values">The values to send.</param>
	/// <returns>The configured parameter.</returns>
	private static NpgsqlParameter BooleanArrayParameter(string name, IEnumerable<bool> values) =>
		new(name, NpgsqlDbType.Array | NpgsqlDbType.Boolean) { Value = values.ToArray() };

	/// <summary>
	/// Computes the <c>LISTEN</c>/<c>NOTIFY</c> channel name for this store's hub and a work-item kind,
	/// mirroring <c>WORKFLOW.FN_NOTIFY_CHANNEL</c>.
	/// </summary>
	/// <param name="isEntity">Whether this is the entity channel.</param>
	/// <returns>The channel name.</returns>
	[SuppressMessage("Security", "CA5351:Do not use broken cryptographic algorithms",
		Justification = "MD5 is used only to derive a deterministic, collision-resistant channel name — never for a security purpose — and must exactly match WORKFLOW.FN_NOTIFY_CHANNEL's own MD5(...) computation, which this mirrors.")]
	[SuppressMessage("Globalization", "CA1308:Normalize strings to uppercase",
		Justification = "Lowercase is required here: PostgreSQL's MD5() built-in always returns lowercase hex, and this must byte-for-byte match WORKFLOW.FN_NOTIFY_CHANNEL's channel name for LISTEN/NOTIFY to agree.")]
	private string ComputeChannelName(bool isEntity)
	{
		string suffix = isEntity ? "entity" : "workflow";
		byte[] hash = System.Security.Cryptography.MD5.HashData(System.Text.Encoding.UTF8.GetBytes($"{HubName}:{suffix}"));
		return "workflow_" + Convert.ToHexString(hash).ToLowerInvariant();
	}

	/// <summary>
	/// Keeps a dedicated <see cref="NpgsqlConnection"/> listening on one work-item kind's channel, reconnecting
	/// with backoff on connection loss. Runs until <paramref name="stoppingToken"/> is canceled.
	/// </summary>
	/// <param name="listenerDataSource">The data source the connection is taken from.</param>
	/// <param name="kind">The work-item kind this loop listens for.</param>
	/// <param name="stoppingToken">The token observed to stop the loop.</param>
	/// <remarks>
	/// The connection is opened via <see cref="NpgsqlDataSource.OpenConnectionAsync(CancellationToken)"/>, not by
	/// reconstructing one from <see cref="NpgsqlDataSource.ConnectionString"/> — that string omits the password
	/// unless the original connection string set <c>Persist Security Info=true</c>, so a connection built from it
	/// fails SASL/SCRAM authentication against any password-protected server. A data source carries its real, unredacted
	/// credentials; the connection is held open for this loop's entire lifetime and never returned to its pool while
	/// listening, which is why <see cref="ListenerDataSource"/> is the place to take it from.
	/// </remarks>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types",
		Justification = "Any failure on the dedicated LISTEN connection (network drop, server restart, timeout) must trigger the same reconnect-with-backoff path; correctness never depends on this loop, only latency.")]
	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
		Justification = "The channel name is computed exclusively from an MD5 hash (ComputeChannelName) — never from external input — and LISTEN does not support bind parameters for its channel name.")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
		Justification = "connection is unconditionally disposed in the finally block below (the exact try/finally-with-local-declared-before-try pattern CA2000's own message recommends) — verified false positive against the nested catch/break control flow in this loop.")]
	private async Task ListenLoopAsync(NpgsqlDataSource listenerDataSource, WorkflowWorkItemKind kind, CancellationToken stoppingToken)
	{
		string channel = ComputeChannelName(kind == WorkflowWorkItemKind.Entity);

		while (!stoppingToken.IsCancellationRequested)
		{
			NpgsqlConnection? connection = null;
			try
			{
				connection = await listenerDataSource.OpenConnectionAsync(stoppingToken).ConfigureAwait(false);
				connection.Notification += (_, _) => SignalWaiters(kind);

				using (NpgsqlCommand listenCommand = new($"LISTEN \"{channel}\";", connection))
				{
					await listenCommand.ExecuteNonQueryAsync(stoppingToken).ConfigureAwait(false);
				}

				while (!stoppingToken.IsCancellationRequested)
				{
					using CancellationTokenSource keepaliveCancellation = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
					keepaliveCancellation.CancelAfter(_listenKeepaliveInterval);

					try
					{
						await connection.WaitAsync(keepaliveCancellation.Token).ConfigureAwait(false);
					}
					catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested)
					{
						// The keepalive interval elapsed with no notification - not necessarily a problem, but a
						// silently half-open connection (e.g. a dropped NAT/firewall mapping with no RST/FIN) would
						// look identical from here, and WaitAsync alone never detects that on its own. A trivial
						// round trip confirms the socket is genuinely alive; if it isn't, this throws into the
						// same reconnect-with-backoff path below as any other connection loss would.
						using NpgsqlCommand keepaliveCommand = new("SELECT 1;", connection);
						await keepaliveCommand.ExecuteScalarAsync(stoppingToken).ConfigureAwait(false);
					}
				}
			}
			catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
			{
				break;
			}
			catch (Exception ex)
			{
				Logger.LogWorkflowStoreListenConnectionLost(kind.ToString(), ex);
				SignalWaiters(kind);
				Metrics.RecordListenReconnect();

				try
				{
					await Task.Delay(ComputeListenReconnectDelay(), TimeProvider, stoppingToken).ConfigureAwait(false);
				}
				catch (OperationCanceledException)
				{
					break;
				}
			}
			finally
			{
				if (connection is not null)
				{
					await connection.DisposeAsync().ConfigureAwait(false);
				}
			}
		}
	}

	/// <summary>Computes the next LISTEN reconnect delay: a fixed base plus random jitter.</summary>
	/// <returns>A delay in <c>[<see cref="_listenReconnectBaseDelay"/>, <see cref="_listenReconnectBaseDelay"/> + <see cref="_listenReconnectMaxJitter"/>)</c>.</returns>
	/// <remarks>
	/// Without jitter, every connection a mass event (e.g. a failover) drops at once reconnects on the exact same
	/// schedule, turning one outage into a synchronized reconnect storm against the server that just recovered.
	/// </remarks>
	[SuppressMessage("Security", "CA5394:Do not use insecure randomness",
		Justification = "This jitter only avoids a synchronized reconnect storm; it is not a security control, so Random.Shared is appropriate.")]
	internal static TimeSpan ComputeListenReconnectDelay()
		=> _listenReconnectBaseDelay + (_listenReconnectMaxJitter * Random.Shared.NextDouble());

	/// <summary>
	/// Registers a waiter for <see cref="WaitForWorkAsync"/> against a work-item kind.
	/// </summary>
	/// <param name="kind">The kind to wait on.</param>
	/// <param name="waiter">The completion source to register.</param>
	private void RegisterWaiter(WorkflowWorkItemKind kind, TaskCompletionSource waiter)
	{
		lock (_waiterLock)
		{
			if (!_waiters.TryGetValue(kind, out List<TaskCompletionSource>? list))
			{
				list = [];
				_waiters[kind] = list;
			}

			list.Add(waiter);
		}
	}

	/// <summary>
	/// Removes a waiter previously registered via <see cref="RegisterWaiter"/>.
	/// </summary>
	/// <param name="kind">The kind the waiter was registered against.</param>
	/// <param name="waiter">The completion source to remove.</param>
	private void UnregisterWaiter(WorkflowWorkItemKind kind, TaskCompletionSource waiter)
	{
		lock (_waiterLock)
		{
			if (_waiters.TryGetValue(kind, out List<TaskCompletionSource>? list))
			{
				list.Remove(waiter);
			}
		}
	}

	/// <summary>
	/// Completes every currently-registered waiter for a work-item kind.
	/// </summary>
	/// <param name="kind">The kind to signal.</param>
	private void SignalWaiters(WorkflowWorkItemKind kind)
	{
		List<TaskCompletionSource>? toSignal = null;
		lock (_waiterLock)
		{
			if (_waiters.TryGetValue(kind, out List<TaskCompletionSource>? list) && list.Count > 0)
			{
				toSignal = [.. list];
				list.Clear();
			}
		}

		if (toSignal is null)
		{
			return;
		}

		foreach (TaskCompletionSource waiter in toSignal)
		{
			waiter.TrySetResult();
		}
	}

	#endregion
}
