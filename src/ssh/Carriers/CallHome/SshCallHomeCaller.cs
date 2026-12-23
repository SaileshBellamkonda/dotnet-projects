// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;

using GoldBull.Ssh.Protocol.Transport;

namespace GoldBull.Ssh.Carriers.CallHome;

/// <summary>
/// The server's side of call home: it opens the connection to a client, serves it and calls again when it ends.
/// </summary>
/// <remarks>
/// <para>
/// Only the roles of TCP are turned around, so what serves the carrier is an SSH server. Keepalives are global requests
/// under a name that no client knows and that want a reply, so that any reply shows the client is there.
/// </para>
/// <para>
/// One caller keeps one connection to one client. After a connection that was served, the delays start again from
/// <see cref="SshCallHomeCallerOptions.ReconnectDelay"/>.
/// </para>
/// <para>
/// Specification: RFC 8071 sections 1.4 and 4.1.
/// </para>
/// </remarks>
[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "A call that is still under way reads its token; it has no timer and no wait handle.")]
public sealed class SshCallHomeCaller : IAsyncDisposable
{
	// The domain is a placeholder until the project chooses the domain of its private names, which happens before the
	// first release.
	private const string KEEPALIVE_NAME = "keepalive@placeholder.invalid";

	private static TimeSpan DisconnectGrace => TimeSpan.FromSeconds(5);

	private readonly SshCallHomeCallerOptions _options;
	private readonly Func<ISshCarrier, CancellationToken, ValueTask<ISshConnection>> _serve;
	private readonly ISshCarrierConnector _connector;
	private readonly CancellationTokenSource _stopping = new();
	private readonly Lock _gate = new();
	private Task? _calling;

	/// <summary>Initializes a new instance of the <see cref="SshCallHomeCaller"/> class.</summary>
	/// <param name="options">Where to call and how to keep the connection, read when the caller starts and at each call.</param>
	/// <param name="serve">
	/// Runs the SSH server over a carrier up to an authenticated connection, such as <c>ISshCarrierServer.ServeAsync</c>
	/// of the server library. It is cancelled when the client has not authenticated in time, and it takes the carrier
	/// over.
	/// </param>
	/// <param name="connector">Opens the carrier; <see langword="null"/> opens a TCP connection.</param>
	public SshCallHomeCaller(
		SshCallHomeCallerOptions options,
		Func<ISshCarrier, CancellationToken, ValueTask<ISshConnection>> serve,
		ISshCarrierConnector? connector = null)
	{
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(serve);
		ArgumentException.ThrowIfNullOrWhiteSpace(options.Host, nameof(options));
		_options = options;
		_serve = serve;
		_connector = connector ?? new SshTcpCarrierConnector();
	}

	/// <summary>Starts calling in the background.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that represents the asynchronous operation.</returns>
	/// <exception cref="InvalidOperationException">
	/// Thrown when no port is set, when a time or a count of the options is not positive, and after a stop.
	/// </exception>
	public ValueTask StartAsync(CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();
		Check(_options);

		lock (_gate)
		{
			if (_stopping.IsCancellationRequested)
			{
				throw new InvalidOperationException("A stopped caller does not start again.");
			}

			_calling ??= Task.Run(CallAgainAndAgainAsync, CancellationToken.None);
		}

		return ValueTask.CompletedTask;
	}

