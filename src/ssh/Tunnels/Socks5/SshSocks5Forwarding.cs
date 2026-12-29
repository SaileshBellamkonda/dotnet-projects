// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Protocol.Connection;

namespace GoldBull.Ssh.Tunnels.Socks5;

/// <summary>
/// A local SOCKS5 endpoint that forwards through a connection.
/// </summary>
/// <remarks>
/// <para>
/// It ends when it is disposed or when its connection ends, and either closes its listener and the clients that are not
/// served yet. Connections that are being forwarded go on until they end by themselves.
/// </para>
/// <para>
/// Specification: RFC 1928 sections 3 to 6; RFC 4254 section 7.2.
/// </para>
/// </remarks>
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "The run of the endpoint disposes what it owns.")]
public sealed class SshSocks5Forwarding : IAsyncDisposable
{
	// How long a client that was refused has to take the answer and close, and how much of what it sends is dropped.
	private static readonly TimeSpan CloseLimit = TimeSpan.FromSeconds(5);
	private const int DROPPED_LIMIT = 4096;

	private readonly ISshConnection _connection;
	private readonly SshSocks5Settings _settings;
	private readonly TaskCompletionSource _asked = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private int _waiting;

	internal SshSocks5Forwarding(ISshConnection connection, ISshForwardingListener listener, SshSocks5Settings settings)
	{
		_connection = connection;
		_settings = settings;
		Binding = listener.Binding;
		Closed = RunAsync(listener);
	}

	/// <summary>Gets the place the endpoint listens on.</summary>
	/// <value>It names the port that was taken when port 0 was asked for.</value>
	public SshForwardingEndpoint Binding { get; }

	/// <summary>Gets a task that completes when the endpoint has ended and its listener is closed.</summary>
	/// <value>It does not fail.</value>
	public Task Closed { get; }

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		_asked.TrySetResult();
		await Closed.ConfigureAwait(false);
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A listener that fails ends the endpoint, which does not fail.")]
	private async Task RunAsync(ISshForwardingListener listener)
	{
		using CancellationTokenSource stop = new();
		Task accepting = AcceptAsync(listener, stop.Token);
		await Task.WhenAny(accepting, _connection.Closed, _asked.Task).ConfigureAwait(false);

		if (accepting.IsFaulted)
		{
			SshSocks5Log.AcceptFailed(_settings.Logger, SshSocks5Telemetry.ErrorType(accepting.Exception.InnerException!));
		}

		await stop.CancelAsync().ConfigureAwait(false);
		await accepting.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		await listener.DisposeAsync().ConfigureAwait(false);
	}

	private async Task AcceptAsync(ISshForwardingListener listener, CancellationToken cancellationToken)
	{
		while (true)
		{
			ISshForwardedConnection client = await listener.AcceptAsync(cancellationToken).ConfigureAwait(false);

			// Each one that is not served yet holds a socket, so there is only room for so many.
			if (Interlocked.Increment(ref _waiting) > _settings.MaximumPendingClients)
			{
				Interlocked.Decrement(ref _waiting);
				SshSocks5Log.TooMany(_settings.Logger, _settings.MaximumPendingClients);
				await client.DisposeAsync().ConfigureAwait(false);

				continue;
			}

			_ = ServeAsync(client, cancellationToken);
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "What one client does, or a method of a consumer, ends that client only.")]
	private async Task ServeAsync(ISshForwardedConnection client, CancellationToken stopped)
	{
		bool waiting = true;

		await using (client.ConfigureAwait(false))
		{
			try
			{
				SshSocks5Outcome outcome = await HandshakeAsync(client, stopped).ConfigureAwait(false);

				if (outcome.Target is not SshForwardingEndpoint target)
				{
					await RefuseAsync(client, outcome).ConfigureAwait(false);

					return;
				}

				ISshChannel? channel = await OpenAsync(client, target, stopped).ConfigureAwait(false);

				if (channel is null)
				{
					return;
				}

				await using (channel.ConfigureAwait(false))
				{
					await SshSocks5Handshake.ReplyAsync(client.Stream, SshSocks5Handshake.SUCCEEDED, stopped).ConfigureAwait(false);
					Interlocked.Decrement(ref _waiting);
					waiting = false;

					SshSocks5Telemetry.CountOpen(1);

					try
					{
						// What is forwarded goes on when the endpoint is disposed, and ends with its connection.
						await SshDuplexRelay
							.RelayAsync(client, channel, Timeout.InfiniteTimeSpan, cancellationToken: CancellationToken.None)
							.ConfigureAwait(false);
					}
					finally
					{
						SshSocks5Telemetry.CountOpen(-1);
					}
				}
			}
			catch (Exception failure)
			{
				SshSocks5Log.Dropped(_settings.Logger, SshSocks5Telemetry.ErrorType(failure));
			}
			finally
			{
				if (waiting)
				{
					Interlocked.Decrement(ref _waiting);
				}
			}
		}
	}

