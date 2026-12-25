// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

using GoldBull.Ssh.Certificates.X509.Doubles;

using static GoldBull.Ssh.Certificates.X509.SshX509AlgorithmNames;

namespace GoldBull.Ssh.Certificates.X509;

public sealed partial class X509Tests
{
	// id-kp-OCSPSigning of RFC 6960 section 4.2.2.2.
	private const string OCSP_SIGNING = "1.3.6.1.5.5.7.3.9";

	[Theory]
	[InlineData("delegated", true)]
	[InlineData("delegated with an RSA key", true)]
	[InlineData("without the signing purpose", false)]
	[InlineData("delegated by another authority", false)]
	[InlineData("expired", false)]
	[Trait("Case", "TC-X509-030")]
	public async Task DelegatedResponder_CountsOnlyWhenTheIssuerNamedIt(string responder, bool accepted)
	{
		TestIdentity alice = _intermediate.Issue("alice", ForHost with { OcspResponder = OcspResponder.ADDRESS });
		CertificateShape shape = new() { ExtendedKeyUsage = [OCSP_SIGNING] };
		TestIdentity delegated = responder switch
		{
			"delegated with an RSA key" => _intermediate.IssueRsa("responder", 2048, shape),
			"without the signing purpose" => _intermediate.Issue("responder"),
			"delegated by another authority" => _root.Issue("responder", shape),
			"expired" => _intermediate.Issue(
				"responder",
				shape with { NotBefore = TestAuthority.NOW.AddDays(-3), NotAfter = TestAuthority.NOW.AddDays(-1) }),
			_ => _intermediate.Issue("responder", shape),
		};
		BlobSigner signer = Stapled(alice, TestOcsp.Response(_intermediate, alice.Certificate, delegated: delegated));

		HostKeyOutcome outcome = await CheckHostKeyAsync(signer, WithResponder(HostOptions(), new OcspResponder()));

		Assert.Equal(accepted, outcome.ClientFailure is null);
	}

	[Fact]
	[Trait("Case", "TC-X509-031")]
	public async Task HttpClient_PostsTheRequestForTheCertificate()
	{
		TestIdentity alice = _intermediate.Issue("alice", new CertificateShape { OcspResponder = OcspResponder.ADDRESS });
		using HttpResponder handler = new(HttpStatusCode.OK, TestOcsp.Response(_intermediate, alice.Certificate));
		using HttpClient http = new(handler);
		SshX509OcspRevocationChecker checker = new(new SshX509HttpOcspClient(http), timeProvider: new FixedDateClock());

		SshX509RevocationStatus status = await checker.CheckAsync(alice.Certificate, _intermediate.Certificate, [], Token);

		Assert.Equal(SshX509RevocationStatus.Good, status);
		Assert.Equal(HttpMethod.Post, handler.Method);
		Assert.Equal(OcspResponder.ADDRESS, handler.Address);
		Assert.Equal("application/ocsp-request", handler.ContentType);
		AssertAsksAbout(handler.Body, alice.Certificate, _intermediate.Certificate);
	}

	[Theory]
	[InlineData(HttpStatusCode.InternalServerError, 0)]
	[InlineData(HttpStatusCode.OK, 70_000)]
	[Trait("Case", "TC-X509-031")]
	public async Task HttpClient_WithAnUnusableAnswer_LeavesTheStatusUnknown(HttpStatusCode code, int length)
	{
		TestIdentity alice = _intermediate.Issue("alice", new CertificateShape { OcspResponder = OcspResponder.ADDRESS });
		byte[] answer = length == 0 ? TestOcsp.Response(_intermediate, alice.Certificate) : new byte[length];
		using HttpResponder handler = new(code, answer);
		using HttpClient http = new(handler);
		SshX509OcspRevocationChecker checker = new(new SshX509HttpOcspClient(http), timeProvider: new FixedDateClock());

		Assert.Equal(SshX509RevocationStatus.Unavailable, await checker.CheckAsync(alice.Certificate, _intermediate.Certificate, [], Token));
		await Assert.ThrowsAnyAsync<HttpRequestException>(async () =>
			await new SshX509HttpOcspClient(http).QueryAsync(OcspResponder.ADDRESS, new byte[] { 0x30, 0x00 }, Token));
	}

	[Fact]
	[Trait("Case", "TC-X509-031")]
	public async Task HttpClient_WithAnAddressThatIsNotHttp_SendsNothing()
	{
		using HttpResponder handler = new(HttpStatusCode.OK, []);
		using HttpClient http = new(handler);

		await Assert.ThrowsAsync<ArgumentException>(async () =>
			await new SshX509HttpOcspClient(http).QueryAsync(new Uri("ldap://ocsp.example.test/"), new byte[] { 0x30, 0x00 }, Token));

		Assert.Null(handler.Method);
	}

