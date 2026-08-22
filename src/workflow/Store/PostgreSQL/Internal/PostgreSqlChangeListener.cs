// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Internal;

/// <summary>
/// Listens on a hub's change channel over one dedicated connection, reconnecting with a delay when it is lost.
/// </summary>
/// <remarks>
/// <para>
/// The sibling of the loop behind <see cref="IWorkAvailableSignal"/>, with the same rules: the connection is opened
/// through <see cref="NpgsqlDataSource.OpenConnectionAsync(CancellationToken)"/> so that it carries the real credentials,
/// is held for the whole listening and never goes back to the pool, and a trivial round trip every thirty quiet seconds
/// finds a connection that silently died (a dropped NAT mapping looks the same as a quiet channel). Its reconnect delay is
/// <see cref="PostgreSqlWorkflowStore.ComputeListenReconnectDelay"/>.
/// </para>
/// <para>
/// It reports <see cref="ChangeListenerEventKind.Connected"/> once <c>LISTEN</c> has been answered, which is the moment
/// from which the database holds the connection to every later notification, and <see cref="ChangeListenerEventKind.Lost"/>
/// when a connection that was listening fails.
/// </para>
/// </remarks>
/// <param name="dataSource">The source of connections.</param>
/// <param name="hubName">The hub whose change channel to listen on.</param>
/// <param name="logger">The logger.</param>
/// <param name="metrics">The store's instruments; a reconnect is counted on the same counter as the work-available listeners'.</param>
/// <param name="timeProvider">The clock of the reconnect delay.</param>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated by PostgreSqlWorkflowStore when the first watch starts, so it is not actually unused.")]
internal sealed class PostgreSqlChangeListener(NpgsqlDataSource dataSource, string hubName, ILogger logger, StoreMetrics metrics, TimeProvider timeProvider) : IChangeListener
{
	private static readonly TimeSpan _keepaliveInterval = TimeSpan.FromSeconds(30);

	/// <inheritdoc />
	[SuppressMessage("Design", "CA1031:Do not catch general exception types",
		Justification = "Any failure on the dedicated LISTEN connection (network drop, server restart, timeout) must take the same reconnect-with-delay path; the failure is logged, counted and reported to the feed as a lost connection.")]
	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
		Justification = "The channel name is computed exclusively from an MD5 hash (ChangeNotifications.ComputeChannelName), never from external input, and LISTEN does not support bind parameters for its channel name.")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
		Justification = "connection is unconditionally disposed in the finally block below, the same try/finally-with-local-declared-before-try pattern as the work-available listen loop; a false positive against the nested catch control flow.")]
	public async Task ListenAsync(Action<ChangeListenerEvent> onEvent, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(onEvent);

		string channel = ChangeNotifications.ComputeChannelName(hubName);

		while (!cancellationToken.IsCancellationRequested)
		{
			NpgsqlConnection? connection = null;
			bool isListening = false;
			try
			{
				connection = await dataSource.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
				connection.Notification += (_, notification) => onEvent(new ChangeListenerEvent(ChangeListenerEventKind.Notification, notification.Payload));

				using (NpgsqlCommand listenCommand = new($"LISTEN \"{channel}\";", connection))
				{
					await listenCommand.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
				}

				isListening = true;
				onEvent(new ChangeListenerEvent(ChangeListenerEventKind.Connected));

				while (!cancellationToken.IsCancellationRequested)
				{
					using CancellationTokenSource keepaliveCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
					keepaliveCancellation.CancelAfter(_keepaliveInterval);

					try
					{
						await connection.WaitAsync(keepaliveCancellation.Token).ConfigureAwait(false);
					}
					catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
					{
						// The interval elapsed with nothing to read. A round trip proves the socket is alive; if it is not,
						// this throws into the reconnect path below like any other loss.
						using NpgsqlCommand keepaliveCommand = new("SELECT 1;", connection);
						await keepaliveCommand.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
					}
				}
			}
			catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
			{
				break;
			}
			catch (Exception ex)
			{
				logger.LogWorkflowStoreChangeFeedConnectionLost(ex);
				metrics.RecordListenReconnect();
				if (isListening)
				{
					onEvent(new ChangeListenerEvent(ChangeListenerEventKind.Lost));
				}

				try
				{
					await Task.Delay(PostgreSqlWorkflowStore.ComputeListenReconnectDelay(), timeProvider, cancellationToken).ConfigureAwait(false);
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
}
