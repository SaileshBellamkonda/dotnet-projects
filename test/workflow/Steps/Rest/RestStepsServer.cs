// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace GoldBull.Workflow.Steps.Rest;

/// <summary>A request that reached the server.</summary>
internal sealed record ServedRequest(string Method, string Target, string Head, string Body);

/// <summary>A server on the loopback address that answers as the test says and closes the connection; a <see langword="null"/> answer closes it without one.</summary>
internal sealed class RestStepsServer : IDisposable
{
	private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
	private readonly CancellationTokenSource _stop = new();

	public RestStepsServer()
	{
		_listener.Start();
		_ = AcceptAsync();
	}

	public string Address => $"http://{_listener.LocalEndpoint}/";

	public Func<ServedRequest, string?> Respond { get; set; } = static _ => Response("200 OK", "application/json", "{}");

	/// <summary>Gets or sets the wait before each answer.</summary>
	public TimeSpan Delay { get; set; }

	public ConcurrentQueue<ServedRequest> Requests { get; } = new();

	public static string Response(string status, string contentType, string body, params string[] headers) =>
		$"HTTP/1.1 {status}\r\n" + string.Concat(headers.Select(static header => header + "\r\n"))
		+ string.Create(CultureInfo.InvariantCulture, $"Content-Type: {contentType}\r\nContent-Length: {Encoding.UTF8.GetByteCount(body)}\r\nConnection: close\r\n\r\n")
		+ body;

	public static string Answer(string body, string status = "200 OK", params string[] headers) => Response(status, "application/json", body, headers);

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
				TcpClient client = await _listener.AcceptTcpClientAsync(stop).ConfigureAwait(false);
				_ = ServeAsync(client, stop);
			}
		}
		catch (Exception exception) when (exception is OperationCanceledException or SocketException or IOException or ObjectDisposedException)
		{
			// The server is being disposed.
		}
	}

	private async Task ServeAsync(TcpClient client, CancellationToken stop)
	{
		using (client)
		{
			try
			{
				NetworkStream stream = client.GetStream();
				ServedRequest request = await ReadAsync(stream, stop).ConfigureAwait(false);
				Requests.Enqueue(request);
				await Task.Delay(Delay, stop).ConfigureAwait(false);
				if (Respond(request) is { } response)
				{
					await stream.WriteAsync(Encoding.UTF8.GetBytes(response), stop).ConfigureAwait(false);
				}
			}
			catch (Exception exception) when (exception is OperationCanceledException or SocketException or IOException or ObjectDisposedException)
			{
				// The client gave up, or the server is being disposed.
			}
		}
	}

	private static async Task<ServedRequest> ReadAsync(NetworkStream stream, CancellationToken stop)
	{
		MemoryStream received = new();
		await using ConfiguredAsyncDisposable receivedRelease = received.ConfigureAwait(true);
		byte[] buffer = new byte[16 * 1024];
		while (true)
		{
			int read = await stream.ReadAsync(buffer, stop).ConfigureAwait(false);
			if (read == 0)
			{
				throw new IOException("The request ended early.");
			}

			await received.WriteAsync(buffer.AsMemory(0, read), stop).ConfigureAwait(false);
			string text = Encoding.UTF8.GetString(received.ToArray());
			int end = text.IndexOf("\r\n\r\n", StringComparison.Ordinal);
			if (end < 0)
			{
				continue;
			}

			string head = text[..end];
			string body = text[(end + 4)..];
			int length = head.Split("\r\n")
				.Where(line => line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
				.Select(line => int.Parse(line.AsSpan(15).Trim(), CultureInfo.InvariantCulture))
				.FirstOrDefault();
			if (Encoding.UTF8.GetByteCount(body) < length)
			{
				continue;
			}

			string[] requestLine = head.Split("\r\n")[0].Split(' ');
			return new ServedRequest(requestLine[0], requestLine[1], head, body);
		}
	}
}
