// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Sockets;
using System.Text;

namespace GoldBull.Ssh.Tunnels.Socks5.Doubles;

/// <summary>A SOCKS5 client written octet by octet (RFC 1928 and RFC 1929).</summary>
internal sealed class SocksDialogue(TcpClient client) : IDisposable
{
	public const byte CONNECT = 1;
	public const byte IPV4 = 1;
	public const byte NAME = 3;
	public const byte IPV6 = 4;

	/// <summary>Gets or sets whether every octet is sent on its own.</summary>
	public bool Fragmented { get; set; }

	// Taken at once: a socket that has stopped sending no longer counts as connected, and then gives no stream.
	private NetworkStream Stream { get; } = client.GetStream();

	public static byte[] NameAddress(string name) => [(byte)name.Length, .. Encoding.ASCII.GetBytes(name)];

	/// <summary>Writes a request with the port 80.</summary>
	public static byte[] Request(byte command, byte addressType, byte[] address) => [5, command, 0, addressType, .. address, 0, 80];

	public static byte[] ConnectToName(string name) => Request(CONNECT, NAME, NameAddress(name));

	public static byte[] ConnectTo(IPAddress address) =>
		Request(CONNECT, address.AddressFamily == AddressFamily.InterNetwork ? IPV4 : IPV6, address.GetAddressBytes());

	public async Task SendAsync(byte[] data, CancellationToken cancellationToken)
	{
		if (!Fragmented)
		{
			await Stream.WriteAsync(data, cancellationToken);

			return;
		}

		foreach (byte octet in data)
		{
			await Stream.WriteAsync(new[] { octet }, cancellationToken);
			await Task.Delay(TimeSpan.FromMilliseconds(1), cancellationToken);
		}
	}

	public async Task<byte[]> ReadAsync(int count, CancellationToken cancellationToken)
	{
		byte[] data = new byte[count];
		await Stream.ReadExactlyAsync(data, cancellationToken);

		return data;
	}

	/// <summary>Offers methods and returns the one the endpoint chose.</summary>
	public async Task<byte> OfferAsync(byte[] methods, CancellationToken cancellationToken)
	{
		await SendAsync([5, (byte)methods.Length, .. methods], cancellationToken);
		byte[] choice = await ReadAsync(2, cancellationToken);
		Assert.Equal(5, choice[0]);

		return choice[1];
	}

	/// <summary>Sends a request and returns the reply code, having read the whole reply.</summary>
	public async Task<byte> RequestAsync(byte[] request, CancellationToken cancellationToken)
	{
		await SendAsync(request, cancellationToken);
		byte[] head = await ReadAsync(4, cancellationToken);
		Assert.Equal(5, head[0]);
		int address = head[3] switch
		{
			IPV4 => 4,
			IPV6 => 16,
			_ => (await ReadAsync(1, cancellationToken))[0],
		};
		await ReadAsync(address + 2, cancellationToken);

		return head[1];
	}

	public async Task<byte> PasswordAsync(string user, string password, CancellationToken cancellationToken)
	{
		await SendAsync([1, .. NameAddress(user), .. NameAddress(password)], cancellationToken);
		byte[] reply = await ReadAsync(2, cancellationToken);
		Assert.Equal(1, reply[0]);

		return reply[1];
	}

	public async Task AssertEchoAsync(CancellationToken cancellationToken)
	{
		byte[] sent = Encoding.ASCII.GetBytes("through the proxy");
		await SendAsync(sent, cancellationToken);

		Assert.Equal(sent, await ReadAsync(sent.Length, cancellationToken));
	}

	/// <summary>Reads until the endpoint closes and gives how many octets came before that.</summary>
	public async Task<int> ReadToCloseAsync(CancellationToken cancellationToken)
	{
		byte[] buffer = new byte[256];
		int total = 0;

		try
		{
			int read;

			while ((read = await Stream.ReadAsync(buffer, cancellationToken)) > 0)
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

	public async Task AssertClosedWithoutDataAsync(CancellationToken cancellationToken) =>
		Assert.Equal(0, await ReadToCloseAsync(cancellationToken));

	/// <summary>Says that no more will be sent, as a client that gives up in the middle of a message does.</summary>
	public void EndWrites() => client.Client.Shutdown(SocketShutdown.Send);

	public void Dispose() => client.Dispose();
}
