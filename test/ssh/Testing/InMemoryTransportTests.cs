// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Diagnostics.Tracing;
using System.Net;
using System.Security.Cryptography;

using GoldBull.Ssh.Testing.Doubles;

namespace GoldBull.Ssh.Testing;

/// <summary>The in-memory connections of the testing package.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "A seeded sequence makes test data repeatable.")]
public sealed class InMemoryTransportTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public InMemoryTransportTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(60));

	private CancellationToken Token => _timeout.Token;

	[Fact]
	[Trait("Case", "TC-KIT-001")]
	public async Task ClientAndServer_RunACommand_WithoutASocket()
	{
		using SocketEvents sockets = new();
		await using KitServer server = await KitServer.StartAsync(linkOptions: null, Token);
		await using KitClient client = new(server.Network);

		await using ISshConnection connection = await client.ConnectAsync(server.HostKey, Token);
		(string output, uint? status) = await client.RunAsync(connection, "uptime", Token);

		Assert.Equal(("up 1 day\n", 0u), (output, status));
		Assert.DoesNotContain(sockets.Names, static name => name is "ConnectStart" or "AcceptStart");
	}

	[Fact]
	[Trait("Case", "TC-KIT-002")]
	public async Task Stream_Carries64MebibytesEachWay_InOrder()
	{
		await using SshTestLink link = new();
		byte[] up = new byte[64 * 1024 * 1024];
		byte[] down = new byte[up.Length];
		new Random(1).NextBytes(up);
		new Random(2).NextBytes(down);

		Task<byte[]> atServer = ReadToEndAsync(link.Server.Stream);
		Task<byte[]> atClient = ReadToEndAsync(link.Client.Stream);
		await Task.WhenAll(SendAsync(link.Client, up), SendAsync(link.Server, down));

		Assert.Equal(SHA256.HashData(up), SHA256.HashData(await atServer));
		Assert.Equal(SHA256.HashData(down), SHA256.HashData(await atClient));
	}

	[Theory]
	[InlineData(1, null)]
	[InlineData(512, 42)]
	[Trait("Case", "TC-KIT-003")]
	public async Task Session_SurvivesFragmentation(int fragmentSize, int? seed)
	{
		SshTestLinkOptions options = new() { FragmentSize = fragmentSize, Seed = seed };
		await using KitServer server = await KitServer.StartAsync(options, Token);
		await using KitClient client = new(server.Network);

		await using ISshConnection connection = await client.ConnectAsync(server.HostKey, Token);
		(string output, _) = await client.RunAsync(connection, "uptime", Token);

		Assert.Equal("up 1 day\n", output);
	}

	[Fact]
	[Trait("Case", "TC-KIT-004")]
	public async Task Delay_HoldsBytesUntilTheClockGetsThere()
	{
		ManualTimeProvider clock = new();
		await using SshTestLink link = new(new SshTestLinkOptions { Delay = TimeSpan.FromSeconds(5), TimeProvider = clock });
		byte[] received = new byte[1];
		Task<int> read = link.Server.Stream.ReadAsync(received, Token).AsTask();
		Task write = link.Client.Stream.WriteAsync(new byte[] { 7 }, Token).AsTask();

		clock.Advance(TimeSpan.FromSeconds(4));
		await Task.Delay(100, Token);

		Assert.False(read.IsCompleted);
		clock.Advance(TimeSpan.FromSeconds(1));
		Assert.Equal(1, await read);
		Assert.Equal(7, received[0]);
		await write;
	}

	[Fact]
	[Trait("Case", "TC-KIT-005")]
	public async Task Cut_DeliversExactlyThatMuch_AndBothSidesLoseTheConnection()
	{
		await using SshTestLink link = new(new SshTestLinkOptions { CutClientToServerAfter = 99 });
		using KitClient.Transports transports = new();

		Task<SshTransport> accepting = transports.AcceptAsync(link.Server, Token);
		Task<SshTransport> connecting = transports.ConnectAsync(link.Client, Token);

		await Assert.ThrowsAsync<SshDisconnectedException>(() => accepting);
		await Assert.ThrowsAsync<SshDisconnectedException>(() => connecting);
		Assert.Equal(99, link.Deliveries.Where(static delivery => delivery.Direction == SshTestDirection.ClientToServer).Sum(static delivery => delivery.Length));
	}

	[Fact]
	[Trait("Case", "TC-KIT-006")]
	public async Task ChangedByte_EndsTheConnectionWithMacError()
	{
		await using SshTestLink link = new();
		using KitClient.Transports transports = new();
		Task<SshTransport> accepting = transports.AcceptAsync(link.Server, Token);
		await using SshTransport client = await transports.ConnectAsync(link.Client, Token);
		await using SshTransport server = await accepting;

		// The ninth byte of the next packet is part of its encrypted payload.
		link.ChangeByte(SshTestDirection.ClientToServer, 8);
		await client.SendAsync(new SshMessage(SshMessageNumbers.IGNORE, new PeerDataWriter().WriteString(new byte[64]).ToArray()), Token);
		SshDisconnectedException failure = await Assert.ThrowsAsync<SshDisconnectedException>(() => server.ReceiveAsync(Token).AsTask());

		Assert.Equal(SshDisconnectReason.MacError, failure.Disconnect?.Reason);
	}

	[Fact]
	[Trait("Case", "TC-KIT-007")]
	public async Task SameSeed_GivesTheSameDeliveries()
	{
		IReadOnlyList<SshTestDelivery> first = await RunScriptAsync();
		IReadOnlyList<SshTestDelivery> second = await RunScriptAsync();

		Assert.True(first.Count > 2, "The stream was not fragmented.");
		Assert.Equal(first, second);
	}

	[Fact]
	[Trait("Case", "TC-KIT-008")]
	public async Task StalledDirection_EndsWithCancellation_AndDisposes()
	{
		ManualTimeProvider clock = new();
		SshTestLink link = new(new SshTestLinkOptions { TimeProvider = clock });
		await using (link)
		{
			link.Stall(SshTestDirection.ClientToServer);
			using CancellationTokenSource limit = new(TimeSpan.FromSeconds(30), clock);
			await link.Client.Stream.WriteAsync(new byte[10], Token);
			Task<int> read = link.Server.Stream.ReadAsync(new byte[10], limit.Token).AsTask();

			clock.Advance(TimeSpan.FromSeconds(29));
			await Task.Delay(100, Token);
			Assert.False(read.IsCompleted);
			clock.Advance(TimeSpan.FromSeconds(1));

			Assert.IsAssignableFrom<OperationCanceledException>(await Record.ExceptionAsync(() => read.WaitAsync(Token)));
		}
	}

	[Fact]
	[Trait("Case", "TC-KIT-002")]
	public async Task ClosedEnd_EndsItsStream_AndTakesNoMore()
	{
		await using SshTestLink link = new();
		await link.Client.Stream.WriteAsync(new byte[] { 7 }, Token);

		await link.Client.DisposeAsync();

		Assert.Equal(new byte[] { 7 }, await ReadToEndAsync(link.Server.Stream));
		await Assert.ThrowsAsync<SshDisconnectedException>(() => link.Server.Stream.WriteAsync(new byte[1], Token).AsTask());
		await Assert.ThrowsAsync<ObjectDisposedException>(async () => await link.Client.Stream.ReadExactlyAsync(new byte[1], Token));
	}

	[Fact]
	[Trait("Case", "TC-KIT-008")]
	public async Task WriterWaitsForTheReader_AndDisposalFailsBothPendingCalls()
	{
		SshTestLink link = new();
		link.Stall(SshTestDirection.ClientToServer);
		await link.Client.Stream.WriteAsync(new byte[1024 * 1024], Token);
		Task write = link.Client.Stream.WriteAsync(new byte[1], Token).AsTask();
		Task<int> read = link.Server.Stream.ReadAsync(new byte[1], Token).AsTask();
		Assert.False(write.IsCompleted || read.IsCompleted);

		await link.DisposeAsync();

		await Assert.ThrowsAsync<SshDisconnectedException>(() => write);
		await Assert.ThrowsAsync<SshDisconnectedException>(() => read);
	}

	[Fact]
	[Trait("Case", "TC-KIT-016")]
	public async Task DisposedNetwork_EndsAWaitingAccept_AndItsConnections()
	{
		SshTestNetwork network = new();
		ISshServerListener listener = await network.ListenAsync(Token);
		ISshCarrier client = await network.ConnectAsync(new DnsEndPoint("server.example.test", 22), Token);
		await using ISshCarrier server = await listener.AcceptAsync(Token);
		Task<ISshCarrier> accepting = listener.AcceptAsync(Token).AsTask();

		await network.DisposeAsync();

		await Assert.ThrowsAsync<ObjectDisposedException>(() => accepting);
		await Assert.ThrowsAsync<SshDisconnectedException>(async () => await client.Stream.ReadExactlyAsync(new byte[1], Token));
		await Assert.ThrowsAsync<ObjectDisposedException>(
			() => network.ConnectAsync(new DnsEndPoint("server.example.test", 22), Token).AsTask());
		await listener.DisposeAsync();
	}

	public void Dispose() => _timeout.Dispose();

	private async Task SendAsync(ISshCarrier carrier, byte[] data)
	{
		for (int offset = 0; offset < data.Length; offset += 64 * 1024)
		{
			await carrier.Stream.WriteAsync(data.AsMemory(offset, Math.Min(64 * 1024, data.Length - offset)), Token);
		}

		await carrier.CompleteWritesAsync(Token);
	}

	private async Task<byte[]> ReadToEndAsync(Stream stream)
	{
		using MemoryStream received = new();
		await stream.CopyToAsync(received, Token);

		return received.ToArray();
	}

	/// <summary>Sends 4000 bytes one way and 3000 back over a fragmenting, delaying link on a controlled clock.</summary>
	private async Task<IReadOnlyList<SshTestDelivery>> RunScriptAsync()
	{
		ManualTimeProvider clock = new();
		SshTestLinkOptions options = new() { FragmentSize = 512, Delay = TimeSpan.FromMilliseconds(10), Seed = 42, TimeProvider = clock };
		await using SshTestLink link = new(options);
		await ExchangeAsync(link.Client, link.Server, 4000, clock);
		await ExchangeAsync(link.Server, link.Client, 3000, clock);

		return [.. link.Deliveries];
	}

	private async Task ExchangeAsync(ISshCarrier from, ISshCarrier to, int length, ManualTimeProvider clock)
	{
		Task write = from.Stream.WriteAsync(new byte[length], Token).AsTask();
		Task read = to.Stream.ReadExactlyAsync(new byte[length], Token).AsTask();

		while (!read.IsCompleted)
		{
			clock.Advance(TimeSpan.FromMilliseconds(1));
			await Task.Delay(1, Token);
		}

		await Task.WhenAll(write, read);
	}

	/// <summary>The names of what the runtime reports about sockets while this exists.</summary>
	private sealed class SocketEvents : EventListener
	{
		private readonly ConcurrentQueue<string> _names = new();

		public IEnumerable<string> Names => _names;

		protected override void OnEventSourceCreated(EventSource eventSource)
		{
			if (eventSource.Name == "System.Net.Sockets")
			{
				EnableEvents(eventSource, EventLevel.Informational);
			}
		}

		protected override void OnEventWritten(EventWrittenEventArgs eventData) => _names?.Enqueue(eventData.EventName ?? string.Empty);
	}
}
