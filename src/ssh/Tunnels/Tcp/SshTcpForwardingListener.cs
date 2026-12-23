// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Sockets;
using System.Threading.Channels;

namespace GoldBull.Ssh.Tunnels.Tcp;

/// <summary>The sockets of one binding, whose connections are taken in the order they come in.</summary>
/// <remarks>Specification: RFC 4254 section 7.1.</remarks>
internal sealed class SshTcpForwardingListener : ISshForwardingListener
{
	// Connections that wait to be taken. Beyond these the system's own queue fills.
	private const int WAITING = 64;

	// After an accept that failed, as it does when the process is out of descriptors.
	private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(100);

	private readonly List<Socket> _sockets;
	private readonly System.Threading.Channels.Channel<Socket> _accepted = System.Threading.Channels.Channel.CreateBounded<Socket>(WAITING);
	private readonly CancellationTokenSource _stop = new();
	private readonly Task _accepting;
	private int _disposed;

	public SshTcpForwardingListener(List<Socket> sockets, SshForwardingEndpoint binding)
	{
		_sockets = sockets;
		Binding = binding;
		CancellationToken stopped = _stop.Token;
		_accepting = Task.WhenAll(sockets.Select(socket => AcceptFromAsync(socket, stopped)));
	}

	public SshForwardingEndpoint Binding { get; }

	public async ValueTask<ISshForwardedConnection> AcceptAsync(CancellationToken cancellationToken = default)
	{
		try
		{
			while (true)
			{
				Socket socket = await _accepted.Reader.ReadAsync(cancellationToken).ConfigureAwait(false);
				ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

				// One that was reset while it waited has no address any more.
				if (RemoteEndPointOf(socket) is IPEndPoint from)
				{
					return new SshTcpForwardedConnection(socket, SshTcpForwardingTelemetry.LISTENER, SshTcpForwardedConnection.Endpoint(from));
				}

				socket.Dispose();
			}
		}
		catch (ChannelClosedException)
		{
			throw new ObjectDisposedException(nameof(SshTcpForwardingListener));
		}
	}

	public async ValueTask DisposeAsync()
	{
		if (Interlocked.Exchange(ref _disposed, 1) != 0)
		{
			return;
		}

		await _stop.CancelAsync().ConfigureAwait(false);
		_sockets.ForEach(static socket => socket.Dispose());
		await _accepting.ConfigureAwait(false);
		_accepted.Writer.TryComplete();

		while (_accepted.Reader.TryRead(out Socket? waiting))
		{
			waiting.Dispose();
		}

		_stop.Dispose();
	}

	private static EndPoint? RemoteEndPointOf(Socket socket)
	{
		try
		{
			return socket.RemoteEndPoint;
		}
		catch (SocketException)
		{
			return null;
		}
	}

	private async Task AcceptFromAsync(Socket listener, CancellationToken cancellationToken)
	{
		while (!cancellationToken.IsCancellationRequested)
		{
			Socket? socket = null;

			try
			{
				socket = await listener.AcceptAsync(cancellationToken).ConfigureAwait(false);
				await _accepted.Writer.WriteAsync(socket, cancellationToken).ConfigureAwait(false);
				socket = null;
			}
			catch (Exception exception) when (exception is OperationCanceledException or ObjectDisposedException)
			{
				break;
			}
			catch (SocketException)
			{
				await Task.Delay(Pause, cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
			}
			finally
			{
				socket?.Dispose();
			}
		}
	}
}
