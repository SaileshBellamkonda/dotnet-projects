// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace GoldBull.Workflow.Steps.Entra;

/// <summary>A request as it arrived.</summary>
internal sealed record GraphRequest(string Method, string Path, string Body, string Head);

/// <summary>An answer to send.</summary>
internal sealed record GraphAnswer(int Status, string Body = "", string? Header = null);

/// <summary>A local server that stands for Microsoft Graph.</summary>
internal sealed class FakeGraph : IDisposable
{
	private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
	private readonly CancellationTokenSource _stop = new();
	private bool _disposed;

	public FakeGraph()
	{
		_listener.Start();
		_ = AcceptAsync(_stop.Token);
	}

	public string Address => $"http://{_listener.LocalEndpoint}/v1.0/";

	public ConcurrentQueue<GraphRequest> Requests { get; } = new();

	/// <summary>Gets or sets what answers a request.</summary>
	public Func<GraphRequest, GraphAnswer> Answer { get; set; } = static _ => new GraphAnswer(404, """{"error":{"code":"Request_ResourceNotFound","message":"none"}}""");

	public void Dispose()
	{
		if (_disposed)
		{
			return;
		}

		_disposed = true;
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
				TcpClient client = await _listener.AcceptTcpClientAsync(stop).ConfigureAwait(false);
				_ = ServeAsync(client, stop);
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
				byte[] buffer = new byte[4096];
				List<byte> received = [];
				string text = string.Empty;
				int read;
				while (!IsComplete(text) && (read = await stream.ReadAsync(buffer, stop).ConfigureAwait(false)) > 0)
				{
					received.AddRange(buffer.AsSpan(0, read));
					text = Encoding.Latin1.GetString([.. received]);
				}

				int end = text.IndexOf("\r\n\r\n", StringComparison.Ordinal);
				string[] line = text.Split(' ', 3);
				GraphRequest request = new(line[0], line[1], Encoding.UTF8.GetString(Encoding.Latin1.GetBytes(text[(end + 4)..])), text[..end]);
				Requests.Enqueue(request);
				GraphAnswer answer = Answer(request);
				string header = answer.Header is null ? string.Empty : answer.Header + "\r\n";
				byte[] reply = Encoding.UTF8.GetBytes(string.Create(
					CultureInfo.InvariantCulture,
					$"HTTP/1.1 {answer.Status} X\r\n{header}Content-Type: application/json\r\nContent-Length: {Encoding.UTF8.GetByteCount(answer.Body)}\r\nConnection: close\r\n\r\n{answer.Body}"));
				await stream.WriteAsync(reply, stop).ConfigureAwait(false);
			}
			catch (Exception exception) when (exception is OperationCanceledException or IOException or SocketException)
			{
				// The client gave up or the server is being disposed
			}
		}
	}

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
}
