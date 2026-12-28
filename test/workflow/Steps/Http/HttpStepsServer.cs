// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Sockets;
using System.Text;

namespace GoldBull.Workflow.Steps.Http;

/// <summary>A server on the loopback address that answers every request with the same bytes and closes the connection.</summary>
internal sealed class HttpStepsServer : IDisposable
{
	private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
	private readonly CancellationTokenSource _stop = new();
	private readonly string _response;
	private int _requests;

	public HttpStepsServer(string response)
	{
		_response = response;
		_listener.Start();
		_ = AcceptAsync();
	}

	public string Address => $"http://{_listener.LocalEndpoint}/";

	/// <summary>Gets the number of connections that reached the server.</summary>
	public int Requests => Volatile.Read(ref _requests);

	/// <summary>Builds a response with a status, a body and further header lines.</summary>
	public static string Response(string status, string contentType, string body, params string[] headers) =>
		$"HTTP/1.1 {status}\r\n" + string.Concat(headers.Select(static header => header + "\r\n"))
		+ string.Create(CultureInfo.InvariantCulture, $"Content-Type: {contentType}\r\nContent-Length: {Encoding.UTF8.GetByteCount(body)}\r\nConnection: close\r\n\r\n")
		+ body;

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
				using TcpClient client = await _listener.AcceptTcpClientAsync(stop).ConfigureAwait(false);
				_ = Interlocked.Increment(ref _requests);
				NetworkStream stream = client.GetStream();
				byte[] buffer = new byte[16 * 1024];
				_ = await stream.ReadAsync(buffer, stop).ConfigureAwait(false);
				await stream.WriteAsync(Encoding.UTF8.GetBytes(_response), stop).ConfigureAwait(false);
			}
		}
		catch (Exception exception) when (exception is OperationCanceledException or SocketException or IOException or ObjectDisposedException)
		{
			// The server is being disposed.
		}
	}
}
