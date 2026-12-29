// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace GoldBull.Workflow.Steps.AzureDevOps;

/// <summary>
/// A server on the loopback address that answers the requests with the replies it was given, in order, repeating the last one, and closes each
/// connection. A <see langword="null"/> reply reads the request and never answers it.
/// </summary>
internal sealed class AzureDevOpsStepsServer : IDisposable
{
	private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
	private readonly CancellationTokenSource _stop = new();
	private readonly ConcurrentQueue<string> _requests = new();
	private readonly ConcurrentQueue<string> _messages = new();
	private readonly string?[] _replies;
	private int _received;

	public AzureDevOpsStepsServer(params string?[] replies)
	{
		_replies = replies;
		_listener.Start();
		_ = AcceptAsync();
	}

	public string Address => $"http://{_listener.LocalEndpoint}/";

	/// <summary>Gets the first line of each request that arrived.</summary>
	public IReadOnlyCollection<string> Requests => _requests;

	/// <summary>Gets each request that arrived, with its headers and its body.</summary>
	public IReadOnlyCollection<string> Messages => _messages;

	/// <summary>Builds a reply with a status, a body and further header lines.</summary>
	public static string Reply(string status, string body, params string[] headers) =>
		$"HTTP/1.1 {status}\r\n" + string.Concat(headers.Select(static header => header + "\r\n"))
		+ string.Create(CultureInfo.InvariantCulture, $"Content-Type: application/json\r\nContent-Length: {Encoding.UTF8.GetByteCount(body)}\r\nConnection: close\r\n\r\n")
		+ body;

	public void Dispose()
	{
		_stop.Cancel();
		_listener.Dispose();
		_stop.Dispose();
	}

	// The whole request is read before the answer: closing with unread bytes resets the connection.
	private static bool IsComplete(string request)
	{
		int end = request.IndexOf("\r\n\r\n", StringComparison.Ordinal);
		if (end < 0)
		{
			return false;
		}

		string head = request[..end];
		if (head.Contains("Transfer-Encoding: chunked", StringComparison.OrdinalIgnoreCase))
		{
			return request.EndsWith("0\r\n\r\n", StringComparison.Ordinal);
		}

		const string LENGTH = "Content-Length:";
		string? length = head.Split("\r\n").FirstOrDefault(static line => line.StartsWith(LENGTH, StringComparison.OrdinalIgnoreCase));
		return length is null || request.Length - end - 4 >= int.Parse(length.AsSpan(LENGTH.Length), CultureInfo.InvariantCulture);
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
		catch (Exception exception) when (exception is OperationCanceledException or SocketException or ObjectDisposedException)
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
				byte[] buffer = new byte[4096];
				List<byte> received = [];
				string request = string.Empty;
				int read;
				while (!IsComplete(request) && (read = await stream.ReadAsync(buffer, stop).ConfigureAwait(false)) > 0)
				{
					received.AddRange(buffer.AsSpan(0, read));

					// One character per byte, so that the length of the text is the length of what arrived
					request = Encoding.Latin1.GetString([.. received]);
				}

				int index = Interlocked.Increment(ref _received) - 1;
				_messages.Enqueue(request);
				_requests.Enqueue(request.Split("\r\n")[0]);
				if (_replies[Math.Min(index, _replies.Length - 1)] is not { } reply)
				{
					await Task.Delay(Timeout.InfiniteTimeSpan, stop).ConfigureAwait(false);
					return;
				}

				await stream.WriteAsync(Encoding.UTF8.GetBytes(reply), stop).ConfigureAwait(false);
			}
			catch (Exception exception) when (exception is OperationCanceledException or SocketException or IOException or ObjectDisposedException)
			{
				// The client gave up or the server is being disposed.
			}
		}
	}
}
