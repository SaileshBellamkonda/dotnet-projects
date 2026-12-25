// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace GoldBull.Connections;

/// <summary>
/// A server on the loopback address that stands for a token endpoint or a proxy: it keeps each request, head and body, answers it and closes the
/// connection.
/// </summary>
internal sealed class TokenServer : IDisposable
{
	private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
	private readonly CancellationTokenSource _stop = new();
	private readonly TaskCompletionSource _arrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private readonly Func<string, int, string> _respond;
	private int _count;

	/// <summary>Initializes a new instance of the <see cref="TokenServer"/> class, which listens at once.</summary>
	/// <param name="respond">Builds the response from the request and its 1-based number; a token by default.</param>
	public TokenServer(Func<string, int, string>? respond = null)
	{
		_respond = respond ?? (static (_, number) => Token(number));
		_listener.Start();
		_ = AcceptAsync();
	}

	public Uri Address => new($"http://{_listener.LocalEndpoint}/token");

	public ConcurrentQueue<string> Requests { get; } = new();

	/// <summary>Completes when the first request has been read.</summary>
	public Task Arrived => _arrived.Task;

	/// <summary>Gets or sets what a response waits for before it is written.</summary>
	public Task Hold { get; set; } = Task.CompletedTask;

	public static string Response(string status, string body = "", params string[] headers) =>
		$"HTTP/1.1 {status}\r\n" + string.Concat(headers.Select(static header => header + "\r\n"))
		+ string.Create(CultureInfo.InvariantCulture, $"Content-Type: application/json\r\nContent-Length: {Encoding.UTF8.GetByteCount(body)}\r\nConnection: close\r\n\r\n")
		+ body;

	public static string Token(int number, string value = "t", string? refreshToken = null, params string[] headers) => Response(
		"200 OK",
		string.Create(CultureInfo.InvariantCulture, $$"""{"access_token":"{{value}}{{number}}","token_type":"Bearer","expires_in":3600{{(refreshToken is null ? string.Empty : $",\"refresh_token\":\"{refreshToken}{number}\"")}}}"""),
		headers);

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
			try
			{
				NetworkStream stream = client.GetStream();
				string request = await ReadRequestAsync(stream, stop).ConfigureAwait(false);
				Requests.Enqueue(request);
				int number = Interlocked.Increment(ref _count);
				_ = _arrived.TrySetResult();
				await Hold.WaitAsync(stop).ConfigureAwait(false);
				await stream.WriteAsync(Encoding.UTF8.GetBytes(_respond(request, number)), stop).ConfigureAwait(false);
			}
			catch (Exception ex) when (ex is IOException or OperationCanceledException or SocketException)
			{
				// The client went away, or the server is being disposed.
			}
		}
	}

	private static async Task<string> ReadRequestAsync(NetworkStream stream, CancellationToken stop)
	{
		const string LENGTH = "Content-Length:";
		byte[] buffer = new byte[16 * 1024];
		int filled = 0;
		while (filled < buffer.Length)
		{
			int read = await stream.ReadAsync(buffer.AsMemory(filled), stop).ConfigureAwait(false);
			if (read == 0)
			{
				break;
			}

			filled += read;
			string text = Encoding.UTF8.GetString(buffer, 0, filled);
			int end = text.IndexOf("\r\n\r\n", StringComparison.Ordinal);
			if (end < 0)
			{
				continue;
			}

			string? header = text[..end].Split("\r\n").FirstOrDefault(static line => line.StartsWith(LENGTH, StringComparison.OrdinalIgnoreCase));
			int body = header is null ? 0 : int.Parse(header.AsSpan(LENGTH.Length), NumberStyles.Integer, CultureInfo.InvariantCulture);
			if (filled >= end + 4 + body)
			{
				return text;
			}
		}

		return Encoding.UTF8.GetString(buffer, 0, filled);
	}
}