	// The time covers the greeting, the authentication and the request, a client that does not read included.
	private async Task<SshSocks5Outcome> HandshakeAsync(ISshForwardedConnection client, CancellationToken stopped)
	{
		using CancellationTokenSource limit = new(_settings.HandshakeTimeout, _settings.TimeProvider);
		using CancellationTokenSource either = CancellationTokenSource.CreateLinkedTokenSource(limit.Token, stopped);

		try
		{
			// A method of a consumer that does not look at its token is given up with the rest.
			return await SshSocks5Handshake
				.ReadAsync(client.Stream, _settings.Authenticators, _settings.TimeProvider, either.Token)
				.WaitAsync(either.Token)
				.ConfigureAwait(false);
		}
		catch (OperationCanceledException exception) when (limit.IsCancellationRequested && !stopped.IsCancellationRequested)
		{
			throw new TimeoutException("The SOCKS handshake did not finish in time.", exception);
		}
	}

	private async Task RefuseAsync(ISshForwardedConnection client, SshSocks5Outcome outcome)
	{
		if (outcome.Unauthenticated)
		{
			SshSocks5Log.NotAuthenticated(_settings.Logger);
		}

		if (!outcome.Answered)
		{
			return;
		}

		using CancellationTokenSource limit = new(CloseLimit, _settings.TimeProvider);

		if (outcome.Reply is byte reply)
		{
			SshSocks5Telemetry.CountRefused(reply);
			SshSocks5Log.Refused(_settings.Logger, reply);
			await SshSocks5Handshake.ReplyAsync(client.Stream, reply, limit.Token).ConfigureAwait(false);
		}

		await CloseAsync(client, limit.Token).ConfigureAwait(false);
	}

	// A connection that is closed with data unread is reset, and the answer can be lost with it. So the end is sent first,
	// and what still arrives is dropped for a while.
	private static async Task CloseAsync(ISshForwardedConnection client, CancellationToken cancellationToken)
	{
		await client.CompleteWritesAsync(cancellationToken).ConfigureAwait(false);
		byte[] dropped = new byte[256];
		int total = 0;
		int read;

		while (total < DROPPED_LIMIT && (read = await client.Stream.ReadAsync(dropped, cancellationToken).ConfigureAwait(false)) > 0)
		{
			total += read;
		}
	}

	// Null when the channel was refused, which the client has then been told.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever stops the open is answered with a reply.")]
	private async Task<ISshChannel?> OpenAsync(
		ISshForwardedConnection client,
		SshForwardingEndpoint target,
		CancellationToken stopped)
	{
		using Activity? span = SshSocks5Telemetry.StartOpen();
		byte reply;

		try
		{
			// The channel itself, so that the relay sees it close.
			SshTcpForwardingProtocol protocol = new();
			SshForwardingOpen open = new(target, client.Originator ?? new SshForwardingEndpoint("127.0.0.1", 0));
			ISshChannel channel = await _connection
				.OpenChannelAsync(protocol.DirectChannelType, new SshChannelOptions { Data = protocol.EncodeChannelOpen(open), IsForwarding = true }, stopped)
				.ConfigureAwait(false);
			SshSocks5Telemetry.CountForwarded();
			SshSocks5Log.Forwarded(_settings.Logger);

			return channel;
		}
		catch (Exception failure) when (!stopped.IsCancellationRequested)
		{
			reply = failure is SshChannelOpenException refused
				? refused.FailureReason switch
				{
					SshChannelOpenFailureReason.AdministrativelyProhibited => SshSocks5Handshake.NOT_ALLOWED,
					SshChannelOpenFailureReason.ConnectFailed => SshSocks5Handshake.CONNECTION_REFUSED,
					_ => SshSocks5Handshake.GENERAL_FAILURE,
				}
				: SshSocks5Handshake.GENERAL_FAILURE;
			SshSocks5Telemetry.Fail(span, failure);
		}

		await RefuseAsync(client, new SshSocks5Outcome(Reply: reply, Answered: true)).ConfigureAwait(false);

		return null;
	}
}
