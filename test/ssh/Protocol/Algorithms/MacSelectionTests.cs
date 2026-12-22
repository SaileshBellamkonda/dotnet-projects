// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Doubles;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Protocol.Algorithms;

/// <summary>Which MACs are offered, and what a connection does with the one it negotiated (RFC 4253 section 6.4).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class MacSelectionTests
{
	private const string NAME = "recording-mac@goldbull.test";

	[Fact]
	[Trait("Case", "TC-MAC-001")]
	public async Task DefaultMacs_AreSha2AndTheAeadNames()
	{
		Assert.Equal((32, 32), (SshHmacSha2.Sha256.KeyLength, SshHmacSha2.Sha256.TagLength));
		Assert.Equal((64, 64), (SshHmacSha2.Sha512.KeyLength, SshHmacSha2.Sha512.TagLength));
		using ServiceProvider provider = DefaultServer.Host();
		await using PeerSession session = new();
		SshClientTransportOptions options = PeerSession.ClientOptions();
		options.Registry = TestHost.Registry(provider);
		_ = session.StartClient(options);
		await session.ExchangeIdentificationAsync();

		SshKeyExchangeInit init = SshKeyExchangeInit.Parse(await session.ReadKexInitAsync());

		string[] expected = [SshMacNames.HMAC_SHA2_256, SshMacNames.HMAC_SHA2_512, SshCipherNames.AEAD_AES_128_GCM, SshCipherNames.AEAD_AES_256_GCM];
		Assert.Equal(expected.Order(StringComparer.Ordinal), init.MacClientToServer.Order(StringComparer.Ordinal));
		Assert.Equal(expected.Order(StringComparer.Ordinal), init.MacServerToClient.Order(StringComparer.Ordinal));
	}

	// Waits for AES-CTR: without it no cipher is shared, which ends the connection before the MACs are compared.
	[Fact]
	[Trait("Case", "TC-MAC-011")]
	[Trait("Category", "Pending")]
	public async Task PeerWithOnlyLegacyMacs_GetsAKeyExchangeFailure() =>
		await AssertMacRefusedAsync("hmac-sha1", "hmac-sha1-96", "hmac-md5", "hmac-md5-96");

	// Waits for AES-CTR: without it no cipher is shared, which ends the connection before the MACs are compared.
	[Fact]
	[Trait("Case", "TC-MAC-014")]
	[Trait("Category", "Pending")]
	public async Task PeerWithOnlyNone_GetsAKeyExchangeFailure() => await AssertMacRefusedAsync("none");

	[Fact]
	[Trait("Case", "TC-MAC-006")]
	public async Task FlippedTagBit_DisconnectsWithoutDelivering()
	{
		await using PeerSession session = new() { UsesMac = true };
		SshServerTransportOptions options = PeerSession.ServerOptions();
		options.Registry.Ciphers.Replace(Separate());
		await using SshTransport transport = await session.ConnectServerAsync(options);
		byte[] frame = new PeerPacketFrame { Payload = new byte[] { SshMessageNumbers.GLOBAL_REQUEST, 1 } }.ToArray();
		byte[] tag = SequenceMac.Tag(session.SendSequenceNumber, frame);
		tag[0] ^= 1;

		await session.Peer.SendBytesAsync((byte[])[.. frame, .. tag], session.Token);

		await session.ExpectDisconnectAsync(SshDisconnectReason.MacError);
		await Assert.ThrowsAnyAsync<SshException>(() => transport.ReceiveAsync(session.Token).AsTask());
	}

	[Fact]
	[Trait("Case", "TC-MAC-016")]
	public async Task PluggedMac_GetsItsKeyTheSequenceNumberAndThePacket()
	{
		await using PeerSession session = new() { UsesMac = true };
		RecordingMac mac = new(NAME);
		ToySigner signer = new(TestRegistry.HOST_KEY);
		SshServerTransportOptions options = Server(mac);
		options.HostKeys = [signer];
		PeerKexInit init = new() { MacClientToServer = [NAME], MacServerToClient = [NAME] };
		await using SshTransport transport = await session.ConnectServerAsync(options, init);

		await transport.SendAsync(new SshMessage(SshMessageNumbers.GLOBAL_REQUEST, new byte[] { 1 }), session.Token);
		byte[] length = await session.Peer.ReadBytesAsync(4, session.Token);
		byte[] rest = await session.Peer.ReadBytesAsync((int)BinaryPrimitives.ReadUInt32BigEndian(length), session.Token);
		byte[] tag = await session.Peer.ReadBytesAsync(32, session.Token);
		byte[] frame = [.. length, .. rest];

		byte[] secret = KexPeer.Str(ToyKeyExchange.SharedSecret.Span);
		byte[] fields =
		[
			.. KexPeer.Str(signer.PublicKey.Blob.Span),
			.. KexPeer.Str(ToyKeyExchange.ClientValue.Span),
			.. KexPeer.Str(ToyKeyExchange.ServerValue.Span),
		];
		byte[] hash = KexPeer.ExchangeHash(HashAlgorithmName.SHA256, session, init, sutIsServer: true, fields, secret);
		Assert.Equal(
			((char[])['E', 'F']).Select(purpose => Convert.ToHexString(KexPeer.Derive(HashAlgorithmName.SHA256, secret, hash, purpose, hash, mac.KeyLength))).Order(StringComparer.Ordinal),
			mac.Keys.Order(StringComparer.Ordinal));
		Assert.Contains((session.ReceiveSequenceNumber, Convert.ToHexString(frame)), mac.Computed);
		Assert.Equal(SequenceMac.Tag(session.ReceiveSequenceNumber, frame), tag);
	}

	// Waits for the transport to end with MAC_ERROR when a plugged-in MAC throws.
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-MAC-017")]
	public async Task PluggedMacThatFails_IsAMacError(bool throws)
	{
		await using PeerSession session = new() { UsesMac = true };
		RecordingMac mac = new(NAME)
		{
			Refuses = !throws,
			Failure = throws ? new InvalidOperationException("The MAC failed.") : null,
		};
		PeerKexInit init = new() { MacClientToServer = [NAME], MacServerToClient = [NAME] };
		await using SshTransport transport = await session.ConnectServerAsync(Server(mac), init);

		await session.SendAsync([SshMessageNumbers.GLOBAL_REQUEST]);

		await session.ExpectDisconnectAsync(SshDisconnectReason.MacError);
	}

	// A reason that may not be sent must not reach the DISCONNECT, whatever the plug-in puts into its exception.
	[Theory]
	[InlineData(null, SshDisconnectReason.MacError)]
	[InlineData((SshDisconnectReason)4, SshDisconnectReason.ByApplication)]
	[InlineData((SshDisconnectReason)100, SshDisconnectReason.ByApplication)]
	[Trait("Case", "TC-MAC-017")]
	public async Task PluggedMacThatCannotMakeATag_EndsTheConnection(SshDisconnectReason? thrown, SshDisconnectReason expected)
	{
		await using PeerSession session = new() { UsesMac = true };
		RecordingMac mac = new(NAME)
		{
			ComputeFailure = thrown is null
				? new InvalidOperationException("The MAC failed.")
				: new SshException("The MAC failed.") { DisconnectReason = thrown },
		};
		PeerKexInit init = new() { MacClientToServer = [NAME], MacServerToClient = [NAME] };
		await using SshTransport transport = await session.ConnectServerAsync(Server(mac), init);

		SshDisconnectedException exception = await Assert.ThrowsAsync<SshDisconnectedException>(
			async () => await transport.SendAsync(new SshMessage(SshMessageNumbers.GLOBAL_REQUEST, default), session.Token));

		Assert.Equal(expected, exception.DisconnectReason);
		Assert.Empty(await session.Peer.ReadToEndAsync(session.Token));
	}

	// Skipping the MAC after a failed decryption would tell the peer by the time taken which of the two failed.
	[Fact]
	[Trait("Case", "TC-MAC-017")]
	public async Task PacketThatFailsToDecrypt_IsStillGivenToTheMac()
	{
		await using PeerSession session = new() { UsesMac = true };
		RecordingMac mac = new(NAME);
		SshServerTransportOptions options = Server(mac);
		options.Registry.Ciphers.Replace(new PlainCipher(TestRegistry.CIPHER) { MacMode = SshCipherMacMode.Separate, Refuses = true });
		PeerKexInit init = new() { MacClientToServer = [NAME], MacServerToClient = [NAME] };
		await using SshTransport transport = await session.ConnectServerAsync(options, init);

		await session.SendAsync([SshMessageNumbers.GLOBAL_REQUEST]);

		await session.ExpectDisconnectAsync(SshDisconnectReason.MacError);
		Assert.Single(mac.Verified);
	}

	private static PlainCipher Separate() => new(TestRegistry.CIPHER) { MacMode = SshCipherMacMode.Separate };

	private static SshServerTransportOptions Server(RecordingMac mac)
	{
		SshServerTransportOptions options = PeerSession.ServerOptions();
		options.Registry.Ciphers.Replace(Separate());
		options.Registry.Macs.Add(mac);

		return options;
	}

	private static async Task AssertMacRefusedAsync(params string[] macs)
	{
		using ServiceProvider provider = DefaultServer.Host();

		await DefaultServer.AssertRefusesAsync(
			TestHost.Registry(provider),
			DefaultServer.Init() with { MacClientToServer = macs, MacServerToClient = macs },
			SshAlgorithmCategory.Mac);
	}
}