	[Theory]
	[InlineData("the key of another certificate")]
	[InlineData("a small RSA key")]
	[InlineData("a chain with a gap")]
	[InlineData("another curve")]
	[InlineData("an unknown name")]
	[InlineData("too many responses")]
	[Trait("Case", "TC-X509-032")]
	public void Signer_RefusesWhatNoPeerWouldTake(string fault)
	{
		TestIdentity alice = _intermediate.Issue("alice");
		TestIdentity weak = _intermediate.IssueRsa("weak", 1024);
		using SshEcdsaPrivateKey key = new((ECDsa)alice.Key);
		using SshRsaPrivateKey weakKey = new((RSA)weak.Key);
		using ECDsa other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		using SshEcdsaPrivateKey otherKey = new(other);
		X509Certificate2[] chain = [alice.Certificate, _intermediate.Certificate];

		Action make = fault switch
		{
			"the key of another certificate" => () => _ = new SshX509Signer(X509V3_ECDSA_SHA2_NISTP256, chain, otherKey),
			"a small RSA key" => () => _ = new SshX509Signer(X509V3_RSA2048_SHA256, [weak.Certificate, _intermediate.Certificate], weakKey),
			"a chain with a gap" => () => _ = new SshX509Signer(X509V3_ECDSA_SHA2_NISTP256, [alice.Certificate, _root.Certificate], key),
			"another curve" => () => _ = new SshX509Signer(X509V3_ECDSA_SHA2_NISTP384, chain, key),
			"an unknown name" => () => _ = new SshX509Signer("ecdsa-sha2-nistp256", chain, key),
			_ => () => _ = new SshX509Signer(X509V3_ECDSA_SHA2_NISTP256, chain, key, [new byte[1], new byte[1], new byte[1]]),
		};

		Assert.Throws<ArgumentException>(make);
	}

	[Fact]
	[Trait("Case", "TC-X509-032")]
	public void Signer_LeavesOutTheRoot_AndKeepsEveryIntermediate()
	{
		TestIdentity alice = _intermediate.Issue("alice");
		using SshEcdsaPrivateKey key = new((ECDsa)alice.Key);
		SshX509Signer signer = new(X509V3_ECDSA_SHA2_NISTP256, [alice.Certificate, _intermediate.Certificate, _root.Certificate], key);

		using SshX509PublicKey sent = SshX509PublicKey.Parse(signer.PublicKey);

		Assert.Equal(
			[alice.Certificate.Thumbprint, _intermediate.Certificate.Thumbprint],
			sent.Certificates.Select(certificate => certificate.Thumbprint));
		Assert.Equal(signer.PublicKey.Blob.ToArray(), sent.ToPublicKey().Blob.ToArray());
		Assert.Equal([X509V3_ECDSA_SHA2_NISTP256], signer.Algorithms);
	}

	[Theory]
	[InlineData(true, true)]
	[InlineData(false, false)]
	[Trait("Case", "TC-X509-033")]
	public async Task Validator_TrustsOnlyAConfiguredRoot(bool configured, bool trusted)
	{
		TestIdentity alice = _intermediate.Issue("alice");
		X509Certificate2Collection roots = configured ? [_root.Certificate] : [];
		SshX509ChainValidator validator = new(roots, new FixedDateClock());

		SshX509ChainResult result = await validator.ValidateAsync(
			[alice.Certificate, _intermediate.Certificate, _root.Certificate],
			SshX509Purpose.UserAuthentication,
			Token);

		Assert.Equal(trusted, result.IsTrusted);
		Assert.Equal(
			trusted ? [alice.Certificate.Thumbprint, _intermediate.Certificate.Thumbprint, _root.Certificate.Thumbprint] : [],
			result.Path.Select(certificate => certificate.Thumbprint));
	}

	[Fact]
	[Trait("Case", "TC-X509-033")]
	public async Task ValidatorWithoutAPath_IsNotTaken()
	{
		TestIdentity server = _intermediate.Issue("server", ForHost);
		SshX509HostKeyOptions options = HostOptions();
		options.ChainValidator = new TrustingWithoutAPath();

		HostKeyOutcome outcome = await CheckHostKeyAsync(BlobSigner.For(X509V3_ECDSA_SHA2_NISTP256, server, _intermediate.Certificate), options);

		Assert.Equal(SshDisconnectReason.HostKeyNotVerifiable, outcome.Reason);
	}

	/// <summary>The request of RFC 6960 section 4.1.1 names one certificate by its issuer and serial number.</summary>
	private static void AssertAsksAbout(byte[] request, X509Certificate2 certificate, X509Certificate2 issuer)
	{
		AsnReader list = new AsnReader(request, AsnEncodingRules.DER).ReadSequence().ReadSequence().ReadSequence();
		AsnReader id = list.ReadSequence().ReadSequence();
		list.ThrowIfNotEmpty();
		Assert.Equal("1.3.14.3.2.26", id.ReadSequence().ReadObjectIdentifier());
#pragma warning disable CA5350 // The identifier's hash is fixed by the protocol and protects nothing.
		Assert.Equal(SHA1.HashData(certificate.IssuerName.RawData), id.ReadOctetString());
		Assert.Equal(SHA1.HashData(issuer.GetPublicKey()), id.ReadOctetString());
#pragma warning restore CA5350
		Assert.Equal(certificate.SerialNumberBytes.ToArray(), id.ReadIntegerBytes().ToArray());
	}

	private sealed class TrustingWithoutAPath : ISshX509ChainValidator
	{
		public ValueTask<SshX509ChainResult> ValidateAsync(IReadOnlyList<X509Certificate2> certificates, SshX509Purpose purpose, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshX509ChainResult { IsTrusted = true });
	}

	private sealed class HttpResponder(HttpStatusCode code, byte[] answer) : HttpMessageHandler
	{
		public HttpMethod? Method { get; private set; }

		public Uri? Address { get; private set; }

		public string? ContentType { get; private set; }

		public byte[] Body { get; private set; } = [];

		protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			Method = request.Method;
			Address = request.RequestUri;
			ContentType = request.Content?.Headers.ContentType?.MediaType;
			Body = request.Content is null ? [] : await request.Content.ReadAsByteArrayAsync(cancellationToken);

			return new HttpResponseMessage(code) { Content = new ByteArrayContent(answer) };
		}
	}
}
