// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Net;
using System.Text;

namespace GoldBull.Ssh.Carriers.Proxy.Doubles;

/// <summary>
/// The way to a proxy that the test speaks for: every connect is recorded, and the test takes the proxy's end of it.
/// </summary>
internal sealed class ScriptedProxy : ISshCarrierConnector
{
	public const string HOST = "proxy.example";

	private readonly InMemoryCarrierConnector _connector = new();

	/// <summary>Gets the address of every connect.</summary>
	public ConcurrentQueue<EndPoint> Targets { get; } = new();

	public static DnsEndPoint Address => new(HOST, 3128);

	public ValueTask<ISshCarrier> ConnectAsync(EndPoint target, CancellationToken cancellationToken = default)
	{
		Targets.Enqueue(target);

		return _connector.ConnectAsync(target, cancellationToken);
	}

	public ValueTask<InMemoryCarrier> AcceptAsync(CancellationToken cancellationToken) => _connector.AcceptAsync(cancellationToken);
}

/// <summary>A proxy that cannot be reached.</summary>
internal sealed class UnreachableProxy(Exception? failure = null) : ISshCarrierConnector
{
	public ConcurrentQueue<EndPoint> Targets { get; } = new();

	public ValueTask<ISshCarrier> ConnectAsync(EndPoint target, CancellationToken cancellationToken = default)
	{
		Targets.Enqueue(target);

		throw failure ?? new IOException("Nothing listens there.");
	}
}

/// <summary>What a test says and reads on a proxy's end of a carrier.</summary>
internal static class ProxyWire
{
	public static async Task SendAsync(this ISshCarrier carrier, string text, CancellationToken cancellationToken) =>
		await carrier.SendAsync(Encoding.ASCII.GetBytes(text), cancellationToken);

	public static async Task SendAsync(this ISshCarrier carrier, byte[] data, CancellationToken cancellationToken)
	{
		await carrier.Stream.WriteAsync(data, cancellationToken);
		await carrier.Stream.FlushAsync(cancellationToken);
	}

	public static async Task<byte[]> ReadAsync(this ISshCarrier carrier, int count, CancellationToken cancellationToken)
	{
		byte[] data = new byte[count];
		await carrier.Stream.ReadExactlyAsync(data, cancellationToken);

		return data;
	}

	public static async Task<string> ReadTextAsync(this ISshCarrier carrier, int count, CancellationToken cancellationToken) =>
		Encoding.ASCII.GetString(await carrier.ReadAsync(count, cancellationToken));

	/// <summary>Reads one HTTP request up to its empty line; empty when the client closed instead.</summary>
	public static async Task<string> ReadRequestAsync(this ISshCarrier carrier, CancellationToken cancellationToken)
	{
		StringBuilder request = new();
		byte[] octet = new byte[1];

		while (!request.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal) && await carrier.Stream.ReadAsync(octet, cancellationToken) > 0)
		{
			request.Append((char)octet[0]);
		}

		return request.ToString();
	}

	/// <summary>Reads what is left until the client closes.</summary>
	public static async Task<byte[]> ReadToCloseAsync(this ISshCarrier carrier, CancellationToken cancellationToken)
	{
		using MemoryStream rest = new();

		try
		{
			await carrier.Stream.CopyToAsync(rest, cancellationToken);
		}
		catch (IOException)
		{
			// A carrier the client broke is closed too.
		}

		return rest.ToArray();
	}

	/// <summary>Reads the greeting of a SOCKS5 client and returns the methods it offers.</summary>
	public static async Task<byte[]> ReadGreetingAsync(this ISshCarrier carrier, CancellationToken cancellationToken)
	{
		byte[] head = await carrier.ReadAsync(2, cancellationToken);
		Assert.Equal(5, head[0]);

		return await carrier.ReadAsync(head[1], cancellationToken);
	}

	/// <summary>Reads a SOCKS5 CONNECT by name and returns the host and port asked for.</summary>
	public static async Task<(string Host, int Port)> ReadConnectByNameAsync(this ISshCarrier carrier, CancellationToken cancellationToken)
	{
		Assert.Equal([5, 1, 0, 3], await carrier.ReadAsync(4, cancellationToken));
		byte[] length = await carrier.ReadAsync(1, cancellationToken);
		string host = await carrier.ReadTextAsync(length[0], cancellationToken);
		byte[] port = await carrier.ReadAsync(2, cancellationToken);

		return (host, (port[0] << 8) | port[1]);
	}

	/// <summary>Writes a SOCKS5 reply with an all-zero IPv4 bound address.</summary>
	public static Task SendReplyAsync(this ISshCarrier carrier, byte reply, CancellationToken cancellationToken) =>
		carrier.SendAsync([5, reply, 0, 1, 0, 0, 0, 0, 0, 0], cancellationToken);
}
