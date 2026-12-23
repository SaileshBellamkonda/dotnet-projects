// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

using GoldBull.Ssh.Certificates.X509.Doubles;

using static GoldBull.Ssh.Certificates.X509.SshX509AlgorithmNames;

namespace GoldBull.Ssh.Certificates.X509;

public sealed partial class X509Tests
{
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-X509-008")]
	public async Task ChainOutOfOrder_IsMalformed(bool intermediateFirst)
	{
		TestAuthority second = _intermediate.CreateIntermediate("CN=second intermediate");
		TestIdentity alice = second.Issue("alice", ForHost);
		X509Certificate2[] chain = intermediateFirst
			? [second.Certificate, alice.Certificate, _intermediate.Certificate]
			: [alice.Certificate, _intermediate.Certificate, second.Certificate];
		byte[] blob = TestBlob.Write(X509V3_ECDSA_SHA2_NISTP256, TestBlob.Encode(chain));

		await AssertMalformedBothWaysAsync(new BlobSigner(X509V3_ECDSA_SHA2_NISTP256, blob, alice.Key), X509V3_ECDSA_SHA2_NISTP256, blob);
	}

	[Fact]
	[Trait("Case", "TC-X509-009")]
	public async Task LeafOfAnotherCurve_IsMalformed()
	{
		TestIdentity alice = _intermediate.Issue("alice", ForHost, ECCurve.NamedCurves.nistP384);
		byte[] blob = TestBlob.Write(X509V3_ECDSA_SHA2_NISTP256, TestBlob.Encode(alice.Certificate, _intermediate.Certificate));

		await AssertMalformedBothWaysAsync(new BlobSigner(X509V3_ECDSA_SHA2_NISTP256, blob, alice.Key), X509V3_ECDSA_SHA2_NISTP256, blob);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-X509-010")]
	public async Task ConfiguredChain_SendsEveryIntermediate_AndVerifiesWithOrWithoutTheRoot(bool withRoot)
	{
		TestAuthority second = _intermediate.CreateIntermediate("CN=second intermediate");
		TestIdentity server = second.Issue("server", ForHost);
		using SshEcdsaPrivateKey key = new((ECDsa)server.Key);
		X509Certificate2[] chain = withRoot
			? [server.Certificate, second.Certificate, _intermediate.Certificate, _root.Certificate]
			: [server.Certificate, second.Certificate, _intermediate.Certificate];
		SshX509Signer signer = new(X509V3_ECDSA_SHA2_NISTP256, chain, key);
		Capture capture = new(new SshX509HostKeyVerifier(HostOptions()));

		HostKeyOutcome outcome = await HostKeyCheck.RunAsync(signer, capture, Token);

		Assert.Null(outcome.ClientFailure);
		PeerDataReader blob = new(capture.Key!.Blob);
		blob.ReadText();
		byte[][] sent = new byte[blob.ReadUInt32()][];

		for (int index = 0; index < sent.Length; index++)
		{
			sent[index] = blob.ReadString().ToArray();
		}

		Assert.InRange(sent.Length, 3, chain.Length);
		Assert.Equal(server.Certificate.RawData, sent[0]);
		Assert.Equal(second.Certificate.RawData, sent[1]);
		Assert.Equal(_intermediate.Certificate.RawData, sent[2]);
	}

	[Fact]
	[Trait("Case", "TC-X509-011")]
	public async Task MissingIntermediate_IsRefused()
	{
		TestIdentity alice = _intermediate.Issue("alice", ForHost);

		await AssertRefusedBothWaysAsync(BlobSigner.For(X509V3_ECDSA_SHA2_NISTP256, alice), alice);
	}

	[Fact]
	[Trait("Case", "TC-X509-012")]
	public async Task UntrustedRoot_IsRefused()
	{
		using TestAuthority other = TestAuthority.CreateRoot("CN=other root");
		TestAuthority issuer = other.CreateIntermediate();
		TestIdentity alice = issuer.Issue("alice", ForHost);

		await AssertRefusedBothWaysAsync(BlobSigner.For(X509V3_ECDSA_SHA2_NISTP256, alice, issuer.Certificate), alice);
	}

	[Fact]
	[Trait("Case", "TC-X509-012")]
	public async Task UntrustedRoot_SentByThePeer_IsStillUntrusted()
	{
		using TestAuthority other = TestAuthority.CreateRoot("CN=other root");
		TestIdentity alice = other.Issue("alice", ForHost);

		await AssertRefusedBothWaysAsync(BlobSigner.For(X509V3_ECDSA_SHA2_NISTP256, alice, other.Certificate), alice);
	}

	[Fact]
	[Trait("Case", "TC-X509-012")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The identity owns the key it is given.")]
	public async Task CertificateIssuedByAnEndEntity_IsRefused()
	{
		TestIdentity bob = _intermediate.Issue("bob");
		using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		CertificateRequest request = new("CN=alice", key, HashAlgorithmName.SHA256);
		SubjectAlternativeNameBuilder names = new();
		names.AddDnsName(HOST);
		request.CertificateExtensions.Add(names.Build());
		using X509Certificate2 forged = request.Create(
			bob.Certificate.SubjectName,
			X509SignatureGenerator.CreateForECDsa((ECDsa)bob.Key),
			TestAuthority.NOW.AddDays(-1),
			TestAuthority.NOW.AddDays(1),
			[0x20]);
		using TestIdentity alice = new(X509CertificateLoader.LoadCertificate(forged.RawData), ECDsa.Create(key.ExportParameters(includePrivateParameters: true)));

		await AssertRefusedBothWaysAsync(
			BlobSigner.For(X509V3_ECDSA_SHA2_NISTP256, alice, bob.Certificate, _intermediate.Certificate),
			alice);
	}

	[Theory]
	[InlineData(3)]
	[InlineData(30)]
	[InlineData(-1)]
	[Trait("Case", "TC-X509-028")]
	public void TruncatedBlob_IsAMalformedKey(int kept)
	{
		TestIdentity alice = _intermediate.Issue("alice");
		byte[] whole = TestBlob.Write(X509V3_ECDSA_SHA2_NISTP256, TestBlob.Encode(alice.Certificate, _intermediate.Certificate));
		byte[] blob = whole[..(kept < 0 ? whole.Length + kept : kept)];

		Assert.Throws<SshKeyException>(() => SshX509PublicKey.Parse(new SshPublicKey { KeyType = X509V3_ECDSA_SHA2_NISTP256, Blob = blob }));
	}

	[Theory]
	[InlineData("leaf expired")]
	[InlineData("leaf not yet valid")]
	[InlineData("intermediate expired")]
	[Trait("Case", "TC-X509-013")]
	public async Task CertificateOutsideItsPeriod_IsRefused(string fault)
	{
		TestAuthority issuer = fault == "intermediate expired"
			? _root.CreateIntermediate("CN=expired intermediate", TestAuthority.NOW.AddDays(-1))
			: _intermediate;
		CertificateShape shape = fault switch
		{
			"leaf expired" => ForHost with { NotBefore = TestAuthority.NOW.AddDays(-3), NotAfter = TestAuthority.NOW.AddDays(-1) },
			"leaf not yet valid" => ForHost with { NotBefore = TestAuthority.NOW.AddDays(1), NotAfter = TestAuthority.NOW.AddDays(3) },
			_ => ForHost,
		};
		TestIdentity alice = issuer.Issue("alice", shape);

		await AssertRefusedBothWaysAsync(BlobSigner.For(X509V3_ECDSA_SHA2_NISTP256, alice, issuer.Certificate), alice);
	}

	[Theory]
	[InlineData(10, 0, true)]
	[InlineData(11, 0, false)]
	[InlineData(2, 16384, true)]
	[InlineData(2, 16385, false)]
	[Trait("Case", "TC-X509-027")]
	public async Task ChainAndCertificateLimits_AreAppliedBeforeAChainIsBuilt(int certificates, int leafLength, bool processed)
	{
		List<X509Certificate2> intermediates = [];
		TestAuthority issuer = _root;

		for (int index = 1; index < certificates; index++)
		{
			issuer = issuer.CreateIntermediate($"CN=intermediate {index}");
			intermediates.Insert(0, issuer.Certificate);
		}

		TestIdentity alice = leafLength == 0 ? issuer.Issue("alice", ForHost) : IssueOfLength(issuer, leafLength);
		BlobSigner signer = BlobSigner.For(X509V3_ECDSA_SHA2_NISTP256, alice, intermediates);
		SshX509HostKeyOptions options = HostOptions();
		CountingChainValidator validator = new(new SshX509ChainValidator(options.TrustedRoots, options.TimeProvider));
		options.ChainValidator = validator;

		HostKeyOutcome outcome = await CheckHostKeyAsync(signer, options);

		Assert.Equal(processed, outcome.ClientFailure is null);
		Assert.Equal(processed ? null : SshDisconnectReason.KeyExchangeFailed, outcome.Reason);
		Assert.Equal(processed ? [certificates] : [], validator.Lengths);
		Assert.Equal(processed, await LogsInAsync(signer));
	}

	[Fact]
	[Trait("Case", "TC-X509-027")]
	public async Task HugeCertificateCount_IsRefusedWithoutAllocatingForIt()
	{
		TestIdentity alice = _intermediate.Issue("alice", ForHost);
		byte[] blob = new PeerDataWriter()
			.WriteString(X509V3_ECDSA_SHA2_NISTP256)
			.WriteUInt32(uint.MaxValue)
			.WriteString(alice.Certificate.RawData)
			.ToArray();

		await AssertMalformedBothWaysAsync(new BlobSigner(X509V3_ECDSA_SHA2_NISTP256, blob, alice.Key), X509V3_ECDSA_SHA2_NISTP256, blob);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-X509-028")]
	public async Task MalformedBlob_IsRefused_AndTheConnectionGoesOn(bool trailingBytes)
	{
		TestIdentity alice = _intermediate.Issue("alice", ForHost);
		byte[] blob = trailingBytes
			? [.. TestBlob.Write(X509V3_ECDSA_SHA2_NISTP256, TestBlob.Encode(alice.Certificate, _intermediate.Certificate)), 0]
			: TestBlob.Write(X509V3_ECDSA_SHA2_NISTP256, [RandomNumberGenerator.GetBytes(700)]);
		BlobSigner signer = new(X509V3_ECDSA_SHA2_NISTP256, blob, alice.Key);

		await AssertMalformedBothWaysAsync(signer, X509V3_ECDSA_SHA2_NISTP256, blob);

		await using UserKeyHost host = await UserKeyHost.StartAsync(UserOptions(), Token);
		Assert.True(await host.ConnectAsync(
			"alice",
			Token,
			new SshPublicKeyAuthenticationMethod(signer),
			new SshPasswordAuthenticationMethod(new FixedPasswordProvider(UserKeyHost.PASSWORD))));
	}

	/// <summary>A leaf whose DER encoding has exactly the length, found by sizing its padding.</summary>
	private static TestIdentity IssueOfLength(TestAuthority issuer, int length)
	{
		int padding = length - 600;

		for (int attempt = 0; attempt < 64; attempt++)
		{
			TestIdentity leaf = issuer.Issue("alice", ForHost with { Padding = padding });
			int difference = length - leaf.Certificate.RawData.Length;

			if (difference == 0)
			{
				return leaf;
			}

			// The signature's length varies by a byte or two, so the same padding can need another try.
			padding += difference;
		}

		throw new InvalidOperationException($"No certificate of {length} bytes was made.");
	}

	/// <summary>The control of a refusal: the key and the chain are sound apart from the one fault of the test.</summary>
	private async Task AssertRefusedBothWaysAsync(ISshSigner signer, TestIdentity leaf)
	{
		RecordingLogger log = new();

		HostKeyOutcome outcome = await CheckHostKeyAsync(signer, log: log);

		Assert.IsType<SshHostKeyException>(outcome.ClientFailure);
		Assert.Equal(SshDisconnectReason.HostKeyNotVerifiable, outcome.Reason);
		Assert.Contains(leaf.Certificate.SerialNumber, log.Text, StringComparison.OrdinalIgnoreCase);
		Assert.False(await LogsInAsync(signer));
	}

	/// <summary>A blob that cannot be read fails the exchange for a server and the request for a client.</summary>
	private async Task AssertMalformedBothWaysAsync(BlobSigner signer, string format, byte[] blob)
	{
		Assert.Throws<SshKeyException>(() => SshX509PublicKey.Parse(new SshPublicKey { KeyType = format, Blob = blob }));

		HostKeyOutcome outcome = await CheckHostKeyAsync(signer);

		Assert.IsType<SshDisconnectedException>(outcome.ClientFailure);
		Assert.Equal(SshDisconnectReason.KeyExchangeFailed, outcome.Reason);
		Assert.False(await LogsInAsync(signer));
	}

	private sealed class FixedPasswordProvider(string password) : ISshPasswordProvider
	{
		public ValueTask<char[]?> GetPasswordAsync(SshPasswordRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<char[]?>(password.ToCharArray());

		public ValueTask<char[]?> GetNewPasswordAsync(SshPasswordRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<char[]?>(null);
	}
}
