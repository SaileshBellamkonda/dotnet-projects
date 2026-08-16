// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;

namespace GoldBull.Workflow.Store;

/// <summary>
/// This provider's <see cref="IWorkflowChangeFeed"/> surface: a watch is a client of the server's change stream, reconnected
/// with a growing pause whenever the connection ends.
/// </summary>
/// <remarks>
/// <para>
/// <strong>Which stream.</strong> Always the hub's, <c>GET /v1/api/{taskHub}/store/changes</c>, with the instance as a query
/// parameter when the filter names one: a watch may begin before the instance does, and the stream asks for no existence.
/// It is a route of the store plane, like the ones of the log and the worker registry, so the store's API key needs nothing
/// beyond <c>workflow.store</c> to watch.
/// </para>
/// <para>
/// <strong>Each connection starts with the server's <see cref="WorkflowChangeKind.ResyncRequired"/></strong>, which is passed on
/// as it is, so a watch yields exactly one per connection it manages to open and none of its own: not on a drop, which the next
/// connection's first item says. Between connections, after the first, a change may be missed, and the first item of the next one is
/// what makes that good.
/// </para>
/// <para>
/// <strong>What ends the connection, and what then.</strong> A transport error, a stream that breaks, a <c>5xx</c>, and the server
/// closing the stream cleanly, as it does when it stops: the watch pauses (one second, doubling to thirty, back to one after a
/// connection that delivered anything) and connects again, never with an error. <c>404</c> and <c>501</c>, or a <c>200</c> that is
/// no event stream: this server cannot follow changes, so the watch yields one <see cref="WorkflowChangeKind.ResyncRequired"/> if it
/// has not yet and then waits silently, trying again after five minutes, as the siblings of this facet do for a route that is not
/// there: a server that is upgraded meanwhile is picked up, by the resync of its first connection. Any other refusal, a <c>401</c>
/// or <c>403</c> for a key the server does not accept, ends the watch with a <see cref="WorkflowStoreException"/>, because
/// retrying it would not change the answer.
/// </para>
/// <para>
/// <strong>Cancelling and stopping.</strong> Cancelling the token ends the enumeration with an
/// <see cref="OperationCanceledException"/>, wherever the watch is, a pause included. <see cref="StopAsync"/> and disposing the store end
/// every watch without an error, as the facet promises of a store that stops; a watch begun after a stop runs.
/// </para>
/// </remarks>
internal sealed partial class HttpWorkflowStore : IWorkflowChangeFeed
{
	/// <summary>The media type of the stream.</summary>
	private const string EVENT_STREAM_CONTENT_TYPE = "text/event-stream";

	private readonly Lock _changeFeedLock = new();
	private CancellationTokenSource _changeFeedStop = new();
	private bool _changeFeedClosed;

	/// <summary>Gets the pause before the first reconnection, which doubles with every connection that fails to deliver anything.</summary>
	internal TimeSpan ChangeFeedReconnectDelay { get; init; } = TimeSpan.FromSeconds(1);

