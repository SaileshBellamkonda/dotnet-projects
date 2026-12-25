// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Certificates.Types.Doubles;
using GoldBull.Ssh.Client.Connection;
using GoldBull.Ssh.Client.Connections;
using GoldBull.Ssh.Client.Pooling;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Certificates.Types;

public sealed partial class HostCertificateTests
{
	// What is revoked is not taken back by the plain key being pinned: a revocation is no case for the downgrade.
	[Theory]
	[InlineData("authority serial")]
	[InlineData("checker")]
	[InlineData("known hosts key")]
	[InlineData("known hosts authority")]
	[Trait("Case", "TC-CERT-031")]
	public async Task RevokedCertificate_IsRefusedThoughThePlainKeyIsPinned(string how)
	{
		TestCertificate certificate = HostCertificate() with { Serial = 7 };
		SshCertificateTrustOptions trust = Trust();
		Revocations revocations = new();
		trust.RevocationChecker = revocations;
		List<(SshKnownHostKind, SshPublicKey)> known = [(SshKnownHostKind.Trusted, certificate.Subject.PublicKey())];

		switch (how)
		{
			case "authority serial":
				trust.Authorities[0].RevokedSerials.Add(7);
				break;
			case "checker":
				revocations.Serials.Add(7);
				break;
			case "known hosts key":
				known.Add((SshKnownHostKind.Revoked, certificate.Subject.PublicKey()));
				break;
			default:
				known.Add((SshKnownHostKind.Revoked, Authority.PublicKey()));
				break;
		}

		CertificateServer server = await StartHostAsync(certificate);
		SshCertificateHostKeyVerifier verifier = new(trust, new KnownHosts([.. known]), Time);

		SshHostKeyException refused = await Assert.ThrowsAsync<SshHostKeyException>(() => ConnectHostAsync(server, verifier));

		Assert.Equal(SshHostKeyDecision.Revoked, refused.Decision);
	}

