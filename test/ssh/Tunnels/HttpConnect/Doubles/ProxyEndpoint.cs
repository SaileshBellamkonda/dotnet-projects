// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace GoldBull.Ssh.Tunnels.HttpConnect.Doubles;

/// <summary>A local HTTP CONNECT endpoint over a connection to a server double.</summary>
internal sealed class ProxyEndpoint : IAsyncDisposable
{
	private readonly PeerSshServer _server = new();
	private SshHttpConnectForwarding? _forwarding;

	public ProxyEndpoint() => _server.ChannelHandlers.Add(Channels);

	/// <summary>Gets the server double's handler of the channels the endpoint opens.</summary>
	public ForwardingChannelHandler Channels { get; } = new();

	public SshForwardingEndpoint Binding => _forwarding!.Binding;

	public static async Task<ProxyEndpoint> StartAsync(CancellationToken cancellationToken, SshHttpConnectForwardingOptions? options = null)
	{
		ProxyEndpoint endpoint = new();
		ISshConnection connection = await endpoint.ConnectAsync(cancellationToken);
		endpoint._forwarding = await connection.ForwardHttpConnectAsync(options, cancellationToken);

		return endpoint;
	}

	/// <summary>Gets the client's end of a connection to the server double.</summary>
	public async Task<ISshConnection> ConnectAsync(CancellationToken cancellationToken) =>
		(await _server.CreatePairAsync(cancellationToken)).Client;

	/// <summary>Sends a CONNECT on a new connection and reads the header section of the answer.</summary>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The answer owns the client.")]
	public async Task<ProxyAnswer> ConnectToAsync(string target, CancellationToken cancellationToken, string? authorization = null)
	{
		TcpClient client = new(AddressFamily.InterNetwork);
		await client.ConnectAsync(IPAddress.Loopback, Binding.Port, cancellationToken);
		string credentials = authorization is null ? string.Empty : $"Proxy-Authorization: {authorization}\r\n";
		byte[] request = Encoding.ASCII.GetBytes($"CONNECT {target} HTTP/1.1\r\nHost: {target}\r\n{credentials}\r\n");
		await client.GetStream().WriteAsync(request, cancellationToken);
		StringBuilder header = new();
		byte[] octet = new byte[1];

		while (!header.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal) && await client.GetStream().ReadAsync(octet, cancellationToken) > 0)
		{
			header.Append((char)octet[0]);
		}

		return new ProxyAnswer(client, header.ToString());
	}

	public async ValueTask DisposeAsync()
	{
		if (_forwarding is not null)
		{
			await _forwarding.DisposeAsync();
		}

		await _server.DisposeAsync();
	}
}

/// <summary>The answer of the endpoint to one request, with the connection it came on.</summary>
internal sealed class ProxyAnswer(TcpClient client, string header) : IDisposable
{
	public string Header => header;

	public int Status => int.Parse(header.Split(' ')[1], System.Globalization.CultureInfo.InvariantCulture);

	public async Task AssertEchoAsync(CancellationToken cancellationToken)
	{
		byte[] sent = Encoding.ASCII.GetBytes("through the tunnel");
		byte[] received = new byte[sent.Length];
		await client.GetStream().WriteAsync(sent, cancellationToken);
		await client.GetStream().ReadExactlyAsync(received, cancellationToken);

		Assert.Equal(sent, received);
	}

	public void Dispose() => client.Dispose();
}
