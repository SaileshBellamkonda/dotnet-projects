// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Text;

using GoldBull.Ssh.Protocol.Doubles;

namespace GoldBull.Ssh.Protocol.Transport;

/// <summary>Turning a client away before any key exchange.</summary>
/// <remarks>
/// <para>
/// Specification: RFC 4253 sections 4.2, 6 and 11.1.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The call under test disposes the carrier it is given.")]
public sealed class RefusalTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly ManualTimeProvider _time = new();

	public RefusalTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-LIMITS-009")]
	public async Task Refuse_SendsTheIdentificationAndTheReasonInClear()
	{
		(InMemoryCarrier client, InMemoryCarrier server) = InMemoryCarrier.CreatePair();
		await using InMemoryCarrier peer = client;
		TrackedCarrier carrier = new(server);
		await peer.Stream.WriteAsync("SSH-2.0-early\r\n"u8.ToArray(), Token);

		Task refused = SshTransport.RefuseAsync(
			carrier,
			Options(new SshIdentification("Refuser_1")),
			SshDisconnectReason.TooManyConnections,
			"full",
			Token).AsTask();
		byte[] received = await ReadToEndAsync(peer);

		int line = received.AsSpan().IndexOf("\r\n"u8) + 2;
		Assert.Equal("SSH-2.0-Refuser_1\r\n", Encoding.ASCII.GetString(received.AsSpan(0, line)));
		ReadOnlySpan<byte> packet = received.AsSpan(line);
		int length = (int)BinaryPrimitives.ReadUInt32BigEndian(packet);
		Assert.Equal(packet.Length, 4 + length);
		Assert.Equal(0, packet.Length % 8);
		SshDisconnect disconnect = SshTransportMessages.ParseDisconnect(packet[5..^packet[4]].ToArray());
		Assert.Equal((SshDisconnectReason.TooManyConnections, "full"), (disconnect.Reason, disconnect.Description));

		// The peer is given a moment to close first, also when some of what it sends has arrived.
		await Task.Delay(100, Token);
		Assert.False(refused.IsCompleted);
		await peer.DisposeAsync();
		await refused.WaitAsync(Token);
		Assert.True(carrier.Disposed);
	}

	[Fact]
	[Trait("Case", "TC-LIMITS-009")]
	public async Task Refuse_APeerThatStaysOpen_IsClosedAfterAMoment()
	{
		(InMemoryCarrier client, InMemoryCarrier server) = InMemoryCarrier.CreatePair();
		await using InMemoryCarrier peer = client;
		TrackedCarrier carrier = new(server);
		await peer.Stream.WriteAsync("SSH-2.0-patient\r\n"u8.ToArray(), Token);
		Task refused = SshTransport.RefuseAsync(carrier, Options(), SshDisconnectReason.HostNotAllowedToConnect, cancellationToken: Token).AsTask();
		_ = await ReadToEndAsync(peer);

		while (!refused.IsCompleted)
		{
			_time.Advance(TimeSpan.FromSeconds(1));
			await Task.WhenAny(refused, Task.Delay(10, Token));
		}

		await refused;
		Assert.True(carrier.Disposed);
	}

	[Fact]
	[Trait("Case", "TC-LIMITS-009")]
	public async Task Refuse_APeerThatKeepsSending_IsReadOnlySoFar()
	{
		(InMemoryCarrier client, InMemoryCarrier server) = InMemoryCarrier.CreatePair();
		await using InMemoryCarrier peer = client;
		TrackedCarrier carrier = new(server);
		Task refused = SshTransport.RefuseAsync(carrier, Options(), SshDisconnectReason.HostNotAllowedToConnect, cancellationToken: Token).AsTask();
		byte[] flood = new byte[4096];

		// The clock stands still, so only the amount can end it.
		try
		{
			while (!refused.IsCompleted)
			{
				await peer.Stream.WriteAsync(flood, Token);
			}
		}
		catch (IOException)
		{
			// The carrier closed under the write.
		}

		await refused.WaitAsync(Token);
		Assert.True(carrier.Disposed);
	}

	[Fact]
	[Trait("Case", "TC-LIMITS-009")]
	public async Task Refuse_APeerThatIsGone_IsNoFailure()
	{
		(InMemoryCarrier client, InMemoryCarrier server) = InMemoryCarrier.CreatePair();
		await using InMemoryCarrier peer = client;
		TrackedCarrier carrier = new(server);
		peer.Abort();

		await SshTransport.RefuseAsync(carrier, Options(), SshDisconnectReason.HostNotAllowedToConnect, cancellationToken: Token);

		Assert.True(carrier.Disposed);
	}

	[Fact]
	[Trait("Case", "TC-LIMITS-009")]
	public async Task Refuse_Cancelled_ClosesTheCarrierAndSaysSo()
	{
		(InMemoryCarrier client, InMemoryCarrier server) = InMemoryCarrier.CreatePair();
		await using InMemoryCarrier peer = client;
		TrackedCarrier carrier = new(server);
		using CancellationTokenSource stop = new();
		Task refused = SshTransport.RefuseAsync(carrier, Options(), SshDisconnectReason.HostNotAllowedToConnect, cancellationToken: stop.Token).AsTask();
		_ = await ReadToEndAsync(peer);

		await stop.CancelAsync();

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => refused.WaitAsync(Token));
		Assert.True(carrier.Disposed);
	}

	[Fact]
	[Trait("Case", "TC-TRANSPORT-053")]
	public async Task Refuse_WithAReservedReason_SendsNothingAndCloses()
	{
		(InMemoryCarrier client, InMemoryCarrier server) = InMemoryCarrier.CreatePair();
		await using InMemoryCarrier peer = client;
		TrackedCarrier carrier = new(server);

		await Assert.ThrowsAnyAsync<ArgumentException>(async () =>
			await SshTransport.RefuseAsync(carrier, Options(), (SshDisconnectReason)4, cancellationToken: Token));

		Assert.True(carrier.Disposed);
		Assert.Empty(await ReadToEndAsync(peer));
	}

	// No key is offered: a refusal does no key exchange work.
	private SshServerTransportOptions Options(SshIdentification? identification = null) => new()
	{
		Registry = TestRegistry.Default(),
		HostKeys = [],
		TimeProvider = _time,
		Identification = identification,
	};

	private async Task<byte[]> ReadToEndAsync(InMemoryCarrier peer)
	{
		using MemoryStream received = new();
		await peer.Stream.CopyToAsync(received, Token);

		return received.ToArray();
	}

	private sealed class TrackedCarrier(InMemoryCarrier inner) : ISshCarrier
	{
		public bool Disposed { get; private set; }

		public Stream Stream => inner.Stream;

		public EndPoint? RemoteEndPoint => inner.RemoteEndPoint;

		public EndPoint? LocalEndPoint => inner.LocalEndPoint;

		public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default) => inner.CompleteWritesAsync(cancellationToken);

		public ValueTask DisposeAsync()
		{
			Disposed = true;

			return inner.DisposeAsync();
		}
	}
}
