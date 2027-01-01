// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

using GoldBull.Ssh.Client.Connections;
using GoldBull.Ssh.Client.Middleware;
using GoldBull.Ssh.Client.Sessions;
using GoldBull.Ssh.Keys;
using GoldBull.Ssh.Server.Middleware;
using GoldBull.Ssh.Server.Policy;

using Microsoft.Extensions.DependencyInjection;

using CancellationTokenSource deadline = new(TimeSpan.FromMinutes(1));
CancellationToken cancellationToken = deadline.Token;

using TempFolder folder = new();
using SshEcdsaPrivateKey hostKey = SampleHosts.NewKey();
using SshEcdsaPrivateKey userKey = SampleHosts.NewKey();

SshAuthorizedKeysFile authorizedKeys = new(folder.File("authorized_keys"));
await authorizedKeys.AddAsync("deploy", new SshAuthorizedKey { Key = userKey.PublicKey }, cancellationToken).ConfigureAwait(false);

RefusalAudit serverAudit = new();
RefusalAudit clientAudit = new();

SampleServer server = await SampleServer.StartAsync(
	builder =>
	{
		builder
			.AddHostKey(SampleHosts.OWNER, "host", hostKey)
			.ConfigureAuthentication(authentication => authentication.UseAuthorizedKeyStore(SampleHosts.OWNER, authorizedKeys))
			.AddAccessPolicy(SampleHosts.OWNER, "rules", options =>
			{
				options.Sessions.Add(new SshSessionAccessRule { Effect = SshAccessRuleEffect.Allow, Kind = SshSessionAccessKind.Login, UserName = "deploy" });
				options.Sessions.Add(new SshSessionAccessRule { Effect = SshAccessRuleEffect.Allow, Kind = SshSessionAccessKind.Command, UserName = "deploy" });
			})
			.UseCommandHandler(SampleHosts.OWNER, new SampleCommands())
			.ConfigureGovernance(governance => governance.AddAuditSink(SampleHosts.OWNER, "refusals", serverAudit));

		// A registration under a name, which an application places by that name and can remove again.
		builder.AddMiddleware(SampleHosts.OWNER, "command-limit", new CommandLimit(3));

		// The blocks give the order: the log first, then for a command the guard and the limit.
		builder.UseMiddleware(pipeline => pipeline
			.ForAll(all => all.Use<ServerLog>())
			.For<SshCommandMiddlewareContext>(commands => commands
				.Use<CommandGuard>()
				.Use("sample/command-limit")));
	},
	cancellationToken).ConfigureAwait(false);
await using ConfiguredAsyncDisposable serverRelease = server.ConfigureAwait(false);

SshKnownHostsFile knownHosts = await SampleHosts.TrustAsync(folder.File("known_hosts"), [(server.Port, hostKey)], cancellationToken).ConfigureAwait(false);
ServiceProvider services = SampleHosts.BuildClient(client =>
{
	client.ConfigureAuthentication(authentication => authentication.UseKnownHostStore(SampleHosts.OWNER, knownHosts));
	client.ConfigureGovernance(governance => governance.AddAuditSink(SampleHosts.OWNER, "refusals", clientAudit));
	client.UseMiddleware(pipeline => pipeline
		.ForAll(all => all.Use<ClientLog>())
		.For<SshClientCommandMiddlewareContext>(commands => commands.Use<ShutdownGuard>()));
});
await using ConfiguredAsyncDisposable servicesRelease = services.ConfigureAwait(false);
ISshClient client = services.GetRequiredService<ISshClient>();
ISshSessionClient sessions = services.GetRequiredService<ISshSessionClient>();

ISshConnection connection = await client.ConnectAsync(SampleHosts.Identity(server.Port, "deploy", userKey), cancellationToken).ConfigureAwait(false);
await using ConfiguredAsyncDisposable connectionRelease = connection.ConfigureAwait(false);

// The guard of the client refuses one, the guard of the server another, and the limit of three ends the rest.
List<string> ran = [];
string[] commands = ["uptime", "shutdown now", "rm -rf /data", "date", "whoami", "df"];

foreach (string command in commands)
{
	try
	{
		(string output, _) = await SampleHosts.RunAsync(sessions, connection, command, cancellationToken).ConfigureAwait(false);
		Console.WriteLine($"'{command}' ran: {output}");
		ran.Add(command);
	}
	catch (SshChannelOpenException exception) when (exception.InnerException is SshClientMiddlewareRefusedException)
	{
		Console.WriteLine($"'{command}' was refused by the client; nothing was sent.");
	}
	catch (SshException exception)
	{
		Console.WriteLine($"'{command}' was refused by the server ({exception.GetType().Name}).");
	}
}

SampleHosts.Expect(ran is ["uptime", "date", "whoami"], $"unexpected commands ran: {string.Join(", ", ran)}");

// Stopping the server writes the audit events that are still queued.
await server.DisposeAsync().ConfigureAwait(false);
Console.WriteLine("Refusals in the audit of the server:");

foreach (string refusal in serverAudit.Refusals)
{
	Console.WriteLine($"  {refusal}");
}

Console.WriteLine("Refusals in the audit of the client:");

foreach (string refusal in clientAudit.Refusals)
{
	Console.WriteLine($"  {refusal}");
}

SampleHosts.Expect(serverAudit.Refusals.Count == 2, "the server did not record both of its refusals");
SampleHosts.Expect(clientAudit.Refusals.Count == 1, "the client did not record its refusal");
