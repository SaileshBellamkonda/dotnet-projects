// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;

using GoldBull.Ssh.Server.Policy.Doubles;

using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Server.Policy;

/// <summary>Each limit below, at and above its bound.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class TransportLimitTests : IDisposable
{
	private const int KIB = 1024;
	private const int DEFAULT_PACKET = 256 * KIB;

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public TransportLimitTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Theory]
	[InlineData(DEFAULT_PACKET - 8)]
	[InlineData(DEFAULT_PACKET)]
	[Trait("Case", "TC-LIMITS-001")]
	public async Task PacketWithinTheDefaultMaximum_IsAccepted(int size)
	{
		await using PolicyServer server = await StartOpenAsync();
		await using ScriptedPeer peer = await ScriptAsync(server);

		await peer.SendPacketAsync(Ignore(size), Token);

		await AssertStillServedAsync(peer);
	}

	[Fact]
	[Trait("Case", "TC-LIMITS-001")]
	public async Task PacketOverTheDefaultMaximum_IsRefusedFromItsLength()
	{
		await using PolicyServer server = await StartOpenAsync();
		await using ScriptedPeer peer = await ScriptAsync(server);

		await peer.SendBytesAsync(Ignore(DEFAULT_PACKET + 8).ToArray().AsMemory(0, 8), Token);

		Assert.Equal((uint)SshDisconnectReason.ProtocolError, await peer.ReadDisconnectAsync(Token));
	}

	[Fact]
	[Trait("Case", "TC-LIMITS-001")]
	public async Task EncryptedPacketOverTheMaximum_IsAMacError()
	{
		await using PolicyServer server = await StartOpenAsync(static builder => builder.ConfigureAlgorithms(CtrOnly));
		await using PolicyPeer peer = await PolicyPeer.HandshakeAsync(
			server.Listener.Connect(), Token, static builder => builder.ConfigureAlgorithms(CtrOnly), new SshLimits { MaximumPacketLength = 1024 * KIB });

		await SendIgnoreAsync(peer, DEFAULT_PACKET);

		SshDisconnectedException refused = await Assert.ThrowsAsync<SshDisconnectedException>(async () => await peer.Transport.ReceiveAsync(Token));
		Assert.Equal(SshDisconnectReason.MacError, refused.Disconnect?.Reason);
	}

	[Theory]
	[InlineData(0xffffffffu)]
	[InlineData(0x7ffffff0u)]
	[Trait("Case", "TC-LIMITS-002")]
	public async Task HugeClearLength_IsRefusedWithoutItsBody(uint length)
	{
		await using PolicyServer server = await StartOpenAsync();
		await using ScriptedPeer peer = await ScriptAsync(server);
		byte[] start = new byte[8];
		BinaryPrimitives.WriteUInt32BigEndian(start, length);

		await peer.SendBytesAsync(start, Token);

		Assert.Equal((uint)SshDisconnectReason.ProtocolError, await peer.ReadDisconnectAsync(Token));
	}

	[Theory]
	[InlineData(0xff)]
	[InlineData(0x7f)]
	[Trait("Case", "TC-LIMITS-002")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The peer owns the carrier it is given.")]
	public async Task HugeEncryptedLength_IsAMacError(byte highByte)
	{
		await using PolicyServer server = await StartOpenAsync(static builder => builder.ConfigureAlgorithms(CtrOnly));
		CorruptingCarrier carrier = new(server.Listener.Connect());
		await using PolicyPeer peer = await PolicyPeer.HandshakeAsync(carrier, Token, static builder => builder.ConfigureAlgorithms(CtrOnly));

		// The length of a small packet starts with a zero byte, so the flipped byte is the high byte of the length.
		carrier.Arm(highByte);
		await SendIgnoreAsync(peer, 16);

		SshDisconnectedException refused = await Assert.ThrowsAsync<SshDisconnectedException>(async () => await peer.Transport.ReceiveAsync(Token));
		Assert.Equal(SshDisconnectReason.MacError, refused.Disconnect?.Reason);
	}

	[Fact]
	[Trait("Case", "TC-LIMITS-003")]
	public async Task MaximumBelow35000_IsRefusedAtConfiguration()
	{
		await using PolicyServer server = new(static builder => Limits(builder, static limits => limits.MaximumPacketLength = 34999));

		await Assert.ThrowsAsync<OptionsValidationException>(() => server.StartServicesAsync(Token));
	}

	[Fact]
	[Trait("Case", "TC-LIMITS-003")]
	public async Task MaximumOf35000_PassesAPacketOfThatSize()
	{
		await using PolicyServer server = await StartOpenAsync(static builder => Limits(builder, static limits => limits.MaximumPacketLength = 35000));
		await using ScriptedPeer peer = await ScriptAsync(server);

		await peer.SendPacketAsync(Ignore(35000), Token);

		await AssertStillServedAsync(peer);
	}

	[Theory]
	[InlineData(512 * KIB, true)]
	[InlineData(1024 * KIB, true)]
	[InlineData(1024 * KIB + 8, false)]
	[Trait("Case", "TC-LIMITS-004")]
	public async Task RaisedMaximum_MovesTheBound(int size, bool accepted)
	{
		await using PolicyServer server = await StartOpenAsync(static builder => Limits(builder, static limits => limits.MaximumPacketLength = 1024 * KIB));
		await using ScriptedPeer peer = await ScriptAsync(server);

		if (accepted)
		{
			await peer.SendPacketAsync(Ignore(size), Token);
			await AssertStillServedAsync(peer);
		}
		else
		{
			await peer.SendBytesAsync(Ignore(size).ToArray().AsMemory(0, 8), Token);
			Assert.Equal((uint)SshDisconnectReason.ProtocolError, await peer.ReadDisconnectAsync(Token));
		}
	}

	[Theory]
	[InlineData(32767)]
	[InlineData(32768)]
	[InlineData(32769)]
	[Trait("Case", "TC-LIMITS-005")]
	public async Task PayloadAroundTheFloor_IsAccepted(int payload)
	{
		await using PolicyServer server = await StartOpenAsync();
		await using ScriptedPeer peer = await ScriptAsync(server);

		await peer.SendPacketAsync((byte[])[SshMessageNumbers.IGNORE, .. new PeerDataWriter().WriteString(new byte[payload - 5]).ToArray()], Token);

		await AssertStillServedAsync(peer);
	}

	[Theory]
	[InlineData(DEFAULT_PACKET - 1, true)]
	[InlineData(DEFAULT_PACKET, true)]
	[InlineData(DEFAULT_PACKET + 1, false)]
	[Trait("Case", "TC-LIMITS-006")]
	public async Task InflatedPayload_IsBoundedByTheMaximum(int payload, bool delivered)
	{
		await using PolicyServer server = await StartOpenAsync(static builder => builder.ConfigureAlgorithms(ZlibOnly));
		// The sender keeps a larger maximum, so that only the server's one decides.
		await using PolicyPeer peer = await PolicyPeer.HandshakeAsync(
			server.Listener.Connect(), Token, static builder => builder.ConfigureAlgorithms(ZlibOnly), new SshLimits { MaximumPacketLength = 1024 * KIB });

		await SendIgnoreAsync(peer, payload - 5);

		if (delivered)
		{
			Assert.Equal(SshMessageNumbers.USERAUTH_SUCCESS, await peer.PasswordAsync(PolicyServer.USER, PolicyServer.PASSWORD, Token));
		}
		else
		{
			SshDisconnectedException refused = await Assert.ThrowsAsync<SshDisconnectedException>(async () => await peer.Transport.ReceiveAsync(Token));
			Assert.Equal(SshDisconnectReason.CompressionError, refused.Disconnect?.Reason);
		}
	}

	// Without an authorization policy the server refuses every login, and these cases are about limits only.
	private Task<PolicyServer> StartOpenAsync(Action<ISshServerBuilder>? configure = null, TimeProvider? timeProvider = null) => PolicyServer.StartAsync(
		Token,
		builder =>
		{
			builder.AddAuthorizationPolicy(PolicyServer.OWNER, "open", new SpyPolicy(SshAuthorizationDecision.Allow));
			configure?.Invoke(builder);
		},
		timeProvider);

	private static void CtrOnly(ISshAlgorithmsBuilder algorithms) => algorithms
		.UpdateAlgorithmOrder(PolicyServer.OWNER, SshAlgorithmCategory.Cipher, static _ => ["aes128-ctr"])
		.UpdateAlgorithmOrder(PolicyServer.OWNER, SshAlgorithmCategory.Mac, static _ => ["hmac-sha2-256"]);

	private static void ZlibOnly(ISshAlgorithmsBuilder algorithms) => algorithms
		.AddCompression(PolicyServer.OWNER, SshZlibCompression.Zlib)
		.UpdateAlgorithmOrder(PolicyServer.OWNER, SshAlgorithmCategory.Compression, static _ => ["zlib"]);

	private static void Limits(ISshServerBuilder builder, Action<SshLimits> update) =>
		builder.ConfigureTransport(transport => transport.UpdateLimits(PolicyServer.OWNER, update));

	// An IGNORE in a packet of exactly this many bytes, length field included, with 11 bytes of padding and no MAC.
	private static PeerPacketFrame Ignore(int size) => new()
	{
		Payload = (byte[])[SshMessageNumbers.IGNORE, .. new PeerDataWriter().WriteString(new byte[size - 21]).ToArray()],
		PaddingSize = 11,
	};

	private async Task SendIgnoreAsync(PolicyPeer peer, int data) =>
		await peer.Transport.SendAsync(new SshMessage(SshMessageNumbers.IGNORE, new PeerDataWriter().WriteString(new byte[data]).ToArray()), Token);

	/// <summary>Identifies itself to the server and reads its KEXINIT, so that the next packet is the script's.</summary>
	private async Task<ScriptedPeer> ScriptAsync(PolicyServer server)
	{
		ScriptedPeer peer = new(server.Listener.Connect());
		await peer.SendLineAsync(ScriptedPeer.IDENTIFICATION, Token);
		await peer.ReadLineAsync(Token);
		Assert.Equal(SshMessageNumbers.KEXINIT, (await peer.ReadPacketAsync(Token))[0]);

		return peer;
	}

	// A message number that means nothing is answered, so what was sent before it did not end the connection.
	private async Task AssertStillServedAsync(ScriptedPeer peer)
	{
		await peer.SendPacketAsync(new byte[] { 192 }, Token);
		Assert.Equal(SshMessageNumbers.UNIMPLEMENTED, (await peer.ReadPacketAsync(Token))[0]);
	}
}
