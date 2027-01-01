// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

using GoldBull.Ssh.Client.Authentication;
using GoldBull.Ssh.Client.Connections;
using GoldBull.Ssh.Client.Sessions;
using GoldBull.Ssh.Keys;
using GoldBull.Ssh.Server.Policy;

using Microsoft.Extensions.DependencyInjection;

using CancellationTokenSource deadline = new(TimeSpan.FromMinutes(1));
CancellationToken cancellationToken = deadline.Token;

// Keys and files live for this run only.
using TempFolder folder = new();
using SshEcdsaPrivateKey hostKey = SampleHosts.NewKey();
using SshEcdsaPrivateKey userKey = SampleHosts.NewKey();
using SshEcdsaPrivateKey strangerKey = SampleHosts.NewKey();

SshAuthorizedKeysFile authorizedKeys = new(folder.File("authorized_keys"));
await authorizedKeys.AddAsync("deploy", new SshAuthorizedKey { Key = userKey.PublicKey }, cancellationToken).ConfigureAwait(false);

// The server: a host key, the keys that may log in, a policy and what runs commands.
SampleServer server = await SampleServer.StartAsync(
	builder => builder
		.AddHostKey(SampleHosts.OWNER, "host", hostKey)
		.ConfigureAuthentication(authentication => authentication.UseAuthorizedKeyStore(SampleHosts.OWNER, authorizedKeys))
		.AddAccessPolicy(SampleHosts.OWNER, "rules", options =>
		{
			// Whatever no rule allows is refused.
			options.Sessions.Add(new SshSessionAccessRule { Effect = SshAccessRuleEffect.Allow, Kind = SshSessionAccessKind.Login, UserName = "deploy" });
			options.Sessions.Add(new SshSessionAccessRule { Effect = SshAccessRuleEffect.Allow, Kind = SshSessionAccessKind.Command, UserName = "deploy" });
		})
		.UseCommandHandler(SampleHosts.OWNER, new SampleCommands()),
	cancellationToken).ConfigureAwait(false);
await using ConfiguredAsyncDisposable serverRelease = server.ConfigureAwait(false);
Console.WriteLine($"Server listens on {SampleHosts.ADDRESS}:{server.Port}.");

// The client: it trusts the host key it finds in its known-hosts store.
SshKnownHostsFile knownHosts = await SampleHosts.TrustAsync(folder.File("known_hosts"), [(server.Port, hostKey)], cancellationToken).ConfigureAwait(false);
ServiceProvider services = SampleHosts.BuildClient(client =>
	client.ConfigureAuthentication(authentication => authentication.UseKnownHostStore(SampleHosts.OWNER, knownHosts)));
await using ConfiguredAsyncDisposable servicesRelease = services.ConfigureAwait(false);
ISshClient client = services.GetRequiredService<ISshClient>();
ISshSessionClient sessions = services.GetRequiredService<ISshSessionClient>();

ISshConnection connection = await client.ConnectAsync(SampleHosts.Identity(server.Port, "deploy", userKey), cancellationToken).ConfigureAwait(false);
await using (connection.ConfigureAwait(false))
{
	Console.WriteLine("Logged in as deploy with a public key.");
	(string output, uint? status) = await SampleHosts.RunAsync(sessions, connection, "uptime", cancellationToken).ConfigureAwait(false);
	Console.WriteLine($"Output: {output}");
	Console.WriteLine($"Exit status: {status}");
	SampleHosts.Expect(status == 0 && output == "deploy ran: uptime", "the command did not run");
}

// A key that the store does not hold does not get in.
try
{
	ISshConnection refused = await client.ConnectAsync(SampleHosts.Identity(server.Port, "deploy", strangerKey), cancellationToken).ConfigureAwait(false);
	await using ConfiguredAsyncDisposable refusedRelease = refused.ConfigureAwait(false);
	SampleHosts.Expect(false, "an unknown key logged in");
}
catch (SshAuthenticationException)
{
	Console.WriteLine("A key that is not authorized is refused.");
}
