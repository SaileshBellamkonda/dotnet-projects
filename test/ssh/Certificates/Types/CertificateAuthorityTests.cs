// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;

using GoldBull.Ssh.Certificates.Types.Doubles;
using GoldBull.Ssh.Client.Authentication;
using GoldBull.Ssh.Client.Connections;

namespace GoldBull.Ssh.Certificates.Types;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CertificateAuthorityTests : CertificateTestBase
{
	[Fact]
	[Trait("Case", "TC-CERT-007")]
	public async Task UntrustedAuthority_IsRefused()
	{
		TestCertificate certificate = UserCertificate();
		CertificateServer server = await StartServerAsync();
		await LogOnAsync(server, certificate);

		await RefusedAsync(server, certificate, certificate.Issue(Own(SubjectKey.Ecdsa())));
	}

	[Fact]
	[Trait("Case", "TC-CERT-009")]
	public async Task CertificateAsSignatureKey_IsNotWellFormed()
	{
		TestCertificate certificate = UserCertificate();
		byte[] asAuthority = UserCertificate(Authority).Issue(Authority);
		byte[] blob = certificate.Issue(asAuthority, data => Authority.Sign(Authority.PlainName, data));
		CertificateServer server = await StartServerAsync();

		await RefusedAsync(server, certificate, blob);

		SshKeyException failure = Assert.Throws<SshKeyException>(() => SshCertificate.Parse(blob));
		Assert.Equal(SshKeyFailure.Malformed, failure.Failure);
	}

	[Fact]
	[Trait("Case", "TC-CERT-011")]
	public async Task Validity_StartsAtValidAfterAndEndsBeforeValidBefore()
	{
		TestCertificate certificate = UserCertificate() with { ValidAfter = 1000, ValidBefore = 2000 };
		CertificateServer server = await StartServerAsync();

		Time.Advance(TimeSpan.FromSeconds(999));
		await RefusedAsync(server, certificate);
		Time.Advance(TimeSpan.FromSeconds(1));
		await LogOnAsync(server, certificate);
		Time.Advance(TimeSpan.FromSeconds(999));
		await LogOnAsync(server, certificate);
		Time.Advance(TimeSpan.FromSeconds(1));
		await RefusedAsync(server, certificate);
	}

	[Fact]
	[Trait("Case", "TC-CERT-012")]
	public async Task AllOneBits_NeverEnd()
	{
		CertificateServer server = await StartServerAsync();
		// The clock starts at 1970, so this is a century after the present.
		Time.Advance(TimeSpan.FromDays(365 * 156));

		await LogOnAsync(server, UserCertificate());
	}

	[Fact]
	[Trait("Category", "Pending")]
	[Trait("Case", "TC-CERT-014")]
	public async Task EmptyPrincipalList_IsRefusedForAUserAndAHost()
	{
		CertificateServer server = await StartServerAsync();
		CertificateServer host = await StartHostAsync(HostCertificate() with { Principals = [] });

		await RefusedAsync(server, UserCertificate() with { Principals = [] });

		await Assert.ThrowsAsync<SshHostKeyException>(
			() => ConnectHostAsync(host, new SshCertificateHostKeyVerifier(Trust(), knownHosts: null, Time)));
	}

	[Theory]
	[InlineData("ssh-rsa authority")]
	[InlineData("ssh-dss-cert")]
	[Trait("Case", "TC-CERT-027")]
	public async Task WeakForms_AreRefusedByDefault(string form)
	{
		(SshCertificateTrustOptions trust, TestCertificate certificate, byte[] blob) = Weak(form);
		CertificateServer server = await StartServerAsync(trust);

		await Assert.ThrowsAsync<SshAuthenticationException>(
			() => LogOnAsync(server, new CertificateCredential(certificate.KeyType, blob, certificate.Subject), weak: true));
	}

	[Theory]
	[InlineData("ssh-rsa authority")]
	[InlineData("ssh-dss-cert")]
	[Trait("Case", "TC-CERT-028")]
	public async Task WeakForms_AreAcceptedWhenTheListsNameThem(string form)
	{
		(SshCertificateTrustOptions trust, TestCertificate certificate, byte[] blob) = Weak(form);
		trust.AuthorityAlgorithms.Add("ssh-rsa");
		trust.KeyTypes.Add(SshCertificateAlgorithmNames.SSH_DSS);
		CertificateServer server = await StartServerAsync(new ServerSetup { Weak = true, Users = new SshCertificatePublicKeyVerifier(trust, Time) });

		await LogOnAsync(server, new CertificateCredential(certificate.KeyType, blob, certificate.Subject), weak: true);
	}

