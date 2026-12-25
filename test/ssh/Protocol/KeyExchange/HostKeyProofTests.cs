// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Doubles;

namespace GoldBull.Ssh.Protocol.KeyExchange;

/// <summary>How the server proves that it holds its host key (RFC 5656 section 4; RFC 4253 sections 7 and 10).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HostKeyProofTests
{
	private enum Proof
	{
		Valid,
		OtherData,
		FlippedBit,
		OtherKey,
		OtherHash,
	}

	[Fact]
	[Trait("Case", "TC-KEX-009")]
	public async Task ValidSignature_Completes()
	{
		await using PeerSession session = new();
		Task<SshTransport> transport = await ReplyAsync(session, Proof.Valid);
		await session.SendAsync([SshMessageNumbers.NEWKEYS]);
		await session.ExpectAsync(SshMessageNumbers.NEWKEYS);

		await using SshTransport connected = await transport;
	}

	[Theory]
	[InlineData(1)]
	[InlineData(2)]
	[InlineData(3)]
	[Trait("Case", "TC-KEX-009")]
	public Task WrongSignature_EndsTheConnectionBeforeNewKeys(int proof) => AssertRefusedAsync((Proof)proof);

	[Fact]
	[Trait("Case", "TC-KEX-041")]
	public Task SignatureOverAHashOfAnotherFunction_IsRefused() => AssertRefusedAsync(Proof.OtherHash);

	[Fact]
	[Trait("Case", "TC-KEX-016")]
	public async Task ImplicitProof_HoldsTrafficUntilTheServiceIsAccepted()
	{
		await using PeerSession session = new();
		SshClientTransportOptions options = KexPeer.Client(new ToyKeyExchange("implicit@goldbull.test") { ServerProof = SshServerProof.Implicit }, new CryptoLog());
		await using SshTransport transport = await session.ConnectClientAsync(options, KexPeer.Init("implicit@goldbull.test"));
		Task service = transport.RequestServiceAsync("ssh-userauth", session.Token).AsTask();
		await session.ExpectAsync(SshMessageNumbers.SERVICE_REQUEST);
		Task sent = transport.SendAsync(new SshMessage(SshMessageNumbers.GLOBAL_REQUEST, default), session.Token).AsTask();
		Task<byte[]> next = session.ReadAsync();
		await Task.Delay(200, session.Token);
		Assert.False(next.IsCompleted);

		await session.SendAsync(new PeerDataWriter().WriteByte(SshMessageNumbers.SERVICE_ACCEPT).WriteString("ssh-userauth").ToArray());

		Assert.Equal(SshMessageNumbers.GLOBAL_REQUEST, (await next)[0]);
		await service;
		await sent;
	}

	// What a caller sends before it asks for the service waits too, and does not keep the request from going out.
	[Fact]
	[Trait("Case", "TC-KEX-016")]
	public async Task ImplicitProof_LetsTheServiceRequestPassWhatWasSentBeforeIt()
	{
		await using PeerSession session = new();
		SshClientTransportOptions options = KexPeer.Client(new ToyKeyExchange("implicit@goldbull.test") { ServerProof = SshServerProof.Implicit }, new CryptoLog());
		await using SshTransport transport = await session.ConnectClientAsync(options, KexPeer.Init("implicit@goldbull.test"));
		Task sent = transport.SendAsync(new SshMessage(SshMessageNumbers.GLOBAL_REQUEST, default), session.Token).AsTask();
		Task service = transport.RequestServiceAsync("ssh-userauth", session.Token).AsTask();
		await session.ExpectAsync(SshMessageNumbers.SERVICE_REQUEST);
		Assert.False(sent.IsCompleted);

		await session.SendAsync(new PeerDataWriter().WriteByte(SshMessageNumbers.SERVICE_ACCEPT).WriteString("ssh-userauth").ToArray());

		await session.ExpectAsync(SshMessageNumbers.GLOBAL_REQUEST);
		await service;
		await sent;
	}

	// Without a host key only a method that verifies the server itself leaves it authenticated (RFC 4462 section 2.1).
	[Theory]
	[InlineData(SshServerProof.HostSignature, false, "The server sent no host key.")]
	[InlineData(SshServerProof.Implicit, false, "The server sent no host key.")]
	[InlineData((SshServerProof)99, false, "The key exchange method declares no known proof of the server.")]
	[InlineData((SshServerProof)99, true, "The key exchange method declares no known proof of the server.")]
	[InlineData(SshServerProof.Method, false, null)]
	[Trait("Case", "TC-KEX-016")]
	public async Task MethodsProof_DecidesWhetherAServerWithoutAHostKeyIsTaken(SshServerProof proof, bool hostKey, string? refusal)
	{
		const string NAME = "proof@goldbull.test";
		await using PeerSession session = new();
		RecordingVerifier verifier = new();
		SshClientTransportOptions options = KexPeer.Client(new ToyKeyExchange(NAME) { ServerProof = proof }, new CryptoLog());
		options.HostKeyVerifier = verifier;
		Task<SshTransport> transport = session.StartClient(options);
		await session.ExchangeIdentificationAsync();
		await session.ExchangeKexInitAsync(KexPeer.Init(NAME));
		await session.ExpectAsync(ToyKeyExchange.CLIENT_MESSAGE);

		await session.SendAsync(new PeerDataWriter()
			.WriteByte(ToyKeyExchange.SERVER_MESSAGE)
			.WriteString(hostKey ? ToySigner.Blob(TestRegistry.HOST_KEY, "first") : [])
			.WriteString(ToyKeyExchange.ServerValue.Span)
			.WriteString(Array.Empty<byte>())
			.ToArray());

		if (refusal is not null)
		{
			await session.ExpectDisconnectAsync(SshDisconnectReason.KeyExchangeFailed);
			SshException exception = await Assert.ThrowsAnyAsync<SshException>(() => transport);
			Assert.Equal(refusal, exception.Message);

			return;
		}

		await session.SendAsync([SshMessageNumbers.NEWKEYS]);
		await session.ExpectAsync(SshMessageNumbers.NEWKEYS);
		await using SshTransport connected = await transport;

		Assert.True(connected.Protection.HasFlag(SshTransportProtections.ServerAuthentication));
		Assert.Empty(verifier.Asked);
	}

	// A verifier that is told the method proved the server may take any key. That holds only where the key is not what
	// proves the server; a method proven by the use of the new keys relies on the key, so it must not be told so.
	[Theory]
	[InlineData(SshServerProof.Method, true)]
	[InlineData(SshServerProof.Implicit, false)]
	[Trait("Case", "TC-KEX-016")]
	public async Task VerifierIsToldTheMethodProvedTheServer_OnlyWhenItDid(SshServerProof proof, bool told)
	{
		const string NAME = "proof@goldbull.test";
		await using PeerSession session = new();
		RecordingVerifier verifier = new();
		SshClientTransportOptions options = KexPeer.Client(new ToyKeyExchange(NAME) { ServerProof = proof }, new CryptoLog());
		options.HostKeyVerifier = verifier;
		Task<SshTransport> transport = session.StartClient(options);
		await session.ExchangeIdentificationAsync();
		await session.ExchangeKexInitAsync(KexPeer.Init(NAME));
		await session.ExpectAsync(ToyKeyExchange.CLIENT_MESSAGE);
		await session.SendAsync(new PeerDataWriter()
			.WriteByte(ToyKeyExchange.SERVER_MESSAGE)
			.WriteString(ToySigner.Blob(TestRegistry.HOST_KEY, "first"))
			.WriteString(ToyKeyExchange.ServerValue.Span)
			.WriteString(Array.Empty<byte>())
			.ToArray());
		await session.SendAsync([SshMessageNumbers.NEWKEYS]);
		await session.ExpectAsync(SshMessageNumbers.NEWKEYS);

		await using SshTransport connected = await transport;

		Assert.Equal(told, Assert.Single(verifier.Asked).ServerProvedByKeyExchange);
	}

	private static async Task<Task<SshTransport>> ReplyAsync(PeerSession session, Proof proof)
	{
		using EcdsaHostKey hostKey = new();
		using EcdsaHostKey other = new();
		using ECDiffieHellman ephemeral = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
		Task<SshTransport> transport = session.StartClient(KexPeer.Client(SshEcdhKeyExchange.NistP256, new CryptoLog(), SshEcdsaAlgorithm.NistP256));
		PeerKexInit init = KexPeer.Init(SshKeyExchangeNames.ECDH_SHA2_NISTP256, EcdsaHostKey.ALGORITHM);
		await session.ExchangeIdentificationAsync();
		await session.ExchangeKexInitAsync(init);
		PeerDataReader request = new(await session.ExpectAsync(ToyKeyExchange.CLIENT_MESSAGE));
		request.ReadByte();
		byte[] clientPoint = request.ReadString().ToArray();

		byte[] point = KexPeer.Point(ephemeral);
		byte[] blob = hostKey.PublicKey.Blob.ToArray();
		byte[] fields = [.. KexPeer.Str(blob), .. KexPeer.Str(clientPoint), .. KexPeer.Str(point)];
		HashAlgorithmName hash = proof == Proof.OtherHash ? HashAlgorithmName.SHA512 : HashAlgorithmName.SHA256;
		byte[] exchangeHash = KexPeer.ExchangeHash(hash, session, init, sutIsServer: false, fields, KexPeer.Mpint(KexPeer.Agree(ephemeral, clientPoint)));

		if (proof == Proof.OtherData)
		{
			exchangeHash[0] ^= 1;
		}

		byte[] signature = (proof == Proof.OtherKey ? other : hostKey).Sign(exchangeHash);

		if (proof == Proof.FlippedBit)
		{
			signature[^1] ^= 1;
		}

		await session.SendAsync(new PeerDataWriter()
			.WriteByte(ToyKeyExchange.SERVER_MESSAGE)
			.WriteString(blob)
			.WriteString(point)
			.WriteString(signature)
			.ToArray());

		return transport;
	}

	private static async Task AssertRefusedAsync(Proof proof)
	{
		await using PeerSession session = new();
		Task<SshTransport> transport = await ReplyAsync(session, proof);

		// Read directly, so that a NEWKEYS sent before the check would be seen.
		PeerDataReader disconnect = new(await session.ExpectAsync(SshMessageNumbers.DISCONNECT));
		disconnect.ReadByte();
		Assert.Equal((uint)SshDisconnectReason.KeyExchangeFailed, disconnect.ReadUInt32());
		SshException exception = await Assert.ThrowsAnyAsync<SshException>(() => transport);
		Assert.Equal("The signature of the server is not valid.", exception.Message);
	}
}
