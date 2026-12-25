// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Certificates.X509.Doubles;

using static GoldBull.Ssh.Certificates.X509.SshX509AlgorithmNames;

namespace GoldBull.Ssh.Certificates.X509;

public sealed partial class X509Tests
{
	[Theory]
	[InlineData(3, false)]
	[InlineData(2, true)]
	[Trait("Case", "TC-X509-014")]
	public async Task OcspResponses_AreAtMostOnePerCertificate_InAnyOrder(int responses, bool accepted)
	{
		TestIdentity alice = _intermediate.Issue("alice", ForHost with { OcspResponder = OcspResponder.ADDRESS });
		byte[] forLeaf = TestOcsp.Response(_intermediate, alice.Certificate);
		byte[] forIntermediate = TestOcsp.Response(_root, _intermediate.Certificate);
		byte[][] stapled = responses == 2 ? [forIntermediate, forLeaf] : [forLeaf, forIntermediate, forLeaf];
		BlobSigner signer = Stapled(alice, stapled);
		OcspResponder responder = new();

		HostKeyOutcome outcome = await CheckHostKeyAsync(signer, WithResponder(HostOptions(), responder));

		Assert.Equal(accepted, outcome.ClientFailure is null);
		Assert.Equal(accepted ? null : SshDisconnectReason.KeyExchangeFailed, outcome.Reason);
		Assert.Empty(responder.Asked);
		Assert.Equal(accepted, await LogsInAsync(signer, WithResponder(UserOptions(), responder)));
	}

