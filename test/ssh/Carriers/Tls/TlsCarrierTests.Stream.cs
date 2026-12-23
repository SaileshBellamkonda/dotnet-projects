// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;

using GoldBull.Ssh.Carriers.Tls.Doubles;

namespace GoldBull.Ssh.Carriers.Tls;

/// <content>What the stream of a TLS carrier says when a direction or the connection ends.</content>
public sealed partial class TlsCarrierTests
{
	[Fact]
	[Trait("Case", "TC-CARRIER-003")]
	public async Task CompletedWrites_AreAnEndOfFileAndTheOtherDirectionGoesOn()
	{
		using X509Certificate2 certificate = TestCertificates.Server(_authority);
		(ISshCarrier client, _, Task<ISshCarrier> serve) = await StartAsync(certificate, Options());
		await using ISshCarrier near = client;
		await using ISshCarrier far = await serve;
		byte[] received = new byte[1];

		await near.Stream.WriteAsync(new byte[] { 1 }, Token);
		await near.CompleteWritesAsync(Token);
		await near.CompleteWritesAsync(Token);
		await far.Stream.ReadExactlyAsync(received, Token);
		Assert.Equal(0, await far.Stream.ReadAsync(received, Token));

		await far.Stream.WriteAsync(new byte[] { 2 }, Token);
		await near.Stream.ReadExactlyAsync(received, Token);
		Assert.Equal(2, received[0]);

		await far.CompleteWritesAsync(Token);
		Assert.Equal(0, await near.Stream.ReadAsync(received, Token));
	}

	[Fact]
	[Trait("Case", "TC-CARRIER-003")]
	public async Task LostConnection_IsADisconnect()
	{
		using X509Certificate2 certificate = TestCertificates.Server(_authority);
		InMemoryCarrierConnector network = new();
		Task<ISshCarrier> connect = new SshTlsCarrierConnector(Options(), network).ConnectAsync(Server, Token).AsTask();
		InMemoryCarrier wire = await network.AcceptAsync(Token);
		await using ISshCarrier far = await new SshTlsCarrierLayer(new SshTlsServerOptions { Certificate = certificate }).AcceptAsync(wire, Token);
		await using ISshCarrier near = await connect;

		wire.Abort();

		SshDisconnectedException read = await Assert.ThrowsAsync<SshDisconnectedException>(
			() => near.Stream.ReadAtLeastAsync(new byte[1], 1, cancellationToken: Token).AsTask());
		SshDisconnectedException written = await Assert.ThrowsAsync<SshDisconnectedException>(
			() => near.Stream.WriteAsync(new byte[1], Token).AsTask());

		Assert.Equal(SshDisconnectReason.ConnectionLost, read.DisconnectReason);
		Assert.Equal(SshDisconnectReason.ConnectionLost, written.DisconnectReason);
		await Assert.ThrowsAsync<SshDisconnectedException>(() => near.CompleteWritesAsync(Token).AsTask());
	}

	[Fact]
	[Trait("Case", "TC-CARRIER-003")]
	public async Task DisposedCarrier_EndsItsPendingReadAndRefusesFurtherUse()
	{
		using X509Certificate2 certificate = TestCertificates.Server(_authority);
		(ISshCarrier near, _, Task<ISshCarrier> serve) = await StartAsync(certificate, Options());
		await using ISshCarrier far = await serve;
		Stream stream = near.Stream;
		Task<int> pending = stream.ReadAsync(new byte[1], Token).AsTask();

		await near.DisposeAsync();
		await near.DisposeAsync();

		await Assert.ThrowsAsync<ObjectDisposedException>(() => pending);
		await Assert.ThrowsAsync<ObjectDisposedException>(() => stream.ReadAsync(new byte[1], Token).AsTask());
		await Assert.ThrowsAsync<ObjectDisposedException>(() => stream.WriteAsync(new byte[1], Token).AsTask());
		await Assert.ThrowsAsync<ObjectDisposedException>(() => near.CompleteWritesAsync(Token).AsTask());

		// The connection under it closed as well.
		Assert.Equal(0, await far.Stream.ReadAsync(new byte[1], Token));
	}

	// The defaults under TLS are a real TCP connection, checked against the address that was dialled.
	[Fact]
	[Trait("Case", "TC-CARRIER-007")]
	public async Task WithoutAnInnerConnector_TlsRunsOverTcp()
	{
		using X509Certificate2 certificate = TestCertificates.Server(_authority, host: "127.0.0.1");
		using Socket listener = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
		listener.Bind(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 0));
		listener.Listen();
		Task<ISshCarrier> connect = new SshTlsCarrierConnector(Options()).ConnectAsync(listener.LocalEndPoint!, Token).AsTask();
		using Socket accepted = await listener.AcceptAsync(Token);
		await using SocketCarrier under = new(accepted);
		await using ISshCarrier far = await new SshTlsCarrierLayer(new SshTlsServerOptions { Certificate = certificate }).AcceptAsync(under, Token);
		await using ISshCarrier near = await connect;
		byte[] received = new byte[1];

		await near.Stream.WriteAsync(new byte[] { 9 }, Token);
		await far.Stream.ReadExactlyAsync(received, Token);

		Assert.Equal(9, received[0]);
	}

	private sealed class SocketCarrier(Socket socket) : ISshCarrier
	{
		private readonly NetworkStream _stream = new(socket);

		public Stream Stream => _stream;

		public System.Net.EndPoint? RemoteEndPoint => socket.RemoteEndPoint;

		public System.Net.EndPoint? LocalEndPoint => socket.LocalEndPoint;

		public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default)
		{
			socket.Shutdown(SocketShutdown.Send);

			return ValueTask.CompletedTask;
		}

		public ValueTask DisposeAsync() => _stream.DisposeAsync();
	}
}
