// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Sockets;

namespace GoldBull.Workflow.Steps.Ldap;

/// <summary>Stands between the client and the server and keeps what the client sends, as somebody on the network would.</summary>
internal sealed class RecordingProxy : IDisposable
{
	private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
	private readonly CancellationTokenSource _stop = new();
	private readonly MemoryStream _sent = new();
	private readonly Lock _gate = new();

	public RecordingProxy(string host, int port)
	{
		_listener.Start();
		_ = RunAsync(host, port);
	}

	public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

	public byte[] Sent
	{
		get
		{
			lock (_gate)
			{
				return _sent.ToArray();
			}
		}
	}

	public void Dispose()
	{
		_stop.Cancel();
		_listener.Dispose();
		_stop.Dispose();
		lock (_gate)
		{
			// What was kept can still be read
			_sent.Dispose();
		}
	}

	private async Task RunAsync(string host, int port)
	{
		CancellationToken token = _stop.Token;
		try
		{
			while (!token.IsCancellationRequested)
			{
				TcpClient client = await _listener.AcceptTcpClientAsync(token).ConfigureAwait(false);
				_ = ForwardAsync(client, host, port, token);
			}
		}
		catch (Exception exception) when (exception is OperationCanceledException or SocketException or ObjectDisposedException)
		{
			// The proxy is being disposed
		}
	}

	[SuppressMessage("Reliability", "CA2025:Ensure tasks using IDisposable instances complete before the instances are disposed", Justification = "The copy of the answers is awaited.")]
	private async Task ForwardAsync(TcpClient client, string host, int port, CancellationToken token)
	{
		using (client)
		using (TcpClient server = new())
		{
			try
			{
				await server.ConnectAsync(host, port, token).ConfigureAwait(false);
				NetworkStream from = client.GetStream();
				NetworkStream to = server.GetStream();
				// Awaited below, before the streams are disposed
				Task answers = to.CopyToAsync(from, token);
				byte[] buffer = new byte[4096];
				int read;
				while ((read = await from.ReadAsync(buffer, token).ConfigureAwait(false)) > 0)
				{
					lock (_gate)
					{
						_sent.Write(buffer.AsSpan(0, read));
					}

					await to.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
				}

				await answers.ConfigureAwait(false);
			}
			catch (Exception exception) when (exception is OperationCanceledException or IOException or SocketException or ObjectDisposedException)
			{
				// One side hung up or the proxy is being disposed
			}
		}
	}
}