	/// <summary>Stops calling and closes the connection; no call is made after it returns.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that represents the asynchronous operation.</returns>
	public async ValueTask StopAsync(CancellationToken cancellationToken = default)
	{
		Task? calling;

		lock (_gate)
		{
			calling = _calling;
		}

		await _stopping.CancelAsync().ConfigureAwait(false);

		if (calling is not null)
		{
			await calling.WaitAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => StopAsync();

	private static void Check(SshCallHomeCallerOptions options)
	{
		if (options.Port is <= 0 or > ushort.MaxValue)
		{
			throw new InvalidOperationException("The port of the client is not set; call home over SSH has no default port.");
		}

		if (options.KeepaliveInterval <= TimeSpan.Zero
			|| options.MaximumMissedKeepalives <= 0
			|| options.ReconnectDelay <= TimeSpan.Zero
			|| options.MaximumReconnectDelay < options.ReconnectDelay
			|| options.ConnectTimeout <= TimeSpan.Zero
			|| options.AuthenticationTimeout <= TimeSpan.Zero)
		{
			throw new InvalidOperationException("The times and counts of a caller are positive, and the longest delay is not under the first.");
		}
	}

	private async Task CallAgainAndAgainAsync()
	{
		CancellationToken stopping = _stopping.Token;
		TimeSpan delay = _options.ReconnectDelay;

		while (!stopping.IsCancellationRequested)
		{
			if (await CallAsync().ConfigureAwait(false))
			{
				delay = _options.ReconnectDelay;
			}

			// The random part only lengthens a wait, so no wait is shorter than the one that was set.
			TimeSpan wait = delay + (delay * Math.Clamp(_options.Jitter(), 0, 1));
			delay = TimeSpan.FromTicks(Math.Min(delay.Ticks * 2, _options.MaximumReconnectDelay.Ticks));
			await Task.Delay(wait, _options.TimeProvider, stopping).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		}
	}

	// One call: true when the client authenticated, which starts the delays again.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever one call ends with, the next is made.")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Disposed on every path.")]
	private async Task<bool> CallAsync()
	{
		CancellationToken stopping = _stopping.Token;

		if (stopping.IsCancellationRequested)
		{
			return false;
		}

		ISshCarrier? carrier = null;
		ISshConnection? connection = null;

		try
		{
			EndPoint target = IPAddress.TryParse(_options.Host, out IPAddress? address)
				? new IPEndPoint(address, _options.Port)
				: new DnsEndPoint(_options.Host, _options.Port);
			carrier = await ConnectAsync(target, stopping).ConfigureAwait(false);
			connection = await ServeAsync(carrier, stopping).ConfigureAwait(false);
			SshCallHomeLog.Called(_options.Logger);
			await KeepAsync(connection, stopping).ConfigureAwait(false);

			return true;
		}
		catch (Exception exception)
		{
			if (!stopping.IsCancellationRequested)
			{
				SshCallHomeLog.CallFailed(_options.Logger, exception.GetType().Name);
			}

			return connection is not null;
		}
		finally
		{
			await CloseAsync(connection, carrier).ConfigureAwait(false);
		}
	}

	// A connector that does not come back, also one that does not watch its token, does not stop the calls.
	[SuppressMessage("Reliability", "CA2025:Ensure tasks using 'IDisposable' instances complete before the instances are disposed", Justification = "The task holds the carrier it disposes and no other disposable.")]
	private async Task<ISshCarrier> ConnectAsync(EndPoint target, CancellationToken stopping)
	{
		using CancellationTokenSource limit = new(_options.ConnectTimeout, _options.TimeProvider);
		using CancellationTokenSource either = CancellationTokenSource.CreateLinkedTokenSource(limit.Token, stopping);
		Task<ISshCarrier> connecting = _connector.ConnectAsync(target, either.Token).AsTask();

		try
		{
			return await connecting.WaitAsync(either.Token).ConfigureAwait(false);
		}
		catch (OperationCanceledException exception)
		{
			_ = SshCallHomeLate.CloseAsync(connecting);
			stopping.ThrowIfCancellationRequested();

			throw new SshCarrierException("The client could not be reached in time.", exception);
		}
	}

	[SuppressMessage("Reliability", "CA2025:Ensure tasks using 'IDisposable' instances complete before the instances are disposed", Justification = "The task holds the connection it disposes and no other disposable.")]
	private async Task<ISshConnection> ServeAsync(ISshCarrier carrier, CancellationToken stopping)
	{
		using CancellationTokenSource limit = new(_options.AuthenticationTimeout, _options.TimeProvider);
		using CancellationTokenSource either = CancellationTokenSource.CreateLinkedTokenSource(limit.Token, stopping);
		Task<ISshConnection> serving = _serve(carrier, either.Token).AsTask();

		try
		{
			return await serving.WaitAsync(either.Token).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			// What does not watch the token is left to end with the carrier.
			_ = SshCallHomeLate.CloseAsync(serving);

			throw;
		}
	}

	// Sends keepalives until the connection ends, the caller stops or the client stops answering.
	private async Task KeepAsync(ISshConnection connection, CancellationToken stopping)
	{
		Task<bool>? asked = null;
		int missed = 0;

		while (true)
		{
			using (CancellationTokenSource tick = CancellationTokenSource.CreateLinkedTokenSource(stopping))
			{
				Task waiting = Task.Delay(_options.KeepaliveInterval, _options.TimeProvider, tick.Token);
				_ = await Task.WhenAny(waiting, connection.Closed).ConfigureAwait(false);
				await tick.CancelAsync().ConfigureAwait(false);
			}

			if (connection.Closed.IsCompleted || stopping.IsCancellationRequested)
			{
				return;
			}

			if (asked is null || (asked.IsCompletedSuccessfully && await asked.ConfigureAwait(false)))
			{
				missed = 0;
			}
			else if (++missed >= _options.MaximumMissedKeepalives)
			{
				SshCallHomeLog.KeepaliveLost(_options.Logger, missed);

				return;
			}

			// One request waits for its reply at a time.
			if (asked is null || asked.IsCompleted)
			{
				asked = AskAsync(connection, stopping);
			}
		}
	}

	// True when the client answered; refusing the request is an answer.
	private static async Task<bool> AskAsync(ISshConnection connection, CancellationToken stopping)
	{
		try
		{
			_ = await connection.SendGlobalRequestAsync(new SshRequest(KEEPALIVE_NAME, default, WantReply: true), stopping).ConfigureAwait(false);

			return true;
		}
		catch (Exception exception) when (exception is SshException or OperationCanceledException or ObjectDisposedException)
		{
			return false;
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Closing goes on whatever one part of it does.")]
	private async Task CloseAsync(ISshConnection? connection, ISshCarrier? carrier)
	{
		try
		{
			if (connection is not null)
			{
				if (!connection.Closed.IsCompleted)
				{
					SshDisconnectReason reason = _stopping.IsCancellationRequested
						? SshDisconnectReason.ByApplication
						: SshDisconnectReason.ConnectionLost;

					// A client that does not read any more cannot hold the next call up.
					await connection.DisconnectAsync(reason).AsTask()
						.WaitAsync(DisconnectGrace, _options.TimeProvider)
						.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
				}

				await connection.DisposeAsync().ConfigureAwait(false);
			}

			if (carrier is not null)
			{
				await carrier.DisposeAsync().ConfigureAwait(false);
			}
		}
		catch (Exception exception)
		{
			SshCallHomeLog.CallFailed(_options.Logger, exception.GetType().Name);
		}
	}
}
