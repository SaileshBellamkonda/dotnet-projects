// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;
using System.Text;

using GoldBull.Ssh.Audit;
using GoldBull.Ssh.Client.Connections;
using GoldBull.Ssh.Client.Sessions;
using GoldBull.Ssh.Keys;
using GoldBull.Ssh.Server.Policy;

using Microsoft.Extensions.DependencyInjection;

using CancellationTokenSource deadline = new(TimeSpan.FromMinutes(1));
CancellationToken cancellationToken = deadline.Token;

using TempFolder folder = new();
using SshEcdsaPrivateKey hostKey = SampleHosts.NewKey();
using SshEcdsaPrivateKey userKey = SampleHosts.NewKey();
string recordings = folder.Folder("recordings");
MemoryAuditStore store = new();

SshAuthorizedKeysFile authorizedKeys = new(folder.File("authorized_keys"));
await authorizedKeys.AddAsync("deploy", new SshAuthorizedKey { Key = userKey.PublicKey }, cancellationToken).ConfigureAwait(false);

SampleServer server = await SampleServer.StartAsync(
	builder => builder
		.AddHostKey(SampleHosts.OWNER, "host", hostKey)
		.ConfigureAuthentication(authentication => authentication.UseAuthorizedKeyStore(SampleHosts.OWNER, authorizedKeys))
		.AddAccessPolicy(SampleHosts.OWNER, "rules", options =>
		{
			options.Sessions.Add(new SshSessionAccessRule { Effect = SshAccessRuleEffect.Allow, Kind = SshSessionAccessKind.Login });
			options.Sessions.Add(new SshSessionAccessRule { Effect = SshAccessRuleEffect.Allow, Kind = SshSessionAccessKind.Shell });
		})
		.UseShellHandler(SampleHosts.OWNER, new OneLineShell())
		.ConfigureGovernance(governance =>
		{
			governance.AddAuditTrail(SampleHosts.OWNER);
			governance.AddAuditSink(SampleHosts.OWNER, "store", store);
		})
		.ConfigureObservability(observability => observability.AddSessionRecording(SampleHosts.OWNER, options =>
		{
			options.Enabled = true;
			options.Directory = recordings;
		})),
	cancellationToken).ConfigureAwait(false);
await using ConfiguredAsyncDisposable serverRelease = server.ConfigureAwait(false);
SshAuditTrail trail = server.Services.GetRequiredService<SshAuditTrail>();

// One terminal session.
SshKnownHostsFile knownHosts = await SampleHosts.TrustAsync(folder.File("known_hosts"), [(server.Port, hostKey)], cancellationToken).ConfigureAwait(false);
ServiceProvider services = SampleHosts.BuildClient(client =>
	client.ConfigureAuthentication(authentication => authentication.UseKnownHostStore(SampleHosts.OWNER, knownHosts)));
await using (services.ConfigureAwait(false))
{
	ISshConnection connection = await services.GetRequiredService<ISshClient>()
		.ConnectAsync(SampleHosts.Identity(server.Port, "deploy", userKey), cancellationToken).ConfigureAwait(false);
	await using ConfiguredAsyncDisposable connectionRelease = connection.ConfigureAwait(false);
	ISshChannel channel = await connection.OpenChannelAsync("session", cancellationToken: cancellationToken).ConfigureAwait(false);
	await using ConfiguredAsyncDisposable channelRelease = channel.ConfigureAwait(false);
	ISshRemoteProgram shell = await services.GetRequiredService<ISshSessionClient>().StartShellAsync(
		channel,
		new SshSessionRequest { Terminal = new SshTerminalRequest { Type = "xterm", Size = new SshTerminalSize(80, 24) } },
		cancellationToken).ConfigureAwait(false);
	await using ConfiguredAsyncDisposable shellRelease = shell.ConfigureAwait(false);

	await channel.Stream.WriteAsync("date\n"u8.ToArray(), cancellationToken).ConfigureAwait(false);
	using StreamReader reader = new(channel.Stream);
	Console.WriteLine($"The client saw: {(await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false)).ReplaceLineEndings(" | ")}");
	await shell.Completion.WaitAsync(cancellationToken).ConfigureAwait(false);
}

// Stopping the server completes the recording and hands the queued events to the store.
await server.DisposeAsync().ConfigureAwait(false);

SshAuditChainHead head = trail.Head ?? throw new InvalidOperationException("The sample failed: nothing was audited.");
IReadOnlyList<SshAuditRecord> records = store.Records;
Console.WriteLine($"Audit trail, {records.Count} events:");

foreach (SshAuditRecord record in records)
{
	Console.WriteLine($"  {record.Event.Sequence}. {record.Event.Type} {record.Event.Outcome} {record.Event.UserName}");
}

// The head is kept apart from the store, so that events cut off the end are missed too.
SshAuditVerification intact = SshAuditChainVerifier.Verify(records, head);
Console.WriteLine($"Check of the stored chain: {intact.Fault}.");
SampleHosts.Expect(intact.Fault == SshAuditChainFault.None, "the chain does not hold");

SshAuditRecord[] altered = [.. records];
altered[1] = altered[1] with { Event = altered[1].Event with { UserName = "mallory" } };
Report("a changed user name", SshAuditChainVerifier.Verify(altered, head), SshAuditChainFault.Altered);
Report("a removed event", SshAuditChainVerifier.Verify([records[0], .. records.Skip(2)], head), SshAuditChainFault.NotLinked);
Report("a cut off end", SshAuditChainVerifier.Verify([.. records.SkipLast(1)], head), SshAuditChainFault.TailMissing);

// Play the recording: it holds what the terminal showed, at the pace it was shown.
SshRecordingDirectory directory = new(recordings);
List<Stream> parts = [];

await foreach (string name in directory.ListPartsAsync(cancellationToken).ConfigureAwait(false))
{
	parts.Add(await directory.OpenPartAsync(name, cancellationToken).ConfigureAwait(false));
}

SampleHosts.Expect(parts.Count == 1, "expected one recording");
MemoryStream played = new();
await using ConfiguredAsyncDisposable playedRelease = played.ConfigureAwait(false);
await SshRecordingPlayer.PlayAsync(parts, played, cancellationToken: cancellationToken).ConfigureAwait(false);
await parts[0].DisposeAsync().ConfigureAwait(false);
string screen = Encoding.UTF8.GetString(played.ToArray());
Console.WriteLine($"The recording shows: {screen.ReplaceLineEndings(" | ")}");
SampleHosts.Expect(screen.Contains("Hello, deploy.", StringComparison.Ordinal), "the recording lacks the output");

static void Report(string what, SshAuditVerification result, SshAuditChainFault expected)
{
	Console.WriteLine($"Check after {what}: {result.Fault}, intact up to event {result.LastIntactSequence}.");
	SampleHosts.Expect(result.Fault == expected, $"{what} was not found");
}
