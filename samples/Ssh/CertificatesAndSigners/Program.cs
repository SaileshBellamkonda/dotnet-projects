// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

using GoldBull.Ssh.Certificates.Types;
using GoldBull.Ssh.Client.Authentication;
using GoldBull.Ssh.Client.Connections;
using GoldBull.Ssh.Client.Sessions;
using GoldBull.Ssh.Server.Policy;

using Microsoft.Extensions.DependencyInjection;

using CancellationTokenSource deadline = new(TimeSpan.FromMinutes(1));
CancellationToken cancellationToken = deadline.Token;

// Two authorities, one for users and one for hosts, and the keys they certify. The user's key stays in a vault.
using VaultSigner userAuthority = new("user authority");
using VaultSigner hostAuthority = new("host authority");
using VaultSigner userKey = new("deploy");
using SshEcdsaPrivateKey hostKey = SampleHosts.NewKey();

#pragma warning disable GBSSH005 // Certificates is experimental.
DateTimeOffset tomorrow = DateTimeOffset.UtcNow.AddDays(1);
SshCertificate hostCertificate = await CertificateIssuer.IssueAsync(
	hostAuthority, hostKey.PublicKey, SshCertificateRole.Host, SampleHosts.ADDRESS, tomorrow, cancellationToken).ConfigureAwait(false);
SshCertificate userCertificate = await CertificateIssuer.IssueAsync(
	userAuthority, userKey.PublicKey, SshCertificateRole.User, "deploy", tomorrow, cancellationToken).ConfigureAwait(false);
SshCertificate expiredCertificate = await CertificateIssuer.IssueAsync(
	userAuthority, userKey.PublicKey, SshCertificateRole.User, "deploy", DateTimeOffset.UtcNow.AddHours(-1), cancellationToken).ConfigureAwait(false);

// Each side trusts the authority of the other, and only for the names in its scope.
SshCertificateTrustOptions userTrust = new();
userTrust.Authorities.Add(new SshCertificateAuthority { PublicKey = userAuthority.PublicKey, Scope = { "deploy" } });
SshCertificateTrustOptions hostTrust = new();
hostTrust.Authorities.Add(new SshCertificateAuthority { PublicKey = hostAuthority.PublicKey, Scope = { SampleHosts.ADDRESS } });

SampleServer server = await SampleServer.StartAsync(
	builder => builder
		.AddHostKey(SampleHosts.OWNER, "host", new SshCertificateSigner(hostCertificate, hostKey))
		.UsePublicKeyVerifier(SampleHosts.OWNER, new SshCertificatePublicKeyVerifier(userTrust))
		.AddAccessPolicy(SampleHosts.OWNER, "rules", options =>
		{
			options.Sessions.Add(new SshSessionAccessRule { Effect = SshAccessRuleEffect.Allow, Kind = SshSessionAccessKind.Login, UserName = "deploy" });
			options.Sessions.Add(new SshSessionAccessRule { Effect = SshAccessRuleEffect.Allow, Kind = SshSessionAccessKind.Command, UserName = "deploy" });
		})
		.UseCommandHandler(SampleHosts.OWNER, new SampleCommands())
		.ConfigureAlgorithms(algorithms => algorithms.AddCertificates(SampleHosts.OWNER)),
	cancellationToken).ConfigureAwait(false);
await using ConfiguredAsyncDisposable serverRelease = server.ConfigureAwait(false);

// The client has no known-hosts entry: the certificate of the host is what it trusts.
ServiceProvider services = SampleHosts.BuildClient(client =>
	client.ConfigureAlgorithms(algorithms => algorithms.AddCertificates(SampleHosts.OWNER)));
await using ConfiguredAsyncDisposable servicesRelease = services.ConfigureAwait(false);
ISshClient client = services.GetRequiredService<ISshClient>();

Console.WriteLine("Connecting with a user certificate, signed by the vault:");

ISshConnection connection = await client.ConnectAsync(Identity(userCertificate), cancellationToken).ConfigureAwait(false);
await using (connection.ConfigureAwait(false))
{
	(string output, uint? status) = await SampleHosts.RunAsync(
		services.GetRequiredService<ISshSessionClient>(), connection, "whoami", cancellationToken).ConfigureAwait(false);
	Console.WriteLine($"Output: {output}");
	SampleHosts.Expect(status == 0, "the command did not run");
}

Console.WriteLine("Connecting with a certificate that expired an hour ago:");

try
{
	ISshConnection refused = await client.ConnectAsync(Identity(expiredCertificate), cancellationToken).ConfigureAwait(false);
	await using ConfiguredAsyncDisposable refusedRelease = refused.ConfigureAwait(false);
	SampleHosts.Expect(false, "an expired certificate logged in");
}
catch (SshAuthenticationException)
{
	Console.WriteLine("Refused: the certificate is expired.");
}

SshConnectionIdentity Identity(SshCertificate certificate) =>
	SampleHosts.Identity(server.Port, "deploy", new SshCertificateSigner(certificate, userKey)) with
	{
		HostTrust = new SshHostTrust { Verifier = new SshCertificateHostKeyVerifier(hostTrust) },
	};
#pragma warning restore GBSSH005
