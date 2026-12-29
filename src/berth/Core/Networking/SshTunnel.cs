#nullable enable

using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

using Renci.SshNet;
using Renci.SshNet.Common;

namespace GoldBull.Berth.Networking;

/// <summary>
/// An SSH connection from this machine to a stand-in, which forwards ports of the stand-in back to this machine.
/// </summary>
internal sealed class SshTunnel : IAsyncDisposable
{
	private static readonly TimeSpan ReadyTimeout = TimeSpan.FromMinutes(2);

	private static readonly TimeSpan ReadyInterval = TimeSpan.FromMilliseconds(500);

	private readonly SshClient _client;

	private readonly List<ForwardedPortRemote> _forwards = [];

	private SshTunnel(SshClient client)
	{
		_client = client;
	}

	/// <summary>
	/// Connects to an SSH server on the loopback address, once it answers, and starts the forwards.
	/// </summary>
	/// <param name="port">The port of the server on this machine.</param>
	/// <param name="password">The password of <c>root</c> on the server.</param>
	/// <param name="forwards">Each port to listen on at the server, with the port of this machine its connections go to.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>The open tunnel.</returns>
	public static async Task<SshTunnel> OpenAsync(int port, string password, IReadOnlyList<(ushort Listen, ushort Target)> forwards, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrEmpty(password);
		ArgumentNullException.ThrowIfNull(forwards);

		SshTunnel tunnel = new(await ConnectAsync(port, password, cancellationToken).ConfigureAwait(false));
		bool started = false;

		try
		{
			foreach ((ushort listen, ushort target) in forwards)
			{
				// The server listens on every address, whatever address it is asked for.
				ForwardedPortRemote forward = new(IPAddress.Any, listen, IPAddress.Loopback, target);
				tunnel._client.AddForwardedPort(forward);
				tunnel._forwards.Add(forward);
				forward.Start();
			}

			started = true;
			return tunnel;
		}
		finally
		{
			if (!started)
			{
				await tunnel.DisposeAsync()
					.ConfigureAwait(false);
			}
		}
	}

	/// <inheritdoc />
	public ValueTask DisposeAsync()
	{
		// Stopping a forward tells the server, which fails when the server is gone. A forward that failed counts as
		// stopped, so the client, which stops those still started, then disposes without sending anything.
		foreach (ForwardedPortRemote forward in _forwards)
		{
			IgnoreLostConnection(forward.Stop);
		}

		IgnoreLostConnection(_client.Dispose);

		foreach (ForwardedPortRemote forward in _forwards)
		{
			forward.Dispose();
		}

		_forwards.Clear();
		return ValueTask.CompletedTask;
	}

	private static void IgnoreLostConnection(Action action)
	{
		try
		{
			action();
		}
		catch (Exception exception) when (exception is SshException or SocketException)
		{
			// The server is gone, and with it everything it was to be told about.
		}
	}

	// The port answers before the server listens, so a connection is tried until one succeeds.
	private static async Task<SshClient> ConnectAsync(int port, string password, CancellationToken cancellationToken)
	{
		long deadline = Environment.TickCount64 + (long)ReadyTimeout.TotalMilliseconds;

		while (true)
		{
			SshClient? client = new(IPAddress.Loopback.ToString(), port, "root", password);

			try
			{
				client.KeepAliveInterval = TimeSpan.FromSeconds(30);

				await client.ConnectAsync(cancellationToken)
					.ConfigureAwait(false);

				SshClient connected = client;
				client = null;
				return connected;
			}
			catch (Exception exception) when (exception is SshException or SocketException && Environment.TickCount64 < deadline)
			{
				await Task.Delay(ReadyInterval, cancellationToken)
					.ConfigureAwait(false);
			}
			finally
			{
				client?.Dispose();
			}
		}
	}
}
