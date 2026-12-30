// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace GoldBull.Workflow.Steps.Connections;

/// <summary>A server on the loopback address that keeps each request, head and body, answers it and closes the connection.</summary>
internal sealed class LoopbackServer : IDisposable
{
	private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
	private readonly CancellationTokenSource _stop = new();
	private readonly Func<string, int, string> _respond;
	private int _count;

	/// <summary>Initializes a new instance of the <see cref="LoopbackServer"/> class, which listens at once.</summary>
	/// <param name="respond">Builds the response from the request and its 1-based number.</param>
	public LoopbackServer(Func<string, int, string> respond)
	{
		_respond = respond;
		_listener.Start();
		_ = AcceptAsync(_stop.Token);
	}

	public Uri Address => new($"http://{_listener.LocalEndpoint}/api/");

	public ConcurrentQueue<string> Requests { get; } = new();

	public static string Response(string status, string body = "", params string[] headers) =>
		$"HTTP/1.1 {status}\r\n" + string.Concat(headers.Select(static header => header + "\r\n"))
		+ string.Create(CultureInfo.InvariantCulture, $"Content-Type: application/json\r\nContent-Length: {Encoding.UTF8.GetByteCount(body)}\r\nConnection: close\r\n\r\n")
		+ body;

	public void Dispose()
	{
		_stop.Cancel();
		_listener.Dispose();
		_stop.Dispose();
	}

	private async Task AcceptAsync(CancellationToken stop)
	{
		try
		{
			while (!stop.IsCancellationRequested)
			{
				_ = ServeAsync(await _listener.AcceptTcpClientAsync(stop).ConfigureAwait(false), stop);
			}
		}
		catch (Exception exception) when (exception is OperationCanceledException or SocketException or ObjectDisposedException)
		{
			// The server is being disposed
		}
	}

	private async Task ServeAsync(TcpClient client, CancellationToken stop)
	{
		using (client)
		{
			try
			{
				NetworkStream stream = client.GetStream();
				using MemoryStream read = new();
				byte[] buffer = new byte[8192];
				while (true)
				{
					int count = await stream.ReadAsync(buffer, stop).ConfigureAwait(false);
					if (count == 0)
					{
						return;
					}

					await read.WriteAsync(buffer.AsMemory(0, count), stop).ConfigureAwait(false);
					if (Complete(read.ToArray()))
					{
						break;
					}
				}

				string request = Encoding.UTF8.GetString(read.ToArray());
				Requests.Enqueue(request);
				string response = _respond(request, Interlocked.Increment(ref _count));
				await stream.WriteAsync(Encoding.UTF8.GetBytes(response), stop).ConfigureAwait(false);
			}
			catch (Exception exception) when (exception is OperationCanceledException or IOException or SocketException)
			{
				// The client gave up or the server is being disposed
			}
		}
	}

	// The head has ended and as many bytes follow as it announces
	private static bool Complete(byte[] read)
	{
		int end = read.AsSpan().IndexOf("\r\n\r\n"u8);
		if (end < 0)
		{
			return false;
		}

		string? length = Encoding.ASCII.GetString(read, 0, end).Split("\r\n")
			.FirstOrDefault(static line => line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase));
		return read.Length - end - 4 >= (length is null ? 0 : int.Parse(length.AsSpan(15), CultureInfo.InvariantCulture));
	}
}
