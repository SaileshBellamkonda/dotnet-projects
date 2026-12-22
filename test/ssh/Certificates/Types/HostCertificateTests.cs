// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Certificates.Types.Doubles;
using GoldBull.Ssh.Client.Authentication;

namespace GoldBull.Ssh.Certificates.Types;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Pending")]
public sealed class HostCertificateTests : CertificateTestBase
{
	[Theory]
	[InlineData("options")]
	[InlineData("known hosts")]
	[Trait("Case", "TC-CERT-005")]
	public async Task ClientWithoutAPlainKey_AcceptsTheHostThroughTheAuthority(string source)
	{
		CertificateServer server = await StartHostAsync(HostCertificate());
		SshCertificateHostKeyVerifier verifier = source == "options"
			? new SshCertificateHostKeyVerifier(Trust(), knownHosts: null, Time)
			: new SshCertificateHostKeyVerifier(
				new SshCertificateTrustOptions(),
				new KnownHosts((SshKnownHostKind.CertificateAuthority, Authority.PublicKey())),
				Time);

		await ConnectHostAsync(server, verifier);
	}

	[Fact]
	[Trait("Case", "TC-CERT-010")]
	public async Task UserCertificate_IsNoHostKey()
	{
		SshCertificateHostKeyVerifier verifier = new(Trust(), knownHosts: null, Time);
		CertificateServer control = await StartHostAsync(HostCertificate());
		CertificateServer server = await StartHostAsync(HostCertificate() with { Role = 1 });
		await ConnectHostAsync(control, verifier);

		await Assert.ThrowsAsync<SshHostKeyException>(() => ConnectHostAsync(server, verifier));
	}

	[Theory]
	[InlineData("SERVER.Example.com", true)]
	[InlineData("*.example.com", false)]
	[Trait("Case", "TC-CERT-015")]
	public async Task HostName_IsComparedWithoutCaseAndWithoutWildcards(string principal, bool accepted)
	{
		CertificateServer server = await StartHostAsync(HostCertificate(principal));

		await AssertOutcomeAsync<SshHostKeyException>(ConnectHostAsync(server, new SshCertificateHostKeyVerifier(Trust(), knownHosts: null, Time)), accepted);
	}

	[Fact]
	[Trait("Case", "TC-CERT-025")]
	public async Task ExpiredCertificate_LeavesThePlainKeyRulesAndIsLogged()
	{
		TestCertificate certificate = HostCertificate() with { ValidBefore = 1000 };
		CertificateServer server = await StartHostAsync(certificate);
		RecordingLogger log = new();
		SshCertificateHostKeyVerifier verifier = new(
			Trust(),
			new KnownHosts((SshKnownHostKind.Trusted, certificate.Subject.PublicKey())),
			Time,
			new TypedLogger<SshCertificateHostKeyVerifier>(log));
		Time.Advance(TimeSpan.FromSeconds(2000));

		await ConnectHostAsync(server, verifier);

		Assert.Contains("certificate", log.Text, StringComparison.OrdinalIgnoreCase);
	}

	[Fact]
	[Trait("Case", "TC-CERT-026")]
	public async Task UntrustedAuthorityAndUnknownPlainKey_IsRefused()
	{
		SubjectKey stranger = Own(SubjectKey.Ecdsa());
		TestCertificate certificate = HostCertificate();
		CertificateServer server = await StartServerAsync(new ServerSetup
		{
			HostKey = new CertificateCredential(certificate.KeyType, certificate.Issue(stranger), certificate.Subject),
		});

		await Assert.ThrowsAsync<SshHostKeyException>(
			() => ConnectHostAsync(server, new SshCertificateHostKeyVerifier(Trust(), new KnownHosts(), Time)));
	}
}
