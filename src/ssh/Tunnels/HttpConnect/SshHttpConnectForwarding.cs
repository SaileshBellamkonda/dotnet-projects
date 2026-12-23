// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Text;

using GoldBull.Ssh.Protocol.Connection;

namespace GoldBull.Ssh.Tunnels.HttpConnect;

/// <summary>
/// A local HTTP CONNECT endpoint that forwards through a connection.
/// </summary>
/// <remarks>
/// <para>
/// It ends when it is disposed or when its connection ends, and either closes its listener and the clients that are not
/// served yet. Connections that are being forwarded go on until they end by themselves.
/// </para>
/// <para>
/// A connection of a client carries one request. A request that is refused is answered and the connection closed, so
/// a client that was asked to authenticate comes back on a new one.
/// </para>
/// <para>
/// Specification: RFC 9110 section 9.3.6; RFC 4254 section 7.2.
/// </para>
/// </remarks>
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "The run of the endpoint disposes what it owns.")]
public sealed class SshHttpConnectForwarding : IAsyncDisposable
{
	// How long a client that was refused has to take the answer and close, and how much of what it sends is dropped.
	private static readonly TimeSpan CloseLimit = TimeSpan.FromSeconds(5);
	private const int DROPPED_LIMIT = 4096;

	private readonly ISshConnection _connection;
	private readonly SshHttpConnectSettings _settings;
	private readonly TaskCompletionSource _asked = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private int _waiting;

	internal SshHttpConnectForwarding(ISshConnection connection, ISshForwardingListener listener, SshHttpConnectSettings settings)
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
			SshHttpConnectLog.AcceptFailed(_settings.Logger, SshHttpConnectTelemetry.ErrorType(accepting.Exception.InnerException!));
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
				SshHttpConnectLog.TooMany(_settings.Logger, _settings.MaximumPendingClients);
				await client.DisposeAsync().ConfigureAwait(false);

				continue;
			}

			_ = ServeAsync(client, cancellationToken);
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "What one client does, or an authenticator of a consumer, ends that client only.")]
	private async Task ServeAsync(ISshForwardedConnection client, CancellationToken stopped)
	{
		bool waiting = true;

		await using (client.ConfigureAwait(false))
		{
			try
			{
				SshHttpConnectOutcome outcome = await HandshakeAsync(client, stopped).ConfigureAwait(false);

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
					// A successful answer has no content, and no field that would say it had.
					await client.Stream.WriteAsync("HTTP/1.1 200 Connection established\r\n\r\n"u8.ToArray(), stopped).ConfigureAwait(false);
					Interlocked.Decrement(ref _waiting);
					waiting = false;

					SshHttpConnectTelemetry.CountOpen(1);

					try
					{
						if (!outcome.Early.IsEmpty)
						{
							await channel.Stream.WriteAsync(outcome.Early, CancellationToken.None).ConfigureAwait(false);
							await channel.Stream.FlushAsync(CancellationToken.None).ConfigureAwait(false);
						}

						// What is forwarded goes on when the endpoint is disposed, and ends with its connection.
						await SshDuplexRelay
							.RelayAsync(client, channel, Timeout.InfiniteTimeSpan, cancellationToken: CancellationToken.None)
							.ConfigureAwait(false);
					}
					finally
					{
						SshHttpConnectTelemetry.CountOpen(-1);
					}
				}
			}
			catch (Exception failure)
			{
				SshHttpConnectLog.Dropped(_settings.Logger, SshHttpConnectTelemetry.ErrorType(failure));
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

	// The time covers the whole request and the authentication, a client that does not read included.
	private async Task<SshHttpConnectOutcome> HandshakeAsync(ISshForwardedConnection client, CancellationToken stopped)
	{
		using CancellationTokenSource limit = new(_settings.HandshakeTimeout, _settings.TimeProvider);
		using CancellationTokenSource either = CancellationTokenSource.CreateLinkedTokenSource(limit.Token, stopped);

		try
		{
			// An authenticator of a consumer that does not look at its token is given up with the rest.
			return await SshHttpConnectHandshake
				.ReadAsync(client.Stream, _settings, either.Token)
				.WaitAsync(either.Token)
				.ConfigureAwait(false);
		}
		catch (OperationCanceledException exception) when (limit.IsCancellationRequested && !stopped.IsCancellationRequested)
		{
			throw new TimeoutException("The HTTP CONNECT handshake did not finish in time.", exception);
		}
	}

	private async Task RefuseAsync(ISshForwardedConnection client, SshHttpConnectOutcome outcome)
	{
		if (outcome.Unauthenticated)
		{
			SshHttpConnectLog.NotAuthenticated(_settings.Logger);
		}

		// The client closed before it sent a request, so there is nothing to answer.
		if (outcome.Status == 0)
		{
			return;
		}

		SshHttpConnectTelemetry.CountAnswer(outcome.Status);
		SshHttpConnectLog.Refused(_settings.Logger, outcome.Status);

		using CancellationTokenSource limit = new(CloseLimit, _settings.TimeProvider);
		await client.Stream.WriteAsync(Answer(outcome.Status, outcome.Challenge), limit.Token).ConfigureAwait(false);
		await CloseAsync(client, limit.Token).ConfigureAwait(false);
	}

	private static byte[] Answer(int status, string? challenge)
	{
		(string reason, string? field) = status switch
		{
			400 => ("Bad Request", null),
			403 => ("Forbidden", null),
			405 => ("Method Not Allowed", "Allow: CONNECT"),
			407 => ("Proxy Authentication Required", $"Proxy-Authenticate: {challenge}"),
			431 => ("Request Header Fields Too Large", null),
			502 => ("Bad Gateway", null),
			503 => ("Service Unavailable", null),
			505 => ("HTTP Version Not Supported", null),
			_ => ("Internal Server Error", (string?)null),
		};
		string extra = field is null ? string.Empty : field + "\r\n";

		return Encoding.ASCII.GetBytes($"HTTP/1.1 {status} {reason}\r\n{extra}Content-Length: 0\r\nConnection: close\r\n\r\n");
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
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever stops the open is answered with a status.")]
	private async Task<ISshChannel?> OpenAsync(
		ISshForwardedConnection client,
		SshForwardingEndpoint target,
		CancellationToken stopped)
	{
		using Activity? span = SshHttpConnectTelemetry.StartOpen();
		int status;

		try
		{
			// The channel itself, so that the relay sees it close.
			SshTcpForwardingProtocol protocol = new();
			SshForwardingOpen open = new(target, client.Originator ?? new SshForwardingEndpoint("127.0.0.1", 0));
			ISshChannel channel = await _connection
				.OpenChannelAsync(protocol.DirectChannelType, new SshChannelOptions { Data = protocol.EncodeChannelOpen(open), IsForwarding = true }, stopped)
				.ConfigureAwait(false);
			SshHttpConnectTelemetry.CountAnswer(200);
			SshHttpConnectLog.Forwarded(_settings.Logger);

			return channel;
		}
		catch (Exception failure) when (!stopped.IsCancellationRequested)
		{
			status = (failure as SshChannelOpenException)?.FailureReason switch
			{
				SshChannelOpenFailureReason.AdministrativelyProhibited => 403,
				SshChannelOpenFailureReason.ResourceShortage => 503,
				_ => 502,
			};
			SshHttpConnectTelemetry.Fail(span, failure);
		}

		await RefuseAsync(client, new SshHttpConnectOutcome(status)).ConfigureAwait(false);

		return null;
	}
}