	[Theory]
	[InlineData(256, 5, true)]
	[InlineData(257, 5, false)]
	[InlineData(2, 256, true)]
	[InlineData(2, 257, false)]
	[Trait("Case", "TC-CERT-029")]
	public async Task PrincipalsBeyondTheLimits_AreRefused(int count, int length, bool accepted)
	{
		string[] others = [.. Enumerable.Range(1, count - 1).Select(number => number.ToString(CultureInfo.InvariantCulture).PadLeft(length, 'p'))];
		TestCertificate certificate = UserCertificate() with { Principals = ["alice", .. others] };
		CertificateServer server = await StartServerAsync();

		await AssertOutcomeAsync<SshAuthenticationException>(LogOnAsync(server, certificate), accepted);
	}

	[Theory]
	[InlineData("short rsa")]
	[InlineData("off the curve")]
	[Trait("Case", "TC-CERT-030")]
	public async Task KeyValueThatIsNotAcceptable_IsRefused(string fault)
	{
		CertificateServer server = await StartServerAsync();
		TestCertificate certificate = fault == "short rsa"
			? UserCertificate(Own(SubjectKey.Rsa(1024)))
			: UserCertificate() with { BeforeSigning = MovePointOffTheCurve };

		await RefusedAsync(server, certificate);
	}

	[Fact]
	[Trait("Case", "TC-CERT-031")]
	public async Task RevokedSerial_IsRefused()
	{
		SshCertificateTrustOptions trust = Trust();
		trust.Authorities[0].RevokedSerials.Add(7);
		CertificateServer server = await StartServerAsync(trust);

		await RefusedAsync(server, UserCertificate() with { Serial = 7 });
		await LogOnAsync(server, UserCertificate() with { Serial = 8 });
	}

	[Theory]
	[InlineData("db.corp.example.com", true)]
	[InlineData("db.other.example.com", false)]
	[Trait("Category", "Pending")]
	[Trait("Case", "TC-CERT-032")]
	public async Task Authority_CertifiesOnlyWithinItsScope(string hostName, bool accepted)
	{
		CertificateServer server = await StartHostAsync(HostCertificate(hostName));
		SshCertificateHostKeyVerifier verifier = new(Trust("*.corp.example.com"), knownHosts: null, Time);

		await AssertOutcomeAsync<SshHostKeyException>(ConnectHostAsync(server, verifier, hostName), accepted);
	}

	// A forgotten scope must not let an authority certify every principal.
	[Fact]
	[Trait("Category", "Pending")]
	[Trait("Case", "TC-CERT-032")]
	public void AuthorityWithoutScope_IsRefusedUnlessItAllowsAnyPrincipal()
	{
		SshCertificateTrustOptions unscoped = new();
		unscoped.Authorities.Add(new SshCertificateAuthority { PublicKey = Authority.PublicKey() });

		Assert.Throws<ArgumentException>(() => new SshCertificatePublicKeyVerifier(unscoped, Time));
		Assert.Throws<ArgumentException>(() => new SshCertificateHostKeyVerifier(unscoped, knownHosts: null, Time));

		Assert.NotNull(new SshCertificatePublicKeyVerifier(Trust(), Time));
		Assert.NotNull(new SshCertificateHostKeyVerifier(Trust("*.corp.example.com"), knownHosts: null, Time));
	}

	// The blob starts with the type, the nonce, the curve name and the point, each with its length.
	private static void MovePointOffTheCurve(byte[] unsigned)
	{
		int offset = 0;

		for (int field = 0; field < 4; field++)
		{
			offset += 4 + BinaryPrimitives.ReadInt32BigEndian(unsigned.AsSpan(offset));
		}

		unsigned[offset - 1] ^= 0x01;
	}

	private (SshCertificateTrustOptions Trust, TestCertificate Certificate, byte[] Blob) Weak(string form)
	{
		if (form == "ssh-dss-cert")
		{
			TestCertificate dsa = UserCertificate(Own(SubjectKey.Dsa()));

			return (Trust(), dsa, dsa.Issue(Authority));
		}

		SubjectKey rsa = Own(SubjectKey.Rsa());
		SshCertificateTrustOptions trust = new();
		trust.Authorities.Add(new SshCertificateAuthority { PublicKey = rsa.PublicKey(), AllowsAnyPrincipal = true });
		TestCertificate certificate = UserCertificate();

		return (trust, certificate, certificate.Issue(rsa, "ssh-rsa"));
	}
}