	/// <summary>Gets the longest pause between two connections.</summary>
	internal TimeSpan ChangeFeedMaxReconnectDelay { get; init; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets how long a watch waits before it asks again a server that said it cannot follow changes.</summary>
	internal TimeSpan ChangeFeedUnavailablePause { get; init; } = TimeSpan.FromMinutes(5);

	/// <inheritdoc/>
	/// <remarks>See this type's remarks on the stream, the credential, and what happens when the connection ends.</remarks>
	/// <exception cref="ArgumentNullException"><paramref name="filter"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The instance id of <paramref name="filter"/> is empty, or white space.</exception>
	/// <exception cref="ObjectDisposedException">The store was disposed.</exception>
	/// <exception cref="WorkflowStoreException">Enumerating: the server refused the stream for a reason that retrying does not change, a <c>401</c> or <c>403</c>.</exception>
	public IAsyncEnumerable<WorkflowChange> WatchAsync(WorkflowChangeFilter filter, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(filter);
		if (filter.InstanceId is not null)
		{
			ArgumentException.ThrowIfNullOrWhiteSpace(filter.InstanceId, nameof(filter));
		}

		ObjectDisposedException.ThrowIf(_disposed || _changeFeedClosed, this);

		return WatchCoreAsync(filter, cancellationToken);
	}

	/// <summary>Ends every watch, and, unless the store is disposed, lets a later one run.</summary>
	/// <param name="permanently"><see langword="true"/> when the store is being disposed.</param>
	/// <remarks>Does nothing once the store has been disposed, so that stopping a disposed store is as harmless as it always was.</remarks>
	private void EndChangeFeeds(bool permanently)
	{
		CancellationTokenSource ending;
		lock (_changeFeedLock)
		{
			if (_changeFeedClosed)
			{
				return;
			}

			ending = _changeFeedStop;
			if (permanently)
			{
				_changeFeedClosed = true;
			}
			else
			{
				_changeFeedStop = new CancellationTokenSource();
			}
		}

		// Cancelled and, with a store that goes on, left to be collected: a watch may be about to take the token of the source it
		// was handed, and one that has it needs nothing more from the source.
		ending.Cancel();
	}

	/// <summary>Runs one watch: connect, pass on what arrives, pause and connect again for as long as nothing ends it.</summary>
	/// <param name="filter">Which changes to follow.</param>
	/// <param name="cancellationToken">The caller's token.</param>
	/// <returns>The signals of the watch.</returns>
	private async IAsyncEnumerable<WorkflowChange> WatchCoreAsync(WorkflowChangeFilter filter, [EnumeratorCancellation] CancellationToken cancellationToken)
	{
		CancellationToken stopped;
		lock (_changeFeedLock)
		{
			ObjectDisposedException.ThrowIf(_disposed || _changeFeedClosed, this);
			stopped = _changeFeedStop.Token;
		}

		using CancellationTokenSource watch = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, stopped);
		CancellationToken token = watch.Token;

		TimeSpan reconnectDelay = ChangeFeedReconnectDelay;
		bool toldToRead = false;

		while (!token.IsCancellationRequested)
		{
			bool delivered = false;
			ChangeFeedConnection state = new();

			IAsyncEnumerator<WorkflowChange> connection = ReadChangesAsync(filter, state, token).GetAsyncEnumerator(token);
			try
			{
				while (true)
				{
					WorkflowChange? change = null;
					try
					{
						if (await connection.MoveNextAsync().ConfigureAwait(false))
						{
							change = connection.Current;
						}
					}
					catch (OperationCanceledException) when (token.IsCancellationRequested)
					{
						// The caller cancelled, or the store stopped: told apart below, once the connection is let go.
					}
					catch (Exception exception) when (exception is HttpRequestException or IOException or OperationCanceledException or ObjectDisposedException)
					{
						// The connection was lost, or the transport's own timeout fired: the watch connects again.
					}

					if (change is null)
					{
						break;
					}

					delivered = true;
					toldToRead = true;
					yield return change;
				}
			}
			finally
			{
				await connection.DisposeAsync().ConfigureAwait(false);
			}

			if (token.IsCancellationRequested)
			{
				break;
			}

			if (state.Unavailable)
			{
				// A server that cannot follow changes still gets one instruction to read, so that the contract of a watch holds:
				// the first item is a resync.
				if (!toldToRead)
				{
					toldToRead = true;
					yield return WorkflowChange.Resync;
				}

				await PauseAsync(ChangeFeedUnavailablePause, token).ConfigureAwait(false);
				continue;
			}

			// A connection that delivered anything starts the pauses again; one that did not makes the next one longer.
			if (delivered)
			{
				reconnectDelay = ChangeFeedReconnectDelay;
			}

			await PauseAsync(reconnectDelay, token).ConfigureAwait(false);
			reconnectDelay = TimeSpan.FromTicks(Math.Min(reconnectDelay.Ticks * 2, ChangeFeedMaxReconnectDelay.Ticks));
		}

		// Cancelled by the caller: an exception, as for any asynchronous sequence. Stopped: an end, without one.
		cancellationToken.ThrowIfCancellationRequested();
	}

