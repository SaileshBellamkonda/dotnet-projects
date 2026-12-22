// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

using GoldBull.Ssh.Certificates.X509.Doubles;

using Microsoft.Extensions.DependencyInjection;

using static GoldBull.Ssh.Certificates.X509.SshX509AlgorithmNames;

namespace GoldBull.Ssh.Certificates.X509;

public sealed partial class X509Tests
{
	private const string CLIENT_PURPOSE = "1.3.6.1.5.5.7.3.21";
	private const string SERVER_PURPOSE = "1.3.6.1.5.5.7.3.22";
	private const string ADDRESS = "192.0.2.10";

	// The method-specific numbers of RFC 5656 section 7.1.
	private const byte KEX_ECDH_INIT = 30;
	private const byte KEX_ECDH_REPLY = 31;

	[Theory]
	[InlineData(X509KeyUsageFlags.DigitalSignature, true)]
	[InlineData(X509KeyUsageFlags.KeyAgreement, false)]
	[InlineData(null, true)]
	[Trait("Case", "TC-X509-018")]
	public async Task KeyUsage_WhenPresent_HasDigitalSignature(X509KeyUsageFlags? usage, bool accepted)
	{
		TestIdentity alice = _intermediate.Issue("alice", ForHost with { KeyUsage = usage });
		BlobSigner signer = BlobSigner.For(X509V3_ECDSA_SHA2_NISTP256, alice, _intermediate.Certificate);

		HostKeyOutcome outcome = await CheckHostKeyAsync(signer);

		Assert.Equal(accepted, outcome.ClientFailure is null);
		Assert.Equal(accepted, await LogsInAsync(signer));
	}

	[Theory]
	[InlineData(new[] { CLIENT_PURPOSE }, false, true)]
	[InlineData(new[] { SERVER_PURPOSE }, true, false)]
	[InlineData(new string[0], true, true)]
	[InlineData(new[] { CLIENT_PURPOSE, SERVER_PURPOSE }, true, true)]
	[Trait("Case", "TC-X509-019")]
	public async Task ExtendedKeyUsage_DecidesWhoMayUseACertificate(string[] purposes, bool asHost, bool asUser)
	{
		TestIdentity alice = _intermediate.Issue("alice", ForHost with { ExtendedKeyUsage = purposes });
		BlobSigner signer = BlobSigner.For(X509V3_ECDSA_SHA2_NISTP256, alice, _intermediate.Certificate);

		HostKeyOutcome outcome = await CheckHostKeyAsync(signer);

		Assert.Equal(asHost, outcome.ClientFailure is null);
		Assert.Equal(asUser, await LogsInAsync(signer));
	}