	[Fact]
	[Trait("Case", "TC-CERT-031")]
	public async Task RevocationThatCannotBeChecked_RefusesTheHost()
	{
		TestCertificate certificate = HostCertificate();
		SshCertificateTrustOptions trust = Trust();
		trust.RevocationChecker = new Revocations { Fails = true };
		CertificateServer server = await StartHostAsync(certificate);
		SshCertificateHostKeyVerifier verifier = new(
			trust,
			new KnownHosts((SshKnownHostKind.Trusted, certificate.Subject.PublicKey())),
			Time);

		await Assert.ThrowsAnyAsync<SshException>(() => ConnectHostAsync(server, verifier));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-CERT-031")]
	public async Task RevocationSource_JudgesUserCertificatesToo(bool fails)
	{
		SshCertificateTrustOptions trust = Trust();
		Revocations revocations = new();
		trust.RevocationChecker = revocations;
		CertificateServer server = await StartServerAsync(trust);
		await LogOnAsync(server, UserCertificate() with { Serial = 7 });
		revocations.Serials.Add(7);
		revocations.Fails = fails;

		await RefusedAsync(server, UserCertificate() with { Serial = 7 });
	}

	// The pool asks the verifier again before it hands out a kept connection.
	[Theory]
	[InlineData("authority serial")]
	[InlineData("checker")]
	[Trait("Case", "TC-CERT-031")]
	public async Task KeptConnection_IsNotReusedOnceItsCertificateIsRevoked(string how)
	{
		SshCertificateTrustOptions trust = Trust();
		Revocations revocations = new();
		trust.RevocationChecker = revocations;
		CertificateServer server = await StartHostAsync(HostCertificate() with { Serial = 7 });
		(ISshConnectionPool pool, SshConnectionIdentity identity) = Pool(server, new SshCertificateHostKeyVerifier(trust, knownHosts: null, Time));
		ISshConnection kept = await RentAsync(pool, identity);

		if (how == "checker")
		{
			revocations.Serials.Add(7);
		}
		else
		{
			trust.Authorities[0].RevokedSerials.Add(7);
		}

		SshHostKeyException refused = await Assert.ThrowsAsync<SshHostKeyException>(() => RentAsync(pool, identity));

		Assert.Equal(SshHostKeyDecision.Revoked, refused.Decision);
		await kept.Closed.WaitAsync(Token);
	}

	// Expiry is no revocation: it stops the next key exchange, not the use of a connection made while it was valid.
	[Fact]
	[Trait("Case", "TC-CERT-025")]
	public async Task KeptConnection_OutlivesTheValidityOfItsCertificate()
	{
		CertificateServer server = await StartHostAsync(HostCertificate() with { ValidBefore = 1000 });
		(ISshConnectionPool pool, SshConnectionIdentity identity) = Pool(server, new SshCertificateHostKeyVerifier(Trust(), knownHosts: null, Time));
		ISshConnection kept = await RentAsync(pool, identity);
		Time.Advance(TimeSpan.FromSeconds(2000));

		Assert.Same(kept, await RentAsync(pool, identity));
	}

	[Theory]
	[InlineData("force-command")]
	[InlineData("verify-required")]
	[InlineData("no-such-option@example.com")]
	[Trait("Case", "TC-CERT-016")]
	public async Task HostCertificateWithACriticalOption_IsNotAccepted(string option)
	{
		TestCertificate certificate = HostCertificate() with
		{
			CriticalOptions = [(option, option == "force-command" ? TestCertificate.Text("true") : [])],
		};
		CertificateServer server = await StartHostAsync(certificate);
		KnownHosts pinned = new((SshKnownHostKind.Trusted, certificate.Subject.PublicKey()));

		await Assert.ThrowsAsync<SshHostKeyException>(
			() => ConnectHostAsync(server, new SshCertificateHostKeyVerifier(Trust(), knownHosts: null, Time)));

		// The plain key rules still hold for the key inside it.
		await ConnectHostAsync(server, new SshCertificateHostKeyVerifier(Trust(), pinned, Time));
	}

	[Fact]
	[Trait("Case", "TC-CERT-010")]
	public async Task UserCertificate_IsNoHostKeyThoughThePlainKeyIsPinned()
	{
		TestCertificate certificate = HostCertificate() with { Role = 1 };
		CertificateServer server = await StartHostAsync(certificate);
		KnownHosts pinned = new((SshKnownHostKind.Trusted, certificate.Subject.PublicKey()));

		await Assert.ThrowsAsync<SshHostKeyException>(
			() => ConnectHostAsync(server, new SshCertificateHostKeyVerifier(Trust(), pinned, Time)));
	}

	// The draft allows no chain: what a certificate signed is no certificate, though its authority is trusted.
	[Fact]
	[Trait("Case", "TC-CERT-009")]
	public async Task HostCertificateSignedByACertificate_IsNotWellFormed()
	{
		TestCertificate certificate = HostCertificate();
		byte[] asAuthority = (HostCertificate() with { Subject = Authority }).Issue(Authority);
		byte[] blob = certificate.Issue(asAuthority, data => Authority.Sign(Authority.PlainName, data));

		SshHostKeyVerification verification = await new SshCertificateHostKeyVerifier(Trust(), knownHosts: null, Time)
			.VerifyAsync(Asked(certificate.KeyType, blob), Token);

		Assert.Equal(SshHostKeyDecision.Rejected, verification.Decision);
	}

	// A client prefers plain algorithms until it is told otherwise.
	[Fact]
	[Trait("Case", "TC-CERT-005")]
	public async Task ServerWithBothKeys_ShowsItsCertificateToAClientThatPrefersIt()
	{
		TestCertificate certificate = HostCertificate();
		SubjectKey plain = Own(SubjectKey.Ecdsa());
		CertificateServer server = await StartServerAsync(new ServerSetup
		{
			HostKey = new CertificateCredential(certificate.KeyType, certificate.Issue(Authority), certificate.Subject),
			PlainHostKey = new CertificateCredential(plain.PlainName, plain.PublicKey().Blob.ToArray(), plain),
			Users = new SshCertificatePublicKeyVerifier(Trust(), Time),
		});
		SshCertificateHostKeyVerifier verifier = new(Trust(), knownHosts: null, Time);
		TestCertificate user = UserCertificate();
		ServiceProvider client = BuildClient(
			server,
			verifier,
			algorithmsToo: static algorithms => algorithms.UpdateAlgorithmOrder(
				OWNER,
				SshAlgorithmCategory.HostKey,
				static names => [.. names.OrderByDescending(static name => name.EndsWith("-cert", StringComparison.Ordinal))]));

		await ConnectAsync(client, "server.example.com", new SshPublicKeyAuthenticationMethod(
			new CertificateCredential(user.KeyType, user.Issue(Authority), user.Subject)));
	}

	// Without a certificate, the verifier is the known hosts.
	[Theory]
	[InlineData(SshKnownHostKind.Trusted, true, SshHostKeyDecision.Trusted)]
	[InlineData(SshKnownHostKind.Trusted, false, SshHostKeyDecision.Changed)]
	[InlineData(SshKnownHostKind.Revoked, true, SshHostKeyDecision.Revoked)]
	[InlineData(SshKnownHostKind.Revoked, false, SshHostKeyDecision.Unknown)]
	[InlineData(SshKnownHostKind.CertificateAuthority, true, SshHostKeyDecision.Unknown)]
	[Trait("Case", "TC-CERT-026")]
	public async Task PlainKey_IsJudgedByTheKnownHosts(SshKnownHostKind kind, bool same, SshHostKeyDecision decision)
	{
		SubjectKey presented = Own(SubjectKey.Ecdsa());
		SubjectKey stored = same ? presented : Own(SubjectKey.Ecdsa());
		SshCertificateHostKeyVerifier verifier = new(Trust(), new KnownHosts((kind, stored.PublicKey())), Time);

		SshHostKeyVerification verification = await verifier.VerifyAsync(Asked(presented.PlainName, presented.PublicKey().Blob), Token);

		Assert.Equal(decision, verification.Decision);
	}

	[Theory]
	[InlineData("its key", SshHostKeyDecision.Revoked)]
	[InlineData("its authority", SshHostKeyDecision.Revoked)]
	[InlineData("another key", SshHostKeyDecision.Unknown)]
	[Trait("Case", "TC-CERT-031")]
	public async Task PlainVerifier_SeesARevokedKeyInsideACertificate(string revoked, SshHostKeyDecision decision)
	{
		TestCertificate certificate = HostCertificate();
		SubjectKey key = revoked switch
		{
			"its key" => certificate.Subject,
			"its authority" => Authority,
			_ => Own(SubjectKey.Ecdsa()),
		};
		SshKnownHostVerifier verifier = new(new KnownHosts((SshKnownHostKind.Revoked, key.PublicKey())));

		SshHostKeyVerification verification = await verifier.VerifyAsync(Asked(certificate.KeyType, certificate.Issue(Authority)), Token);

		Assert.Equal(decision, verification.Decision);
	}

	private static SshHostKeyContext Asked(string type, ReadOnlyMemory<byte> blob) => new()
	{
		HostName = "server.example.com",
		Port = 22,
		HostKey = new SshPublicKey { KeyType = type, Blob = blob },
		Algorithm = type,
	};

	private (ISshConnectionPool Pool, SshConnectionIdentity Identity) Pool(CertificateServer server, ISshHostKeyVerifier hostKeys)
	{
		TestCertificate user = UserCertificate();
		SshConnectionIdentity identity = new()
		{
			HostName = "server.example.com",
			Port = 22,
			UserName = "alice",
			Credentials = new SshCredentialSet
			{
				Methods = [new SshPublicKeyAuthenticationMethod(new CertificateCredential(user.KeyType, user.Issue(Authority), user.Subject))],
			},
		};

		return (BuildClient(server, hostKeys).GetRequiredService<ISshConnectionPool>(), identity);
	}

	private async Task<ISshConnection> RentAsync(ISshConnectionPool pool, SshConnectionIdentity identity)
	{
		await using ISshConnectionLease lease = await pool.RentAsync(identity, Token);

		return lease.Connection;
	}
}
