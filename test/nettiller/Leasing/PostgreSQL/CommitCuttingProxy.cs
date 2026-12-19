// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Sockets;

namespace GoldBull.NetTiller.Leasing.PostgreSQL;

/// <summary>
/// Stands between a data source and the server and breaks the connection at its first commit, either before the server is given the commit or after the server has answered it and before the answer is passed on.
/// </summary>
/// <remarks>
/// <para>
/// The connections are not encrypted, so the proxy recognizes the message of the commit. Everything else passes through, the connections that are opened after the break too.
/// </para>
/// </remarks>
internal sealed class CommitCuttingProxy : IAsyncDisposable
{
	private readonly TcpListener _listener = new(IPAddress.Loopback, 0);

	private readonly CancellationTokenSource _stop = new();

	private readonly Lock _gate = new();

	private readonly List<Task> _pumps = [];

	private readonly string _host;

	private readonly int _port;

	private readonly bool _commitReachesTheServer;

	private readonly Task _accepting;

	private int _cuts;

	internal CommitCuttingProxy(string serverConnectionString, bool commitReachesTheServer)
	{
		NpgsqlConnectionStringBuilder server = new(serverConnectionString);
		_host = server.Host!;
		_port = server.Port;
		_commitReachesTheServer = commitReachesTheServer;
		_listener.Start();

		server.Host = IPAddress.Loopback.ToString();
		server.Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
		server.SslMode = SslMode.Disable;
		ConnectionString = server.ConnectionString;
		_accepting = AcceptAsync();
	}

	// "Q", the length of the message and "COMMIT" with its terminator.
	private static ReadOnlySpan<byte> CommitMessage => "Q\0\0\0\vCOMMIT\0"u8;

	/// <summary>Gets the connection string that leads through the proxy.</summary>
	internal string ConnectionString { get; }

	/// <summary>Gets how many connections were broken at their commit.</summary>
	internal int Cuts => Volatile.Read(ref _cuts);

	public async ValueTask DisposeAsync()
	{
		await _stop.CancelAsync();
		_listener.Stop();
		await _accepting;
		Task[] pumps;
		lock (_gate)
		{
			pumps = [.. _pumps];
		}

		await Task.WhenAll(pumps);
		_stop.Dispose();
		_listener.Dispose();
	}

	private async Task AcceptAsync()
	{
		try
		{
			while (true)
			{
				TcpClient client = await _listener.AcceptTcpClientAsync(_stop.Token);
				Task pump = PumpAsync(client);
				lock (_gate)
				{
					_pumps.Add(pump);
				}
			}
		}
		catch (Exception ex) when (ex is OperationCanceledException or SocketException or ObjectDisposedException)
		{
			// The proxy was disposed.
		}
	}

	private async Task PumpAsync(TcpClient client)
	{
		using TcpClient near = client;
		using TcpClient far = new();
		using CancellationTokenSource broken = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
		try
		{
			await far.ConnectAsync(_host, _port, broken.Token);
			NetworkStream fromClient = near.GetStream();
			NetworkStream fromServer = far.GetStream();
			bool answerIsLost = false;

			async Task ToServerAsync()
			{
				byte[] buffer = new byte[16 * 1024];
				int read;
				while ((read = await fromClient.ReadAsync(buffer, broken.Token)) > 0)
				{
					if (buffer.AsSpan(0, read).IndexOf(CommitMessage) >= 0 && Interlocked.CompareExchange(ref _cuts, 1, 0) == 0)
					{
						if (!_commitReachesTheServer)
						{
							return;
						}

						Volatile.Write(ref answerIsLost, true);
					}

					await fromServer.WriteAsync(buffer.AsMemory(0, read), broken.Token);
				}
			}

			async Task ToClientAsync()
			{
				byte[] buffer = new byte[16 * 1024];
				int read;
				while ((read = await fromServer.ReadAsync(buffer, broken.Token)) > 0)
				{
					if (Volatile.Read(ref answerIsLost))
					{
						// The server answered, so the commit is made, and the client is not told.
						return;
					}

					await fromClient.WriteAsync(buffer.AsMemory(0, read), broken.Token);
				}
			}

			Task toServer = ToServerAsync();
			Task toClient = ToClientAsync();
			_ = await Task.WhenAny(toServer, toClient);
			await broken.CancelAsync();
			await Task.WhenAll(toServer, toClient);
		}
		catch (Exception ex) when (ex is OperationCanceledException or IOException or SocketException or ObjectDisposedException)
		{
			// One side closed the connection, or the proxy broke it.
		}
	}
}
