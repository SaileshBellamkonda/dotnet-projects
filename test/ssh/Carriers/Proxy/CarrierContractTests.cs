// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;

using GoldBull.Ssh.Carriers.Proxy.Doubles;

namespace GoldBull.Ssh.Carriers.Proxy;

/// <summary>
/// What every carrier has to give the protocol, and that no layer is gone around.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The connections of the server double own the carriers.")]
public sealed class CarrierContractTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public CarrierContractTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	[Fact]
	[Trait("Case", "TC-CARRIER-001")]
	public async Task ConsumerCarrier_CarriesAFullSession()
	{
		await using PeerSshServer server = new();
		server.ChannelHandlers.Add(new EchoSession());
		(InMemoryCarrier near, InMemoryCarrier far) = InMemoryCarrier.CreatePair();

		(SshConnection client, _) = await server.ConnectAsync(new ConsumerCarrier(near), new ConsumerCarrier(far), Token);

		await AssertSessionAsync(client);
	}

	[Fact]
	[Trait("Case", "TC-CARRIER-002")]
	public async Task OneOctetAtATime_CarriesAFullSession()
	{
		await using PeerSshServer server = new();
		server.ChannelHandlers.Add(new EchoSession());
		(InMemoryCarrier near, InMemoryCarrier far) = InMemoryCarrier.CreatePair();

		(SshConnection client, _) = await server.ConnectAsync(
			new TappedCarrier(near) { ChunkSize = 1 }, new TappedCarrier(far) { ChunkSize = 1 }, Token);

		await AssertSessionAsync(client);
	}

	[Fact]
	[Trait("Case", "TC-CARRIER-003")]
	public async Task StreamThatEndsInsideAPacket_EndsEveryPendingCall()
	{
		TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
		await using PeerSshServer server = new();
		server.GlobalRequestHandlers.Add(new WaitingRequest(release.Task));
		server.ChannelHandlers.Add(new SilentSession());
		(InMemoryCarrier near, InMemoryCarrier far) = InMemoryCarrier.CreatePair();
		TappedCarrier tapped = new(near);
		(SshConnection client, _) = await server.ConnectAsync(tapped, far, Token);
		Task<SshRequestReply> request = client.SendGlobalRequestAsync(new SshRequest(WaitingRequest.NAME, default, WantReply: true), Token).AsTask();
		Task<ISshChannel> open = client.OpenChannelAsync("session", cancellationToken: Token).AsTask();

		tapped.CutNextRead();
		release.SetResult();

		await Assert.ThrowsAsync<SshDisconnectedException>(() => request);
		await Assert.ThrowsAsync<SshDisconnectedException>(() => open);
	}

	[Fact]
	[Trait("Case", "TC-CARRIER-004")]
	public async Task FailingProxy_IsNotGoneAround()
	{
		UnreachableProxy proxy = new();
		SshHttpConnectCarrierConnector connector = new(new SshHttpConnectProxyOptions { Proxy = ScriptedProxy.Address }, proxy);

		SshCarrierException failed = await Assert.ThrowsAnyAsync<SshCarrierException>(
			() => connector.ConnectAsync(new DnsEndPoint(PeerSshServer.HOST, 22), Token).AsTask());

		Assert.Equal(SshHttpConnectCarrierConnector.LAYER_NAME, failed.Layer);
		Assert.Equal(ScriptedProxy.Address, Assert.Single(proxy.Targets));
	}

	public void Dispose() => _timeout.Dispose();

	private async Task AssertSessionAsync(SshConnection client)
	{
		await using ISshChannel channel = await client.OpenChannelAsync("session", cancellationToken: Token);
		byte[] sent = new byte[2048];
		Array.Fill(sent, (byte)0x5a);
		byte[] received = new byte[sent.Length];

		await channel.Stream.WriteAsync(sent, Token);
		await channel.Stream.FlushAsync(Token);
		await channel.Stream.ReadExactlyAsync(received, Token);

		Assert.Equal(sent, received);
	}

	/// <summary>A carrier as a consumer writes one, over another stream of bytes.</summary>
	private sealed class ConsumerCarrier(InMemoryCarrier link) : ISshCarrier
	{
		public Stream Stream => link.Stream;

		public EndPoint? RemoteEndPoint => null;

		public EndPoint? LocalEndPoint => null;

		public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default) => link.CompleteWritesAsync(cancellationToken);

		public ValueTask DisposeAsync() => link.DisposeAsync();
	}

	private sealed class EchoSession : ISshChannelHandler
	{
		public string ChannelType => "session";

		public async ValueTask HandleAsync(ISshChannelOpenRequest request, CancellationToken cancellationToken = default)
		{
			ISshChannel channel = await request.AcceptAsync(cancellationToken: cancellationToken);
			// The channel is closed when the handler completes, so it lasts as long as the echo.
			await channel.Stream.CopyToAsync(channel.Stream, cancellationToken);
		}
	}

	/// <summary>Never answers, so an open stays pending.</summary>
	private sealed class SilentSession : ISshChannelHandler
	{
		public string ChannelType => "session";

		public async ValueTask HandleAsync(ISshChannelOpenRequest request, CancellationToken cancellationToken = default) =>
			await Task.Delay(Timeout.Infinite, cancellationToken);
	}

	private sealed class WaitingRequest(Task release) : ISshGlobalRequestHandler
	{
		public const string NAME = "wait@goldbull.test";

		public string RequestName => NAME;

		public async ValueTask<SshRequestReply> HandleAsync(ISshConnection connection, SshRequest request, CancellationToken cancellationToken = default)
		{
			await release.WaitAsync(cancellationToken);

			return new SshRequestReply(Succeeded: true, new byte[256]);
		}
	}
}
