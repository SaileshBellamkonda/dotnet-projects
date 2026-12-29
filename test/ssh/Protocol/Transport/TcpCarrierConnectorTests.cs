// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;

namespace GoldBull.Ssh.Protocol.Transport;

/// <summary>The built-in carrier: a TCP connection, and what its stream says when the connection ends.</summary>
/// <remarks>Specification: RFC 4253 section 4.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TcpCarrierConnectorTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly SshTcpCarrierConnector _connector = new();

	public TcpCarrierConnectorTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-CONNECT-001")]
	public async Task AddressOrName_CarriesBytesBothWays_AndEndOfFile(bool byName)
	{
		using Socket listener = Listen();
		int port = ((IPEndPoint)listener.LocalEndPoint!).Port;
		EndPoint target = byName ? new DnsEndPoint("localhost", port) : new IPEndPoint(IPAddress.Loopback, port);

		await using ISshCarrier carrier = await _connector.ConnectAsync(target, Token);
		using Socket accepted = await listener.AcceptAsync(Token);

		await carrier.Stream.WriteAsync(new byte[] { 1 }, Token);
		byte[] received = new byte[1];
		Assert.Equal(1, await accepted.ReceiveAsync(received, Token));
		Assert.Equal(1, received[0]);

		Assert.Equal(1, await accepted.SendAsync(new byte[] { 2 }, Token));
		await carrier.Stream.ReadExactlyAsync(received, Token);
		Assert.Equal(2, received[0]);

		Assert.Equal(accepted.LocalEndPoint, Unmapped(carrier.RemoteEndPoint));
		Assert.Equal(accepted.RemoteEndPoint, Unmapped(carrier.LocalEndPoint));

		await carrier.CompleteWritesAsync(Token);
		Assert.Equal(0, await accepted.ReceiveAsync(received, Token));
	}

	[Fact]
	[Trait("Case", "TC-CONNECT-004")]
	public async Task NothingListening_IsATcpFailure()
	{
		using Socket taken = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
		taken.Bind(new IPEndPoint(IPAddress.Loopback, 0));

		SshCarrierException failure = await Assert.ThrowsAsync<SshCarrierException>(
			() => _connector.ConnectAsync(taken.LocalEndPoint!, Token).AsTask());

		Assert.Equal(SshTcpCarrierConnector.LAYER_NAME, failure.Layer);
		Assert.IsType<SocketException>(failure.InnerException);
	}

	[Fact]
	[Trait("Case", "TC-CONNECT-004")]
	public async Task TargetOfAnotherKind_IsATcpFailure()
	{
		SshCarrierException failure = await Assert.ThrowsAsync<SshCarrierException>(
			() => _connector.ConnectAsync(new UnixDomainSocketEndPoint("agent.sock"), Token).AsTask());

		Assert.Equal(SshTcpCarrierConnector.LAYER_NAME, failure.Layer);
		await Assert.ThrowsAsync<ArgumentNullException>(() => _connector.ConnectAsync(null!, Token).AsTask());
	}

	[Fact]
	[Trait("Case", "TC-CONNECT-004")]
	public async Task CancelledConnect_StaysACancellation()
	{
		using Socket listener = Listen();

		await Assert.ThrowsAnyAsync<OperationCanceledException>(
			() => _connector.ConnectAsync(listener.LocalEndPoint!, new CancellationToken(canceled: true)).AsTask());
	}

	[Fact]
	[Trait("Case", "TC-CARRIER-003")]
	public async Task ResetConnection_IsADisconnect()
	{
		using Socket listener = Listen();
		await using ISshCarrier carrier = await _connector.ConnectAsync(listener.LocalEndPoint!, Token);

		using (Socket accepted = await listener.AcceptAsync(Token))
		{
			// No linger: the close resets the connection instead of ending it.
			accepted.LingerState = new LingerOption(enable: true, seconds: 0);
		}

		SshDisconnectedException lost = await Assert.ThrowsAsync<SshDisconnectedException>(
			() => carrier.Stream.ReadAsync(new byte[1], Token).AsTask());

		Assert.Equal(SshDisconnectReason.ConnectionLost, lost.DisconnectReason);
	}

	[Fact]
	[Trait("Case", "TC-CARRIER-003")]
	public async Task DisposedCarrier_RefusesFurtherUse()
	{
		using Socket listener = Listen();
		ISshCarrier carrier = await _connector.ConnectAsync(listener.LocalEndPoint!, Token);
		using Socket accepted = await listener.AcceptAsync(Token);
		Stream stream = carrier.Stream;

		await carrier.DisposeAsync();
		await carrier.DisposeAsync();

		await Assert.ThrowsAsync<ObjectDisposedException>(() => stream.ReadAsync(new byte[1], Token).AsTask());
		await Assert.ThrowsAsync<ObjectDisposedException>(() => stream.WriteAsync(new byte[1], Token).AsTask());
		await Assert.ThrowsAsync<ObjectDisposedException>(() => carrier.CompleteWritesAsync(Token).AsTask());
		Assert.Equal(0, await accepted.ReceiveAsync(new byte[1], Token));
	}

	public void Dispose() => _timeout.Dispose();

	// A name is connected over a socket of both families, which writes an IPv4 address in its IPv6 form.
	private static IPEndPoint Unmapped(EndPoint? endpoint)
	{
		IPEndPoint address = Assert.IsType<IPEndPoint>(endpoint);

		return address.Address.IsIPv4MappedToIPv6 ? new IPEndPoint(address.Address.MapToIPv4(), address.Port) : address;
	}

	private static Socket Listen()
	{
		Socket listener = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
		listener.Bind(new IPEndPoint(IPAddress.Loopback, 0));
		listener.Listen();

		return listener;
	}
}
