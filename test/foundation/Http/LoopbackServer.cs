// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace GoldBull.Http;

// A server on the loopback address that answers each request with the given response and closes the connection. It reads the head of a request and no body.
internal sealed class LoopbackServer : IDisposable
{
	private readonly TcpListener _listener;
	private readonly CancellationTokenSource _stop = new();
	private readonly Func<string, string> _respond;

	public LoopbackServer(Func<string, string>? respond = null, IPAddress? address = null)
	{
		_listener = new TcpListener(address ?? IPAddress.Loopback, 0);
		_respond = respond ?? (static _ => Response("200 OK"));
		_listener.Start();
		_ = AcceptAsync();
	}

	public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

	public Uri Address => new($"http://{_listener.LocalEndpoint}/");

	public ConcurrentQueue<string> Requests { get; } = new();

	public static string Response(string status, params string[] headers) =>
		$"HTTP/1.1 {status}\r\n" + string.Concat(headers.Select(static header => header + "\r\n")) + "Content-Length: 0\r\nConnection: close\r\n\r\n";

	public void Dispose()
	{
		_stop.Cancel();
		_listener.Dispose();
		_stop.Dispose();
	}

	private async Task AcceptAsync()
	{
		CancellationToken stop = _stop.Token;
		try
		{
			while (!stop.IsCancellationRequested)
			{
				_ = ServeAsync(await _listener.AcceptTcpClientAsync(stop).ConfigureAwait(false), stop);
			}
		}
		catch (Exception ex) when (ex is OperationCanceledException or SocketException or ObjectDisposedException)
		{
			// The server is being disposed.
		}
	}

	private async Task ServeAsync(TcpClient client, CancellationToken stop)
	{
		using (client)
		{
			NetworkStream stream = client.GetStream();
			StringBuilder head = new();
			byte[] buffer = new byte[4096];
			while (!head.ToString().Contains("\r\n\r\n", StringComparison.Ordinal))
			{
				int read = await stream.ReadAsync(buffer, stop).ConfigureAwait(false);
				if (read == 0)
				{
					return;
				}

				_ = head.Append(Encoding.ASCII.GetString(buffer, 0, read));
			}

			string request = head.ToString();
			Requests.Enqueue(request);
			await stream.WriteAsync(Encoding.ASCII.GetBytes(_respond(request)), stop).ConfigureAwait(false);
		}
	}
}
