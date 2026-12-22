// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.IO.Pipelines;

using GoldBull.Ssh.Protocol.Doubles;

namespace GoldBull.Ssh.Protocol.Packets;

/// <summary>The binary packet protocol of RFC 4253 section 6.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class PacketProtocolTests
{
	private static readonly byte[] _key = [.. Enumerable.Range(1, 32).Select(static value => (byte)value)];

	[Theory]
	[InlineData(1, 16)]
	[InlineData(5, 16)]
	[InlineData(1000, 1016)]
	[Trait("Case", "TC-TRANSPORT-035")]
	public async Task Packet_IsPaddedAndAligned(int length, int leastSize)
	{
		(byte[] wire, _) = await WriteAsync(new byte[length]);
		int padding = wire[4];

		Assert.Equal(leastSize, wire.Length);
		Assert.Equal(0, wire.Length % 8);
		Assert.InRange(padding, 4, 255);
		Assert.Equal((uint)(wire.Length - 4), BinaryPrimitives.ReadUInt32BigEndian(wire));
		Assert.Equal(wire.Length - 5 - length, padding);
	}

	[Fact]
	[Trait("Case", "TC-TRANSPORT-036")]
	public async Task Padding_IsRandom()
	{
		(byte[] first, _) = await WriteAsync(new byte[1]);
		(byte[] second, _) = await WriteAsync(new byte[1]);

		Assert.NotEqual(first[6..], second[6..]);
	}

	[Theory]
	[InlineData(3)]
	[InlineData(0)]
	[Trait("Case", "TC-TRANSPORT-037")]
	public async Task PaddingShorterThan4_IsRefused(int padding)
	{
		PeerPacketFrame frame = new() { Payload = Data(11 - padding), PaddingSize = padding };

		await AssertServerDisconnectsAsync(frame.ToArray());
		await AssertReaderRefusesAsync(CtrReader(Seal(frame), complete: true), SshDisconnectReason.MacError);
	}

	[Fact]
	[Trait("Case", "TC-TRANSPORT-038")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The reader owns and disposes the decryptor.")]
	public async Task MisalignedPacket_IsRefusedFromItsFirstBlock()
	{
		PeerPacketFrame clear = new() { Payload = Data(7), BlockSize = 16 };
		PeerPacketFrame off = clear with { DeclaredPacketLength = BinaryPrimitives.ReadUInt32BigEndian(clear.ToArray()) + 1 };
		await AssertServerDisconnectsAsync(off.ToArray());

		await AssertReaderRefusesAsync(CtrReader(Seal(off)[..16], complete: false), SshDisconnectReason.MacError);

		// RFC 5647 section 7.2 leaves the length field out of the aligned count.
		PeerPacketFrame gcm = new() { Payload = Data(7), PaddingSize = 8, DeclaredPacketLength = 17 };
		byte[] wire = gcm.ToArray();
		AesGcmCipher cipher = new();
		SshPacketReader reader = Reader(wire, complete: false);
		reader.Protect(cipher, cipher.CreateDecryptor(_key.AsSpan(0, 16), _key.AsSpan(0, 12)));

		await AssertReaderRefusesAsync(reader, SshDisconnectReason.ProtocolError);
	}

	// Under CBC, what is read before the connection ends would tell an attacker what length their block decrypted to
	// (RFC 4251 section 9.3.1), so a bad length and a bad MAC both take as much as the longest packet first.
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-TRANSPORT-038")]
	public async Task CbcFailure_IsReportedOnlyAfterTheLongestPacketWasTaken(bool badLength)
	{
		const int LEFT = 10;
		Pipe pipe = new(new PipeOptions(pauseWriterThreshold: 0));
		SshPacketReader reader = CbcReader(pipe.Reader);
		await pipe.Writer.WriteAsync(FailingUnderCbc(badLength, new SshLimits().MaximumPacketLength + LEFT), TestContext.Current.CancellationToken);
		await pipe.Writer.CompleteAsync();

		await PacketWire.RefusedAsync(reader, SshDisconnectReason.MacError);

		ReadResult left = await pipe.Reader.ReadAsync(TestContext.Current.CancellationToken);
		Assert.Equal(LEFT, left.Buffer.Length);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-TRANSPORT-038")]
	public async Task CbcFailure_StandsWhenTheReadIsCancelledAndTriedAgain(bool badLength)
	{
		byte[] wire = FailingUnderCbc(badLength, new SshLimits().MaximumPacketLength);
		Pipe pipe = new(new PipeOptions(pauseWriterThreshold: 0));
		SshPacketReader reader = CbcReader(pipe.Reader);
		await pipe.Writer.WriteAsync(wire.AsMemory(0, 256), TestContext.Current.CancellationToken);
		using CancellationTokenSource given = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		Task<SshPacket> first = reader.ReadAsync(given.Token).AsTask();

		await given.CancelAsync();

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
		await pipe.Writer.WriteAsync(wire.AsMemory(256), TestContext.Current.CancellationToken);
		await PacketWire.RefusedAsync(reader, SshDisconnectReason.MacError);
	}

	[Theory]
	[InlineData(0u)]
	[InlineData(4u)]
	[InlineData(8u)]
	[Trait("Case", "TC-TRANSPORT-039")]
	public async Task PacketBelowTheMinimum_IsRefused(uint length)
	{
		PeerPacketFrame frame = new() { Payload = Data(7), DeclaredPacketLength = length };

		await AssertServerDisconnectsAsync(frame.ToArray());
		await AssertReaderRefusesAsync(CtrReader(Seal(frame), complete: true), SshDisconnectReason.MacError);
	}

	[Theory]
	[InlineData(12)]
	[InlineData(255)]
	[Trait("Case", "TC-TRANSPORT-040")]
	public async Task PaddingLongerThanThePacket_IsRefused(int padding)
	{
		PeerPacketFrame frame = new() { Payload = Data(5), PaddingSize = 6, DeclaredPaddingLength = (byte)padding };

		await AssertServerDisconnectsAsync(frame.ToArray());
		await AssertReaderRefusesAsync(CtrReader(Seal(frame), complete: true), SshDisconnectReason.MacError);
	}

	[Fact]
	[Trait("Case", "TC-TRANSPORT-041")]
	public async Task EmptyPayload_IsRefused()
	{
		PeerPacketFrame frame = new() { Payload = ReadOnlyMemory<byte>.Empty, PaddingSize = 11 };

		await AssertServerDisconnectsAsync(frame.ToArray());
		await AssertReaderRefusesAsync(CtrReader(Seal(frame), complete: true), SshDisconnectReason.MacError);
	}

	[Fact]
	[Trait("Case", "TC-TRANSPORT-042")]
	public async Task TruncatedPacket_IsALostConnection()
	{
		byte[] frame = new PeerPacketFrame { Payload = Data(100) }.ToArray();
		byte[] wire = [.. frame, .. SequenceMac.Tag(0, frame)];

		foreach (int kept in (int[])[1, 4, 50, wire.Length - 1])
		{
			SshPacketReader reader = MacReader(wire[..kept], new SshLimits());

			SshDisconnectedException exception = await Assert.ThrowsAsync<SshDisconnectedException>(async () => await reader.ReadAsync(TestContext.Current.CancellationToken));

			Assert.Equal(SshDisconnectReason.ConnectionLost, exception.DisconnectReason);
		}
	}

	[Fact]
	[Trait("Case", "TC-TRANSPORT-043")]
	public async Task LengthAboveTheMaximum_IsRefusedFromTheFirstBlock()
	{
		byte[] wire = Seal(new PeerPacketFrame { Payload = Data(7), BlockSize = 16, DeclaredPacketLength = (1 << 24) - 4 });

		await AssertReaderRefusesAsync(CtrReader(wire[..16], complete: false), SshDisconnectReason.MacError);
	}

	[Fact]
	[Trait("Case", "TC-TRANSPORT-044")]
	public async Task RequiredSizes_AreAccepted()
	{
		SshPacketReader reader = Reader(new PeerPacketFrame { Payload = Data(32768) }.ToArray(), complete: true);

		Assert.Equal(32768, (await reader.ReadAsync(TestContext.Current.CancellationToken)).Payload.Length);

		byte[] frame = new PeerPacketFrame { Payload = Data(34959) }.ToArray();
		byte[] wire = [.. frame, .. SequenceMac.Tag(0, frame)];
		Assert.Equal(35000, wire.Length);

		SshPacketReader limited = MacReader(wire, new SshLimits { MaximumPacketLength = 35000 });

		Assert.Equal(34959, (await limited.ReadAsync(TestContext.Current.CancellationToken)).Payload.Length);
	}

	[Fact]
	[Trait("Case", "TC-TRANSPORT-045")]
	public async Task SequenceNumbers_CountEveryPacket()
	{
		await using PeerSession session = new();
		await using SshTransport transport = await session.ConnectServerAsync();
		await session.SendAsync([9]);

		Assert.Equal(3u, await session.ExpectUnimplementedAsync());

		for (int index = 0; index < 6; index++)
		{
			await session.SendAsync([SshMessageNumbers.IGNORE, 0, 0, 0, 0]);
		}

		await session.SendAsync([9]);

		Assert.Equal(10u, await session.ExpectUnimplementedAsync());
	}

	[Fact]
	[Trait("Case", "TC-TRANSPORT-046")]
	public async Task SequenceNumbers_AreNotResetWithoutStrictKeyExchange()
	{
		await using PeerSession session = new();
		await using SshTransport transport = await session.ConnectServerAsync();
		await session.RekeyAsync(sutIsServer: true);
		await session.SendAsync([9]);

		Assert.Equal(6u, await session.ExpectUnimplementedAsync());
	}

	[Fact]
	[Trait("Case", "TC-TRANSPORT-047")]
	public async Task TrafficPadding_VariesLengths_AndIgnoreKeepsTheData()
	{
		Pipe pipe = new();
		SshPacketWriter writer = new(pipe.Writer) { TrafficPadding = true };
		HashSet<int> sizes = [];

		for (int index = 0; index < 64; index++)
		{
			await writer.WriteAsync(new byte[] { 94, 1, 2, 3 }, TestContext.Current.CancellationToken);
			ReadResult read = await pipe.Reader.ReadAsync(TestContext.Current.CancellationToken);
			byte[] wire = read.Buffer.ToArray();
			pipe.Reader.AdvanceTo(read.Buffer.End);
			sizes.Add(wire.Length);

			Assert.Equal(0, wire.Length % 8);
			Assert.InRange(wire[4], 4, 255);
		}

		Assert.True(sizes.Count > 1, "The lengths vary.");

		for (byte value = 0; value < 8; value++)
		{
			await writer.WriteAsync(new byte[] { 94, value }, TestContext.Current.CancellationToken);
			await writer.WriteAsync(SshTransportMessages.Ignore(new byte[value]), TestContext.Current.CancellationToken);
		}

		SshPacketReader reader = new(pipe.Reader, new SshLimits(), firstSequenceNumber: 64);
		List<byte> data = [];

		while (data.Count < 8)
		{
			SshPacket packet = await reader.ReadAsync(TestContext.Current.CancellationToken);

			if (packet.Payload.Span[0] != SshMessageNumbers.IGNORE)
			{
				data.Add(packet.Payload.Span[1]);
			}
		}

		Assert.Equal([0, 1, 2, 3, 4, 5, 6, 7], data);
	}

	private static byte[] Data(int length)
	{
		byte[] data = new byte[length];

		if (length > 0)
		{
			data[0] = SshMessageNumbers.IGNORE;
		}

		return data;
	}

	private static async Task<(byte[] Wire, uint Next)> WriteAsync(byte[] payload)
	{
		Pipe pipe = new();
		SshPacketWriter writer = new(pipe.Writer);
		await writer.WriteAsync(payload, TestContext.Current.CancellationToken);
		ReadResult read = await pipe.Reader.ReadAsync(TestContext.Current.CancellationToken);

		return (read.Buffer.ToArray(), writer.SequenceNumber);
	}

	private static SshPacketReader Reader(byte[] wire, bool complete, SshLimits? limits = null)
	{
		Pipe pipe = new(new PipeOptions(pauseWriterThreshold: 0));
		wire.CopyTo(pipe.Writer.GetSpan(wire.Length));
		pipe.Writer.Advance(wire.Length);
		pipe.Writer.FlushAsync().AsTask().Wait();

		if (complete)
		{
			pipe.Writer.Complete();
		}

		return new SshPacketReader(pipe.Reader, limits ?? new SshLimits());
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The reader owns and disposes the decryptor and the MAC.")]
	private static SshPacketReader MacReader(byte[] wire, SshLimits limits)
	{
		SshPacketReader reader = Reader(wire, complete: true, limits);
		PlainCipher cipher = new(TestRegistry.CIPHER) { MacMode = SshCipherMacMode.Separate };
		SequenceMac mac = new(TestRegistry.MAC);
		reader.Protect(cipher, cipher.CreateDecryptor(_key.AsSpan(0, 16), _key.AsSpan(0, 8)), mac, mac.Create(_key));

		return reader;
	}

	/// <summary>Encrypts a frame as the first packet under AES-CTR with a valid MAC.</summary>
	private static byte[] Seal(PeerPacketFrame frame)
	{
		byte[] packet = frame.ToArray();
		byte[] tag = new byte[32];
		using ISshMac mac = new HmacSha256Mac().Create(_key);
		mac.Compute(0, packet, tag);
		using ISshPacketEncryptor encryptor = new AesCtrCipher().CreateEncryptor(_key.AsSpan(0, 16), _key.AsSpan(16, 16));
		encryptor.Encrypt(0, packet, []);

		return [.. packet, .. tag];
	}

	/// <summary>Makes a packet that fails at its length or at its MAC, followed by zeros up to the size asked for.</summary>
	private static byte[] FailingUnderCbc(bool badLength, int size)
	{
		PeerPacketFrame frame = new() { Payload = Data(7), BlockSize = 16 };

		if (badLength)
		{
			frame = frame with { DeclaredPacketLength = BinaryPrimitives.ReadUInt32BigEndian(frame.ToArray()) + 1 };
		}

		byte[] packet = Seal(frame);
		packet[^1] ^= 1;
		byte[] wire = new byte[size];
		packet.CopyTo(wire, 0);

		return wire;
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The reader owns and disposes the decryptor and the MAC.")]
	private static SshPacketReader CbcReader(PipeReader input)
	{
		SshPacketReader reader = new(input, new SshLimits());
		AesCtrCipher cipher = new() { ExposesNextIv = true };
		HmacSha256Mac mac = new();
		reader.Protect(cipher, cipher.CreateDecryptor(_key.AsSpan(0, 16), _key.AsSpan(16, 16)), mac, mac.Create(_key));

		return reader;
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The reader owns and disposes the decryptor and the MAC.")]
	private static SshPacketReader CtrReader(byte[] wire, bool complete)
	{
		SshPacketReader reader = Reader(wire, complete);
		AesCtrCipher cipher = new();
		HmacSha256Mac mac = new();
		reader.Protect(cipher, cipher.CreateDecryptor(_key.AsSpan(0, 16), _key.AsSpan(16, 16)), mac, mac.Create(_key));

		return reader;
	}

	private static async Task AssertReaderRefusesAsync(SshPacketReader reader, SshDisconnectReason reason)
	{
		using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		timeout.CancelAfter(TimeSpan.FromSeconds(10));

		SshException exception = await Assert.ThrowsAsync<SshException>(async () => await reader.ReadAsync(timeout.Token));

		Assert.Equal(reason, exception.DisconnectReason);
	}

	private static async Task AssertServerDisconnectsAsync(byte[] wire)
	{
		await using PeerSession session = new();
		_ = session.StartServer();
		await session.ExchangeIdentificationAsync();
		await session.ReadKexInitAsync();
		await session.Peer.SendBytesAsync(wire, session.Token);

		await session.ExpectDisconnectAsync(SshDisconnectReason.ProtocolError);
	}
}