	[Fact]
	[Trait("Case", "TC-X509-020")]
	public async Task ExchangeHash_CoversTheCertificatesAndResponsesAsSent()
	{
		TestIdentity server = _intermediate.Issue("server", ForHost);
		byte[] response = TestOcsp.Response(_intermediate, server.Certificate);
		byte[] blob = TestBlob.Write(X509V3_ECDSA_SHA2_NISTP256, TestBlob.Encode(server.Certificate, _intermediate.Certificate), response);
		using SshEcdsaPrivateKey key = new((ECDsa)server.Key);
		SshX509Signer signer = new(X509V3_ECDSA_SHA2_NISTP256, [server.Certificate, _intermediate.Certificate], key, [response]);
		RawKeyExchange exchange = await RawKeyExchangeAsync(signer);

		Assert.Equal(blob, exchange.HostKey);
		PeerDataReader signature = new(exchange.Signature);
		Assert.Equal("ecdsa-sha2-nistp256", signature.ReadText());
		using ECDsa publicKey = server.Certificate.GetECDsaPublicKey()!;
		Assert.True(publicKey.VerifyData(exchange.Hash, ReadPair(signature.ReadString()), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
	}

	[Theory]
	[InlineData(HOST)]
	[InlineData(ADDRESS)]
	[Trait("Case", "TC-X509-021")]
	public async Task HostName_MatchesTheSubjectAlternativeName(string hostName)
	{
		CertificateShape shape = new() { DnsNames = [HOST], Addresses = [IPAddress.Parse(ADDRESS)] };
		TestIdentity server = _intermediate.Issue("server", shape);

		HostKeyOutcome outcome = await CheckHostKeyAsync(
			BlobSigner.For(X509V3_ECDSA_SHA2_NISTP256, server, _intermediate.Certificate),
			hostName: hostName);

		Assert.Null(outcome.ClientFailure);
	}

	[Theory]
	[InlineData("other.example.test", true, false)]
	[InlineData(ADDRESS, true, false)]
	[InlineData("other.example.test", false, true)]
	[Trait("Case", "TC-X509-022")]
	public async Task NameMismatch_IsRefused(string hostName, bool checkName, bool accepted)
	{
		TestIdentity server = _intermediate.Issue(HOST, ForHost);
		SshX509HostKeyOptions options = HostOptions();
		options.CheckHostName = checkName;

		HostKeyOutcome outcome = await CheckHostKeyAsync(
			BlobSigner.For(X509V3_ECDSA_SHA2_NISTP256, server, _intermediate.Certificate),
			options,
			hostName: hostName);

		Assert.Equal(accepted, outcome.ClientFailure is null);
		Assert.Equal(accepted ? null : SshDisconnectReason.HostKeyNotVerifiable, outcome.Reason);
	}

	[Fact]
	[Trait("Case", "TC-X509-023")]
	public async Task NameCheckTurnedOff_AcceptsACertificateWithNoName()
	{
		TestIdentity server = _intermediate.Issue("server");
		SshX509HostKeyOptions options = HostOptions();
		options.CheckHostName = false;

		HostKeyOutcome outcome = await CheckHostKeyAsync(BlobSigner.For(X509V3_ECDSA_SHA2_NISTP256, server, _intermediate.Certificate), options);

		Assert.Null(outcome.ClientFailure);
	}

	[Fact]
	[Trait("Case", "TC-X509-024")]
	public async Task WithNoMapping_NoCertificateAuthenticates()
	{
		TestIdentity alice = _intermediate.Issue("alice");
		SshX509UserKeyOptions options = UserOptions();
		options.UserMapper = null;

		Assert.False(await LogsInAsync(BlobSigner.For(X509V3_ECDSA_SHA2_NISTP256, alice, _intermediate.Certificate), options));
	}

	[Theory]
	[InlineData("bob", true)]
	[InlineData("alice", false)]
	[Trait("Case", "TC-X509-025")]
	public async Task CertificateOfAnotherUser_IsRefused(string requested, bool accepted)
	{
		TestIdentity bob = _intermediate.Issue("bob");

		Assert.Equal(accepted, await LogsInAsync(BlobSigner.For(X509V3_ECDSA_SHA2_NISTP256, bob, _intermediate.Certificate), userName: requested));
	}

	[Fact]
	[Trait("Case", "TC-X509-026")]
	public async Task SignatureOfAnotherKey_IsRefused()
	{
		TestIdentity alice = _intermediate.Issue("alice", ForHost);
		using ECDsa other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		byte[] blob = TestBlob.Write(X509V3_ECDSA_SHA2_NISTP256, TestBlob.Encode(alice.Certificate, _intermediate.Certificate));
		BlobSigner signer = new(X509V3_ECDSA_SHA2_NISTP256, blob, other);

		HostKeyOutcome outcome = await CheckHostKeyAsync(signer);

		Assert.IsType<SshDisconnectedException>(outcome.ClientFailure);
		Assert.Equal(SshDisconnectReason.KeyExchangeFailed, outcome.Reason);
		Assert.False(await LogsInAsync(signer));
	}

	/// <summary>The two integers of an ECDSA signature as the fixed-width pair .NET verifies.</summary>
	private static byte[] ReadPair(ReadOnlyMemory<byte> integers)
	{
		PeerDataReader reader = new(integers);
		byte[] pair = new byte[64];

		for (int half = 0; half < 2; half++)
		{
			ReadOnlySpan<byte> value = reader.ReadString().Span.TrimStart((byte)0);
			value.CopyTo(pair.AsSpan((half * 32) + 32 - value.Length));
		}

		return pair;
	}

	/// <summary>
	/// An ecdh-sha2-nistp256 exchange of RFC 5656 section 4 by hand, with the exchange hash computed from the bytes
	/// the server sent.
	/// </summary>
	private async Task<RawKeyExchange> RawKeyExchangeAsync(ISshSigner hostKey)
	{
		ServiceCollection services = new();
		services.AddSsh().ConfigureAlgorithms(scope => scope.AddX509Algorithms(OWNER));
		await using ServiceProvider provider = services.BuildServiceProvider();
		(InMemoryCarrier client, InMemoryCarrier server) = InMemoryCarrier.CreatePair();
		using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
		Task<SshTransport> accepting = SshTransport.AcceptAsync(
			server,
			new SshServerTransportOptions { Registry = provider.GetRequiredService<ISshRegistry>(), HostKeys = [hostKey] },
			stop.Token).AsTask();
		await using ScriptedPeer peer = new(client);
		await peer.SendLineAsync(ScriptedPeer.IDENTIFICATION, Token);
		byte[] serverVersion = await peer.ReadLineAsync(Token);
		byte[] serverInit = await peer.ReadPacketAsync(Token);
		byte[] clientInit = KeyExchangeInit(serverInit, X509V3_ECDSA_SHA2_NISTP256);
		await peer.SendPacketAsync(clientInit, Token);

		using ECDiffieHellman agreement = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
		ECParameters mine = agreement.ExportParameters(includePrivateParameters: false);
		byte[] point = [4, .. mine.Q.X!, .. mine.Q.Y!];
		await peer.SendPacketAsync(new PeerDataWriter().WriteByte(KEX_ECDH_INIT).WriteString(point).ToArray(), Token);

		PeerDataReader reply = new(await peer.ReadPacketAsync(Token));
		Assert.Equal(KEX_ECDH_REPLY, reply.ReadByte());
		byte[] sentHostKey = reply.ReadString().ToArray();
		byte[] serverPoint = reply.ReadString().ToArray();
		byte[] signature = reply.ReadString().ToArray();

		using ECDiffieHellman theirs = ECDiffieHellman.Create(new ECParameters
		{
			Curve = ECCurve.NamedCurves.nistP256,
			Q = new ECPoint { X = serverPoint[1..33], Y = serverPoint[33..] },
		});
		byte[] secret = agreement.DeriveRawSecretAgreement(theirs.PublicKey);

		PeerDataWriter hashed = new PeerDataWriter()
			.WriteString(ScriptedPeer.IDENTIFICATION)
			.WriteString(serverVersion.AsSpan().TrimEnd("\r\n"u8))
			.WriteString(clientInit)
			.WriteString(serverInit)
			.WriteString(sentHostKey)
			.WriteString(point)
			.WriteString(serverPoint)
			.WriteMpint(new System.Numerics.BigInteger(secret, isUnsigned: true, isBigEndian: true));
		await stop.CancelAsync();
		await ((Task)accepting).ContinueWith(static _ => { }, TaskScheduler.Default);

		return new RawKeyExchange(sentHostKey, signature, SHA256.HashData(hashed.ToArray()));
	}

	private sealed record RawKeyExchange(byte[] HostKey, byte[] Signature, byte[] Hash);
}