	/// <summary>Waits, on this store's clock, until the time is up or <paramref name="cancellationToken"/> is canceled.</summary>
	/// <param name="delay">How long to wait.</param>
	/// <param name="cancellationToken">The token of the watch.</param>
	/// <returns>A task that completes at either, without an exception.</returns>
	private async Task PauseAsync(TimeSpan delay, CancellationToken cancellationToken)
	{
		try
		{
			await Task.Delay(delay, TimeProvider, cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			// The watch ends, which its loop and its caller see for themselves.
		}
	}

	/// <summary>Opens the stream once and yields what arrives on it until it ends.</summary>
	/// <param name="filter">Which changes to follow.</param>
	/// <param name="state">Told when the server cannot follow changes, which ends the connection without an exception.</param>
	/// <param name="cancellationToken">The token of the watch.</param>
	/// <returns>The signals of one connection.</returns>
	/// <exception cref="WorkflowStoreException">The server refused the stream for a reason that retrying does not change.</exception>
	/// <exception cref="HttpRequestException">The server failed (a <c>5xx</c>), or the connection did.</exception>
	private async IAsyncEnumerable<WorkflowChange> ReadChangesAsync(WorkflowChangeFilter filter, ChangeFeedConnection state, [EnumeratorCancellation] CancellationToken cancellationToken)
	{
		using HttpResponseMessage response = await client.OpenChangesAsync(HubName, filter.InstanceId, cancellationToken).ConfigureAwait(false);

		if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.NotImplemented)
		{
			state.Unavailable = true;
			yield break;
		}

		if (response.StatusCode >= HttpStatusCode.InternalServerError)
		{
			throw new HttpRequestException($"The change stream failed: {(int)response.StatusCode} ({response.ReasonPhrase}).", inner: null, response.StatusCode);
		}

		if (!response.IsSuccessStatusCode)
		{
			string detail = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
			throw new WorkflowStoreException(
				$"The server refused the change stream: {(int)response.StatusCode} {response.StatusCode}. {detail}".TrimEnd(),
				response.StatusCode.ToString());
		}

		// A proxy's page that ends in 200 is a server that cannot follow changes, not one that has nothing to say.
		if (!string.Equals(response.Content.Headers.ContentType?.MediaType, EVENT_STREAM_CONTENT_TYPE, StringComparison.OrdinalIgnoreCase))
		{
			state.Unavailable = true;
			yield break;
		}

		Stream body = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
		await using (body.ConfigureAwait(false))
		{
			// Comment lines (the heartbeat) are skipped by the parser: they only keep the connection from being cut.
			await foreach (SseItem<string> item in SseParser.Create(body).EnumerateAsync(cancellationToken).ConfigureAwait(false))
			{
				if (ParseChange(item) is { } change && filter.Matches(change))
				{
					yield return change;
				}
			}
		}
	}

	/// <summary>Reads one event of the stream.</summary>
	/// <param name="item">The event the parser took off the stream.</param>
	/// <returns>The signal, or <see langword="null"/> for an event this store does not know, which a newer server may send.</returns>
	/// <remarks>
	/// A <c>change</c> that cannot be read, because its data is not what is expected or its kind is one of a newer server, is a
	/// <see cref="WorkflowChange.Resync"/>: it says that something changed, so the one answer that cannot miss it is to read again.
	/// </remarks>
	private static WorkflowChange? ParseChange(SseItem<string> item)
	{
		switch (item.EventType)
		{
			case "resync":
				return WorkflowChange.Resync;

			case "change":
				try
				{
					using JsonDocument document = JsonDocument.Parse(item.Data);
					JsonElement root = document.RootElement;

					if (root.ValueKind == JsonValueKind.Object
						&& root.TryGetProperty("instanceId", out JsonElement instanceId) && instanceId.ValueKind == JsonValueKind.String
						&& root.TryGetProperty("executionId", out JsonElement executionId) && executionId.ValueKind == JsonValueKind.String
						&& root.TryGetProperty("kind", out JsonElement kind) && kind.ValueKind == JsonValueKind.String
						&& Enum.TryParse(kind.GetString(), ignoreCase: false, out WorkflowChangeKind changeKind)
						&& Enum.IsDefined(changeKind)
						&& changeKind != WorkflowChangeKind.ResyncRequired)
					{
						return new WorkflowChange { InstanceId = instanceId.GetString()!, ExecutionId = executionId.GetString()!, Kind = changeKind };
					}
				}
				catch (JsonException)
				{
					// Not an object this store can read: read again.
				}

				return WorkflowChange.Resync;

			default:
				return null;
		}
	}

	/// <summary>What one connection learned about the server.</summary>
	private sealed class ChangeFeedConnection
	{
		/// <summary>Gets or sets whether the server cannot follow changes: it predates the route, or its store has no change feed.</summary>
		public bool Unavailable { get; set; }
	}
}
