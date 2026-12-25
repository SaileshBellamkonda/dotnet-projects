// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using GoldBull.Ssh.Certificates.Types.Doubles;

namespace GoldBull.Ssh.Certificates.Types;

// What a certificate login must not let through: damaged bytes, names outside a scope, lists that name nobody, and what
// stands beside a forced command.
public sealed partial class UserCertificateTests
{
	[Theory]
	[InlineData("ecdsa")]
	[InlineData("rsa")]
	[Trait("Case", "TC-CERT-006")]
	public async Task EveryChangedByte_AndEveryCut_IsRefused(string family)
	{
		TestCertificate certificate = UserCertificate(Own(family == "rsa" ? SubjectKey.Rsa(2048) : SubjectKey.Ecdsa())) with
		{
			CriticalOptions = [("force-command", TestCertificate.Text("backup"))],
			Extensions = [("permit-pty", [])],
		};
		byte[] blob = certificate.Issue(Authority);
		SshCertificatePublicKeyVerifier verifier = new(Trust(), Time);
		Assert.True((await verifier.VerifyAsync(Attempt(certificate, blob), Token)).Accepted);
		List<int> accepted = [];

		for (int index = 0; index < blob.Length; index++)
		{
			byte[] changed = [.. blob];
			changed[index] ^= 0x01;

			// Nothing but a refusal comes of damaged bytes: no exception of another kind leaves the verifier.
			if ((await verifier.VerifyAsync(Attempt(certificate, changed), Token)).Accepted
				|| (await verifier.VerifyAsync(Attempt(certificate, blob[..index]), Token)).Accepted)
			{
				accepted.Add(index);
			}
		}

		Assert.Empty(accepted);
	}

	[Fact]
	[Trait("Case", "TC-CERT-014")]
	public async Task EmptyPrincipalList_AuthenticatesNoUser()
	{
		CertificateServer server = await StartServerAsync();

		await RefusedAsync(server, UserCertificate() with { Principals = [] });
	}

	[Theory]
	[InlineData("ali*", true)]
	[InlineData("?lice", true)]
	[InlineData("deploy-*", false)]
	[InlineData("ALICE", false)]
	[Trait("Case", "TC-CERT-032")]
	public async Task UserName_OutsideTheScopeOfTheAuthority_IsRefused(string scope, bool accepted)
	{
		CertificateServer server = await StartServerAsync(Trust(scope));

		await AssertOutcomeAsync<SshAuthenticationException>(LogOnAsync(server, UserCertificate()), accepted);
	}

	[Fact]
	[Trait("Case", "TC-CERT-031")]
	public async Task SerialRevokedWhileTheServerRuns_IsRefusedFromThenOn()
	{
		SshCertificateTrustOptions trust = Trust();
		CertificateServer server = await StartServerAsync(trust);
		TestCertificate certificate = UserCertificate() with { Serial = 7 };
		await LogOnAsync(server, certificate);

		trust.Authorities[0].RevokedSerials.Add(7);

		await RefusedAsync(server, certificate);
	}

	[Theory]
	[InlineData("192.0.2.9", "192.0.2.9", true)]
	[InlineData("192.0.2.9", "::ffff:192.0.2.9", true)]
	[InlineData("2001:DB8::*", "2001:db8::9", true)]
	[InlineData("*.*.*.9", "192.0.2.9", true)]
	[InlineData("192.0.2.9/24", "192.0.2.9", false)]
	[InlineData("192.0.2", "192.0.0.2", false)]
	[InlineData("0.0.0.0/0", "2001:db8::9", false)]
	[InlineData("192.0.2.0/24", null, false)]
	[Trait("Case", "TC-CERT-023")]
	public async Task SourceAddressList_NamesOnlyWhatItSays(string list, string? address, bool accepted)
	{
		TestCertificate certificate = UserCertificate() with { CriticalOptions = [("source-address", TestCertificate.Text(list))] };
		SshCertificatePublicKeyVerifier verifier = new(Trust(), Time);
		SshPublicKeyAttempt attempt = Attempt(certificate, certificate.Issue(Authority), address);

		Assert.Equal(accepted, (await verifier.VerifyAsync(attempt, Token)).Accepted);
	}

	[Fact]
	[Trait("Case", "TC-CERT-021")]
	public async Task ForcedCommand_ThatCannotRun_RunsNothingInstead()
	{
		CertificateServer server = await StartServerAsync();
		ISshConnection connection = await LogOnAsync(
			server,
			UserCertificate() with { CriticalOptions = [("force-command", TestCertificate.Text(string.Empty))] });

		foreach (SshRequest request in new[] { SshSessionRequests.Command("id"), SshSessionRequests.Shell(), SshSessionRequests.Subsystem("sftp") })
		{
			await using ISshChannel channel = await connection.OpenChannelAsync("session", cancellationToken: Token);
			Assert.False(await channel.SendRequestAsync(request, Token));
		}

		await RefusedAsync(server, UserCertificate() with { CriticalOptions = [("force-command", TestCertificate.Text("backup\0 extra"))] });
		Assert.Empty(server.Commands);
	}

