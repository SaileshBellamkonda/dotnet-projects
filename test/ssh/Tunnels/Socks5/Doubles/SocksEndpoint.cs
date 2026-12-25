// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;

namespace GoldBull.Ssh.Tunnels.Socks5.Doubles;

/// <summary>A local SOCKS5 endpoint over a connection to a server double.</summary>
internal sealed class SocksEndpoint : IAsyncDisposable
{
	private readonly PeerSshServer _server = new();
	private SshSocks5Forwarding? _forwarding;

	public SocksEndpoint() => _server.ChannelHandlers.Add(Channels);

	/// <summary>Gets the server double's handler of the channels the endpoint opens.</summary>
	public ForwardingChannelHandler Channels { get; } = new();

	public SshForwardingEndpoint Binding => _forwarding!.Binding;

	public static async Task<SocksEndpoint> StartAsync(CancellationToken cancellationToken, SshSocks5ForwardingOptions? options = null)
	{
		SocksEndpoint endpoint = new();
		ISshConnection connection = await endpoint.ConnectAsync(cancellationToken);
		endpoint._forwarding = await connection.ForwardDynamicSocks5Async(options, cancellationToken);

		return endpoint;
	}

	/// <summary>Gets the client's end of a connection to the server double.</summary>
	public async Task<ISshConnection> ConnectAsync(CancellationToken cancellationToken) =>
		(await _server.CreatePairAsync(cancellationToken)).Client;

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The dialogue owns the client.")]
	public async Task<SocksDialogue> DialAsync(CancellationToken cancellationToken)
	{
		TcpClient client = new(AddressFamily.InterNetwork) { NoDelay = true };
		await client.ConnectAsync(IPAddress.Loopback, Binding.Port, cancellationToken);

		return new SocksDialogue(client);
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
