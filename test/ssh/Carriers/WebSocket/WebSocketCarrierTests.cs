// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;

using GoldBull.Ssh.Carriers.WebSocket.Doubles;

using RawSocket = System.Net.WebSockets.WebSocket;

namespace GoldBull.Ssh.Carriers.WebSocket;

/// <summary>
/// SSH bytes in the binary messages of a WebSocket.
/// </summary>
/// <remarks>Specification: RFC 6455 sections 4, 5, 7 and 10.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The carriers and connections own what they are given.")]
public sealed partial class WebSocketCarrierTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public WebSocketCarrierTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	[Fact]
	[Trait("Case", "TC-CARRIER-012")]
	public async Task MessagesThatSplitAndJoinPackets_CarryAFullSession()
	{
		await using PeerSshServer server = new();
		server.ChannelHandlers.Add(new ForwardingChannelHandler());
		int port = FreePort();
		using HttpListener listener = new();
		listener.Prefixes.Add(string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{port}/ssh/"));
		listener.Start();
		SshWebSocketCarrierConnector connector = new(new SshWebSocketClientOptions
		{
			Address = new Uri(string.Create(CultureInfo.InvariantCulture, $"ws://127.0.0.1:{port}/ssh/")),
		});

		Task<ISshCarrier> connect = connector.ConnectAsync(new DnsEndPoint(PeerSshServer.HOST, 22), Token).AsTask();
		HttpListenerContext context = await listener.GetContextAsync().WaitAsync(Token);
		HttpListenerWebSocketContext accepted = await context.AcceptWebSocketAsync(subProtocol: context.Request.Headers["Sec-WebSocket-Protocol"]);
		(InMemoryCarrier near, InMemoryCarrier far) = InMemoryCarrier.CreatePair();
		WebSocketRelay.Start(accepted.WebSocket, near, fragmented: false, Token);

		await AssertSessionAsync(server, await connect, far);
	}

	[Fact]
	[Trait("Case", "TC-CARRIER-013")]
	public async Task FragmentedMessages_CarryAFullSession()
	{
		await using PeerSshServer server = new();
		server.ChannelHandlers.Add(new ForwardingChannelHandler());
		(SshWebSocketCarrier carrier, RawSocket peer) = Open();
		(InMemoryCarrier near, InMemoryCarrier far) = InMemoryCarrier.CreatePair();
		WebSocketRelay.Start(peer, near, fragmented: true, Token);

		await AssertSessionAsync(server, carrier, far);
	}

	[Fact]
	[Trait("Case", "TC-CARRIER-014")]
	public async Task TextMessage_ClosesTheCarrier()
	{
		(SshWebSocketCarrier carrier, RawSocket peer) = Open();
		await using SshWebSocketCarrier owned = carrier;
		Task<ValueWebSocketReceiveResult> received = peer.ReceiveAsync(new byte[256].AsMemory(), Token).AsTask();

		await peer.SendAsync(Encoding.ASCII.GetBytes("SSH-2.0-text"), WebSocketMessageType.Text, endOfMessage: true, Token);

		await Assert.ThrowsAnyAsync<IOException>(() => carrier.Stream.ReadAsync(new byte[64], Token).AsTask());
		Assert.Equal(WebSocketMessageType.Close, (await received).MessageType);
		Assert.Equal(WebSocketCloseStatus.InvalidMessageType, peer.CloseStatus);

		// It stays failed: what the peer sent is never read as SSH.
		await Assert.ThrowsAnyAsync<IOException>(() => carrier.Stream.ReadAsync(new byte[64], Token).AsTask());
	}

	[Fact]
	[Trait("Case", "TC-CARRIER-015")]
	public async Task CloseFrame_EndsTheStream()
	{
		(SshWebSocketCarrier carrier, RawSocket peer) = Open();
		await using SshWebSocketCarrier owned = carrier;
		await peer.SendAsync("last"u8.ToArray(), WebSocketMessageType.Binary, endOfMessage: true, Token);

		await peer.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, statusDescription: null, Token);

		byte[] data = new byte[4];
		await carrier.Stream.ReadExactlyAsync(data, Token);
		Assert.Equal("last"u8.ToArray(), data);
		Assert.Equal(0, await carrier.Stream.ReadAsync(data, Token));
		Assert.Equal(0, await carrier.Stream.ReadAsync(data, Token));

		// The close is answered at once, and nothing can be sent after it.
		Assert.Equal(WebSocketMessageType.Close, (await peer.ReceiveAsync(new byte[16].AsMemory(), Token)).MessageType);
		await Assert.ThrowsAsync<SshDisconnectedException>(() => carrier.Stream.WriteAsync(new byte[1], Token).AsTask());
	}

	// A callback could accept any certificate, so an endpoint with an untrusted one would be served.
	[Fact]
	[Trait("Case", "TC-CARRIER-010")]
	public async Task ValidationCallbackOnTheSocket_IsRefusedBeforeAnythingIsSent()
	{
		using TcpListener listener = new(IPAddress.Loopback, 0);
		listener.Start();
		SshWebSocketCarrierConnector connector = new(new SshWebSocketClientOptions
		{
			Address = new Uri(string.Create(CultureInfo.InvariantCulture, $"wss://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/ssh/")),
			Configure = static socket => socket.RemoteCertificateValidationCallback = static (_, _, _, errors) => errors != SslPolicyErrors.RemoteCertificateNotAvailable,
		});

		await Assert.ThrowsAsync<InvalidOperationException>(
			async () => await connector.ConnectAsync(new DnsEndPoint(PeerSshServer.HOST, 22), Token));

		Assert.False(listener.Pending());
	}

	public void Dispose() => _timeout.Dispose();

	private static int FreePort()
	{
		using TcpListener listener = new(IPAddress.Loopback, 0);
		listener.Start();

		return ((IPEndPoint)listener.LocalEndpoint).Port;
	}

	private static (SshWebSocketCarrier Carrier, RawSocket Peer) Open()
	{
		(InMemoryCarrier client, InMemoryCarrier server) = InMemoryCarrier.CreatePair();
		SshWebSocketCarrier carrier = new(WebSocketRelay.Create(client.Stream, isServer: false));

		return (carrier, WebSocketRelay.Create(server.Stream, isServer: true));
	}

	// The channel echoes more than one packet holds, so data crosses many messages in both directions.
	private async Task AssertSessionAsync(PeerSshServer server, ISshCarrier client, ISshCarrier serverEnd)
	{
		(SshConnection connection, _) = await server.ConnectAsync(client, serverEnd, Token);
		byte[] open = new PeerDataWriter().WriteString("echo").WriteUInt32(7).WriteString("127.0.0.1").WriteUInt32(50000).ToArray();
		await using ISshChannel channel = await connection.OpenChannelAsync("direct-tcpip", new SshChannelOptions { Data = open }, Token);
		byte[] sent = new byte[64 * 1024];
		Array.Fill(sent, (byte)0x5a);
		byte[] received = new byte[sent.Length];

		Task write = channel.Stream.WriteAsync(sent, Token).AsTask();
		await channel.Stream.ReadExactlyAsync(received, Token);
		await write;

		Assert.Equal(sent, received);
	}
}