	[Fact]
	[Trait("Case", "TC-CERT-021")]
	public async Task SubsystemOfTheServer_RunsOnlyWithoutAForcedCommand()
	{
		CertificateServer server = await StartServerAsync();
		ISshConnection free = await LogOnAsync(server, UserCertificate());
		await using ISshChannel channel = await free.OpenChannelAsync("session", cancellationToken: Token);

		Assert.True(await channel.SendRequestAsync(SshSessionRequests.Subsystem("sftp"), Token));

		Assert.Equal(["subsystem"], server.Commands);
	}

	[Theory]
	[InlineData("principals")]
	[InlineData("options")]
	[Trait("Case", "TC-CERT-035")]
	public void ListOfManyEntries_IsReadWithinItsLimits(string list)
	{
		string[] names = [.. Enumerable.Range(0, 20000).Select(number => number.ToString("D6", CultureInfo.InvariantCulture))];
		TestCertificate certificate = list == "principals"
			? UserCertificate() with { Principals = names }
			: UserCertificate() with { Extensions = [.. names.Select(name => (name + "@example.com", Array.Empty<byte>()))] };
		byte[] blob = certificate.Issue(Authority);

		if (list == "principals")
		{
			Assert.Equal(SshKeyFailure.Malformed, Assert.Throws<SshKeyException>(() => SshCertificate.Parse(blob)).Failure);
		}
		else
		{
			Assert.Equal(names.Length, SshCertificate.Parse(blob).Extensions.Count);
		}
	}

	// A certificate is one credential with the key it certifies, so neither counts a second time beside the other.
	[Fact]
	[Trait("Case", "TC-CERT-002")]
	public async Task Fingerprint_IsThatOfTheCertifiedKey_AndTheTypesDoNotMix()
	{
		TestCertificate certificate = UserCertificate();
		byte[] blob = certificate.Issue(Authority);
		CertificateServer server = await StartServerAsync();
		Assert.True(server.Registry.KeyTypes.TryGet(certificate.KeyType, out ISshKeyType? type));
		Assert.True(server.Registry.KeyTypes.TryGet("ecdsa-sha2-nistp384-cert", out ISshKeyType? other));

		ReadOnlyMemory<byte> input = type.GetFingerprintInput(new SshPublicKey { KeyType = certificate.KeyType, Blob = blob });

		Assert.Equal(certificate.Subject.PublicKey().Blob.ToArray(), input.ToArray());
		Assert.True(type.IsValidPublicKey(blob));
		Assert.False(other.IsValidPublicKey(blob));
		await Assert.ThrowsAsync<SshAuthenticationException>(() => LogOnAsync(
			server,
			new CertificateCredential(certificate.KeyType, blob, certificate.Subject, "ecdsa-sha2-nistp384-cert")));
	}

	[Fact]
	[Trait("Case", "TC-CERT-034")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The pair owns the private key it is given.")]
	public async Task RsaCertificateInAnAgent_SignsWithSha2()
	{
		SubjectKey subject = Own(SubjectKey.Rsa(2048));
		TestCertificate certificate = UserCertificate(subject);
		byte[] blob = certificate.Issue(Authority);
		using SshCertificatePrivateKey key = new(SshCertificate.Parse(blob), subject.ToPrivateKey());
		CertificateServer server = await StartServerAsync();
		await using SshAgent agent = new(server.Registry);
		InProcessAgent connector = new(agent, Token);
		byte[] fields = key.ExportAgentPrivateKey().ToArray();
		await using (ISshCarrier adding = await connector.ConnectCarrierAsync())
		{
			byte[] added = await ExchangeAsync(
				adding.Stream,
				[17, .. new PeerDataWriter().WriteString(certificate.KeyType).ToArray(), .. fields, .. new PeerDataWriter().WriteString("certificate").ToArray()]);
			Assert.Equal([6], added);
		}

		await using SshAgentClient client = new(connector);
		SshAgentIdentity identity = Assert.Single(await client.GetIdentitiesAsync(Token));

		Assert.Equal(["rsa-sha2-512-cert", "rsa-sha2-256-cert"], identity.Algorithms);
		await LogOnAsync(server, identity);
	}

	private static SshPublicKeyAttempt Attempt(TestCertificate certificate, byte[] blob, string? address = "192.0.2.9") => new()
	{
		UserName = "alice",
		PublicKey = new SshPublicKey { KeyType = certificate.KeyType, Blob = blob },
		Algorithm = certificate.KeyType,
		RemoteEndPoint = address is null ? null : new IPEndPoint(IPAddress.Parse(address), 40000),
	};

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The client and the agent dispose the ends they get.")]
	private sealed class InProcessAgent(SshAgent agent, CancellationToken cancellationToken) : ISshAgentConnector
	{
		public ValueTask<ISshCarrier> ConnectCarrierAsync()
		{
			(InMemoryCarrier client, InMemoryCarrier server) = InMemoryCarrier.CreatePair();
			_ = agent.ServeAsync(server, cancellationToken);

			return ValueTask.FromResult<ISshCarrier>(client);
		}

		public async ValueTask<ISshDuplex> ConnectAsync(CancellationToken cancellationToken = default) => await ConnectCarrierAsync();
	}
}
