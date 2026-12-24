// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBSSH002 // Strict key exchange is experimental.

using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.IO.Pipelines;

using GoldBull.Ssh.Protocol.Doubles;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Protocol.Algorithms;

/// <summary>What the transport does with the shape a cipher declares (RFC 4251 section 9.3.1).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PluggedCipherTests
{
	private const string NAME = "shape@goldbull.test";

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-CIPHER-010")]
	public async Task IgnorePacket_GoesBeforeData_OnlyWhereTheNextIvShows(bool exposed)
	{
		await using PeerSession session = new();
		SshServerTransportOptions options = PeerSession.ServerOptions();
		options.Registry.Ciphers.Replace(new PlainCipher(TestRegistry.CIPHER) { ExposesNextIv = exposed });
		await using SshTransport transport = await session.ConnectServerAsync(options);

		await transport.SendAsync(new SshMessage(SshMessageNumbers.CHANNEL_DATA, new byte[] { 1 }), session.Token);

		if (exposed)
		{
			await session.ExpectAsync(SshMessageNumbers.IGNORE);
		}

		await session.ExpectAsync(SshMessageNumbers.CHANNEL_DATA);
	}

	[Fact]
	[Trait("Case", "TC-CIPHER-027")]
	public async Task DeclaredShape_IsFollowedOnAConnection()
	{
		await using PeerSession session = new();
		ShapeCipher clientCipher = new(NAME);
		ShapeCipher serverCipher = new(NAME);
		(SshTransport client, SshTransport server) = await ConnectAsync(session, clientCipher, serverCipher);
		await using SshTransport connected = client;
		await using SshTransport accepted = server;

		await connected.SendAsync(new SshMessage(SshMessageNumbers.GLOBAL_REQUEST, new byte[] { 1 }), session.Token);
		Assert.Equal([1], (await accepted.ReceiveAsync(session.Token)).Body.ToArray());
		await accepted.SendAsync(new SshMessage(SshMessageNumbers.GLOBAL_REQUEST, new byte[] { 2 }), session.Token);
		Assert.Equal([2], (await connected.ReceiveAsync(session.Token)).Body.ToArray());

		Assert.Null(connected.Algorithms?.MacClientToServer);
		Assert.Null(connected.Algorithms?.MacServerToClient);
		Assert.All(clientCipher.Keys, static key => Assert.Equal((128, 0), (key.Key.Length, key.IvLength)));
		Assert.Equal(
			clientCipher.Packets.Where(static packet => packet.Outbound).Select(static packet => packet.SequenceNumber),
			serverCipher.Packets.Where(static packet => !packet.Outbound).Select(static packet => packet.SequenceNumber));
	}

	[Fact]
	[Trait("Case", "TC-CIPHER-027")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The writer and the reader own and dispose the transforms.")]
	public async Task SeparateLength_IsReadFromItsFourBytesAlone()
	{
		ShapeCipher cipher = new(NAME);
		byte[] key = new byte[64];
		byte[] payload = [SshMessageNumbers.IGNORE, 1, 2, 3];
		byte[] wire = await PacketWire.WriteAsync(writer => writer.Protect(cipher, cipher.CreateEncryptor(key, [])), 0, payload);
		Pipe pipe = new();
		SshPacketReader reader = new(pipe.Reader, new SshLimits());
		reader.Protect(cipher, cipher.CreateDecryptor(key, []));
		await pipe.Writer.WriteAsync(wire.AsMemory(0, 4), TestContext.Current.CancellationToken);
		Task<byte[]> read = PacketWire.ReadAsync(reader);

		for (int attempt = 0; attempt < 100 && cipher.Prefixes.IsEmpty; attempt++)
		{
			await Task.Delay(20, TestContext.Current.CancellationToken);
		}

		Assert.Equal(4, Assert.Single(cipher.Prefixes));
		Assert.False(read.IsCompleted);
		await pipe.Writer.WriteAsync(wire.AsMemory(4), TestContext.Current.CancellationToken);
		Assert.Equal(payload, await read);
		Assert.Equal(0, (wire.Length - 4 - ShapeCipher.TAG) % 8);
	}

	// Eight bytes after a length that is encrypted apart and not aligned are one block with 4 bytes of padding: under the
	// 16 bytes a packet otherwise has, which is what we go on sending.
	[Theory]
	[InlineData(1)]
	[InlineData(3)]
	[Trait("Case", "TC-TRANSPORT-076")]
	public async Task LengthEncryptedApart_TakesAPacketOfOneBlock(int payloadLength)
	{
		byte[] payload = new byte[payloadLength];
		payload[0] = SshMessageNumbers.IGNORE;
		ShapeCipher cipher = new(NAME);
		byte[] key = new byte[64];
		byte[] packet = new byte[12];
		BinaryPrimitives.WriteUInt32BigEndian(packet, 8);
		packet[4] = (byte)(7 - payload.Length);
		payload.CopyTo(packet, 5);
		byte[] tag = new byte[ShapeCipher.TAG];

		using (ISshPacketEncryptor encryptor = cipher.CreateEncryptor(key, []))
		{
			encryptor.Encrypt(0, packet, tag);
		}

		SshPacketReader reader = PacketWire.Reader([.. packet, .. tag], inbound => inbound.Protect(cipher, cipher.CreateDecryptor(key, [])));

		Assert.Equal(payload, await PacketWire.ReadAsync(reader));

		byte[] sent = await PacketWire.WriteAsync(writer => writer.Protect(cipher, cipher.CreateEncryptor(key, [])), 0, payload);

		Assert.Equal(20 + ShapeCipher.TAG, sent.Length);
	}

	[Theory]
	[InlineData(SshPacketLengthEncoding.EncryptedSeparately, 0u, SshDisconnectReason.MacError)]
	[InlineData(SshPacketLengthEncoding.Clear, 8u, SshDisconnectReason.ProtocolError)]
	[Trait("Case", "TC-TRANSPORT-076")]
	public async Task PacketUnderTheMinimum_IsOtherwiseRefused(SshPacketLengthEncoding encoding, uint length, SshDisconnectReason reason)
	{
		ShapeCipher cipher = new(NAME) { LengthEncoding = encoding };
		byte[] key = new byte[64];
		byte[] packet = new byte[sizeof(uint) + (int)length];
		BinaryPrimitives.WriteUInt32BigEndian(packet, length);
		byte[] tag = new byte[ShapeCipher.TAG];

		if (encoding == SshPacketLengthEncoding.EncryptedSeparately)
		{
			using ISshPacketEncryptor encryptor = cipher.CreateEncryptor(key, []);
			encryptor.Encrypt(0, packet, tag);
		}

		SshPacketReader reader = PacketWire.Reader([.. packet, .. tag], inbound => inbound.Protect(cipher, cipher.CreateDecryptor(key, [])));

		await PacketWire.RefusedAsync(reader, reason);
	}

	[Fact]
	[Trait("Case", "TC-CIPHER-028")]
	public async Task CipherThatRequiresStrictKeyExchange_UsesIt_AndItsRemovalIsReported()
	{
		await using PeerSession session = new();
		ShapeCipher cipher = new(NAME) { RequiresStrictKeyExchange = true };
		(SshTransport client, SshTransport server) = await ConnectAsync(session, cipher, new ShapeCipher(NAME) { RequiresStrictKeyExchange = true });
		await using SshTransport connected = client;
		await using SshTransport accepted = server;

		Assert.Equal(NAME, connected.Algorithms?.CipherClientToServer);
		Assert.True(connected.IsStrictKeyExchange);

		SshClientTransportOptions removed = PeerSession.ClientOptions();
		removed.Registry.Ciphers.Insert(0, cipher);
		removed.StrictKeyExchange = false;

		Assert.ThrowsAny<ArgumentException>(removed.Validate);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-CIPHER-028")]
	public async Task CipherThatRequiresStrictKeyExchange_WithAPeerWithoutIt_FailsTheExchange(bool sutIsServer)
	{
		await using PeerSession session = new();
		ShapeCipher cipher = new(NAME) { RequiresStrictKeyExchange = true };
		SshServerTransportOptions server = PeerSession.ServerOptions();
		server.Registry.Ciphers.Insert(0, cipher);
		SshClientTransportOptions client = PeerSession.ClientOptions();
		client.Registry.Ciphers.Insert(0, cipher);
		Task<SshTransport> transport = sutIsServer ? session.StartServer(server) : session.StartClient(client);
		await session.ExchangeIdentificationAsync();
		await session.ExchangeKexInitAsync(new PeerKexInit { CipherClientToServer = [NAME], CipherServerToClient = [NAME] });

		await session.ExpectDisconnectAsync(SshDisconnectReason.KeyExchangeFailed);

		SshNegotiationException exception = await Assert.ThrowsAsync<SshNegotiationException>(() => transport);
		Assert.Equal(SshAlgorithmCategory.Cipher, exception.Category);
	}

	[Fact]
	[Trait("Case", "TC-CIPHER-029")]
	public void CipherThatDeclaresNoSizes_StopsTheHost()
	{
		using ServiceProvider provider = DefaultServer.Host(static scope => scope.AddCipher(
			TestHost.OWNER,
			new ShapeCipher(NAME) { KeyLength = 0, BlockSize = 0, TagLength = 0 }));

		Assert.Throws<OptionsValidationException>(() => TestHost.Start(provider));
	}

	private static async Task<(SshTransport Client, SshTransport Server)> ConnectAsync(PeerSession session, ShapeCipher client, ShapeCipher server)
	{
		SshClientTransportOptions clientOptions = PeerSession.ClientOptions();
		clientOptions.Registry.Ciphers.Insert(0, client);
		SshServerTransportOptions serverOptions = PeerSession.ServerOptions();
		serverOptions.Registry.Ciphers.Insert(0, server);
		Task<SshTransport> accepting = SshTransport.AcceptAsync(session.PeerEnd, serverOptions, session.Token).AsTask();
		SshTransport connected = await SshTransport.ConnectAsync(session.SutEnd, clientOptions, session.Token);

		return (connected, await accepting);
	}
}
