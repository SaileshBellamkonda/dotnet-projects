// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: none (GoldBull design).

using System.Net;
using System.Net.Sockets;
using System.Text;

namespace GoldBull.Ssh.Tunnels.HttpConnect.Doubles;

/// <summary>A client of the endpoint that sends whatever it is told to, well formed or not.</summary>
internal sealed class RawClient : IDisposable
{
	private readonly TcpClient _client;
	private readonly NetworkStream _stream;

	private RawClient(TcpClient client)
	{
		_client = client;
		_stream = client.GetStream();
	}

	public static async Task<RawClient> DialAsync(int port, CancellationToken cancellationToken)
	{
		TcpClient client = new(AddressFamily.InterNetwork) { NoDelay = true };
		await client.ConnectAsync(IPAddress.Loopback, port, cancellationToken);

		return new RawClient(client);
	}

	public async Task SendAsync(string text, CancellationToken cancellationToken) =>
		await _stream.WriteAsync(Encoding.Latin1.GetBytes(text), cancellationToken);

	/// <summary>Reads up to the empty line that ends a header section, or to the close; gives what came.</summary>
	public async Task<string> ReadHeaderAsync(CancellationToken cancellationToken)
	{
		StringBuilder header = new();
		byte[] octet = new byte[1];

		try
		{
			while (!header.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal) && await _stream.ReadAsync(octet, cancellationToken) > 0)
			{
				header.Append((char)octet[0]);
			}
		}
		catch (IOException)
		{
			// A reset is a close too.
		}

		return header.ToString();
	}

	public async Task<string> ReadTextAsync(int length, CancellationToken cancellationToken)
	{
		byte[] data = new byte[length];
		await _stream.ReadExactlyAsync(data, cancellationToken);

		return Encoding.Latin1.GetString(data);
	}

	/// <summary>Reads until the endpoint closes and gives how many octets came before that.</summary>
	public async Task<int> ReadToCloseAsync(CancellationToken cancellationToken)
	{
		byte[] buffer = new byte[256];
		int total = 0;

		try
		{
			int read;

			while ((read = await _stream.ReadAsync(buffer, cancellationToken)) > 0)
			{
				total += read;
			}
		}
		catch (IOException)
		{
			// A reset is a close too.
		}

		return total;
	}

	public void EndWrites() => _client.Client.Shutdown(SocketShutdown.Send);

	public void Dispose()
	{
		_stream.Dispose();
		_client.Dispose();
	}
}