	[Fact]
	[Trait("Case", "TC-X509-015")]
	public async Task RevokedUserCertificate_IsRefused_AndLogged()
	{
		TestIdentity alice = _intermediate.Issue("alice", new CertificateShape { OcspResponder = OcspResponder.ADDRESS });
		BlobSigner signer = Stapled(alice, TestOcsp.Response(_intermediate, alice.Certificate, revoked: true));
		await using UserKeyHost host = await UserKeyHost.StartAsync(WithResponder(UserOptions(), new OcspResponder()), Token);

		Assert.False(await host.ConnectAsync("alice", Token, new SshPublicKeyAuthenticationMethod(signer)));

		// KEY-22: the attempt is logged with the time, the certificate's identity and the address.
		Assert.Contains(alice.Certificate.SerialNumber, host.Log.Text, StringComparison.OrdinalIgnoreCase);
		Assert.Contains(alice.Certificate.Issuer, host.Log.Text, StringComparison.Ordinal);
		Assert.Contains(UserKeyHost.CLIENT_ADDRESS.ToString(), host.Log.Text, StringComparison.Ordinal);
		Assert.Contains("2026-06-01T12:00:00", host.Log.Text, StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-X509-015")]
	public async Task RevokedUserCertificate_IsAudited()
	{
		TestIdentity alice = _intermediate.Issue("alice", new CertificateShape { OcspResponder = OcspResponder.ADDRESS });
		BlobSigner signer = Stapled(alice, TestOcsp.Response(_intermediate, alice.Certificate, revoked: true));
		RecordingAuditSink audit = new();
		SshX509UserKeyOptions options = WithResponder(UserOptions(), new OcspResponder());
		await using UserKeyHost host = await UserKeyHost.StartAsync(
			options,
			Token,
			server => server.ConfigureGovernance(governance => governance.AddAuditSink(OWNER, "test", audit)));
		DateTimeOffset before = DateTimeOffset.UtcNow;

		Assert.False(await host.ConnectAsync("alice", Token, new SshPublicKeyAuthenticationMethod(signer)));

		SshAuditEvent refusal = Assert.Single(audit.Events, entry => entry.Properties.ContainsKey(SshX509AuditProperties.CERTIFICATE_SERIAL_NUMBER));
		Assert.Equal(alice.Certificate.SerialNumber, refusal.Properties[SshX509AuditProperties.CERTIFICATE_SERIAL_NUMBER], ignoreCase: true);
		Assert.Equal(alice.Certificate.Issuer, refusal.Properties[SshX509AuditProperties.CERTIFICATE_ISSUER]);
		Assert.Equal(SshAuditOutcome.Failure, refusal.Outcome);
		Assert.InRange(refusal.Time, before, DateTimeOffset.UtcNow);

		Assert.Equal("alice", refusal.UserName);
		Assert.Equal(UserKeyHost.CLIENT_ADDRESS, refusal.RemoteEndPoint);
	}

	[Fact]
	[Trait("Case", "TC-X509-016")]
	public async Task SilentResponder_RefusesTheKey_AndTheFailureIsLogged()
	{
		TestIdentity alice = _intermediate.Issue("alice", ForHost with { OcspResponder = OcspResponder.ADDRESS });
		BlobSigner signer = Stapled(alice);
		OcspResponder responder = new();
		RecordingLogger log = new();

		HostKeyOutcome outcome = await CheckHostKeyAsync(signer, WithResponder(HostOptions(), responder), log);

		Assert.IsType<SshHostKeyException>(outcome.ClientFailure);
		Assert.Equal(SshDisconnectReason.HostKeyNotVerifiable, outcome.Reason);
		Assert.Contains(OcspResponder.ADDRESS, responder.Asked);
		Assert.Contains(alice.Certificate.SerialNumber, log.Text, StringComparison.OrdinalIgnoreCase);
		await using UserKeyHost host = await UserKeyHost.StartAsync(WithResponder(UserOptions(), responder), Token);
		Assert.False(await host.ConnectAsync("alice", Token, new SshPublicKeyAuthenticationMethod(signer)));
		Assert.Contains(alice.Certificate.SerialNumber, host.Log.Text, StringComparison.OrdinalIgnoreCase);
	}

	[Theory]
	[InlineData("revoked by the responder")]
	[InlineData("stapled with a wrong signature")]
	[InlineData("stapled for another certificate")]
	[InlineData("stapled past its next update")]
	[InlineData("stapled and signed with SHA-1")]
	[InlineData("stapled bytes that are no response")]
	[Trait("Case", "TC-X509-017")]
	public async Task StapledResponseThatDoesNotVerify_CountsAsAbsent(string fault)
	{
		TestIdentity alice = _intermediate.Issue("alice", ForHost with { OcspResponder = OcspResponder.ADDRESS });
		TestIdentity other = _intermediate.Issue("other");
		using TestAuthority forger = TestAuthority.CreateRoot("CN=forger");
		byte[][] stapled = fault switch
		{
			"stapled with a wrong signature" => [TestOcsp.Response(_intermediate, alice.Certificate, signer: forger)],
			"stapled for another certificate" => [TestOcsp.Response(_intermediate, other.Certificate)],
			"stapled past its next update" => [TestOcsp.Response(_intermediate, alice.Certificate, nextUpdate: TestAuthority.NOW.AddHours(-1))],
			"stapled and signed with SHA-1" => [TestOcsp.Response(_intermediate, alice.Certificate, sha1: true)],
			"stapled bytes that are no response" => [[0x30, 0x84, 0xFF, 0xFF, 0xFF, 0xFF]],
			_ => [],
		};
		OcspResponder responder = new(fault == "revoked by the responder" ? TestOcsp.Response(_intermediate, alice.Certificate, revoked: true) : null);
		BlobSigner signer = Stapled(alice, stapled);

		HostKeyOutcome outcome = await CheckHostKeyAsync(signer, WithResponder(HostOptions(), responder));

		Assert.IsType<SshHostKeyException>(outcome.ClientFailure);
		Assert.Equal(SshDisconnectReason.HostKeyNotVerifiable, outcome.Reason);
		Assert.NotEmpty(responder.Asked);
		Assert.False(await LogsInAsync(signer, WithResponder(UserOptions(), responder)));
	}

	[Fact]
	[Trait("Case", "TC-X509-029")]
	public async Task GoodResponseOfTheResponder_AcceptsTheKey()
	{
		TestIdentity alice = _intermediate.Issue("alice", ForHost with { OcspResponder = OcspResponder.ADDRESS });
		OcspResponder responder = new(TestOcsp.Response(_intermediate, alice.Certificate));

		BlobSigner signer = Stapled(alice);

		HostKeyOutcome outcome = await CheckHostKeyAsync(signer, WithResponder(HostOptions(), responder));

		Assert.Null(outcome.ClientFailure);
		Assert.NotEmpty(responder.Asked);
		Assert.True(await LogsInAsync(signer, WithResponder(UserOptions(), responder)));
	}

	// Nobody can say whether such a certificate was revoked, so it is refused unless the checker is told to accept it.
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-X509-034")]
	public async Task CertificateThatNamesNoResponder_IsRefusedUnlessTheCheckerAcceptsIt(bool accepts)
	{
		TestIdentity alice = _intermediate.Issue("alice", ForHost);
		BlobSigner signer = Stapled(alice);
		OcspResponder responder = new();
		SshX509OcspRevocationChecker checker = new(responder, timeProvider: new FixedDateClock()) { AcceptsCertificatesWithoutResponder = accepts };
		SshX509HostKeyOptions host = HostOptions();
		host.RevocationChecker = checker;
		SshX509UserKeyOptions user = UserOptions();
		user.RevocationChecker = checker;

		HostKeyOutcome outcome = await CheckHostKeyAsync(signer, host);

		Assert.Equal(accepts, outcome.ClientFailure is null);
		Assert.Equal(accepts, await LogsInAsync(signer, user));
		Assert.Empty(responder.Asked);
	}

	// The same choice on the options, which keeps the client and the time limit that they set for the built-in checker.
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-X509-034")]
	public async Task OptionsAcceptACertificateThatNamesNoResponder(bool accepts)
	{
		TestIdentity alice = _intermediate.Issue("alice", ForHost);
		BlobSigner signer = Stapled(alice);
		SshX509HostKeyOptions host = HostOptions();
		(host.RevocationChecker, host.OcspClient, host.AcceptsCertificatesWithoutResponder) = (null, new OcspResponder(), accepts);
		SshX509UserKeyOptions user = UserOptions();
		(user.RevocationChecker, user.OcspClient, user.AcceptsCertificatesWithoutResponder) = (null, new OcspResponder(), accepts);

		HostKeyOutcome outcome = await CheckHostKeyAsync(signer, host);

		Assert.Equal(accepts, outcome.ClientFailure is null);
		Assert.Equal(accepts, await LogsInAsync(signer, user));
	}

	private static TOptions WithResponder<TOptions>(TOptions options, OcspResponder responder)
		where TOptions : SshX509TrustOptions
	{
		options.RevocationChecker = Checker(responder, TimeSpan.FromMilliseconds(200));

		return options;
	}

	/// <summary>A signer whose blob carries the leaf, the intermediate and the responses.</summary>
	private BlobSigner Stapled(TestIdentity leaf, params IReadOnlyList<byte[]> responses) => new(
		X509V3_ECDSA_SHA2_NISTP256,
		TestBlob.Write(X509V3_ECDSA_SHA2_NISTP256, TestBlob.Encode(leaf.Certificate, _intermediate.Certificate), responses),
		leaf.Key);
}
