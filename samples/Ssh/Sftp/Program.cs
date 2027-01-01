// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;
using System.Text;

using GoldBull.Ssh.Client.Connections;
using GoldBull.Ssh.Keys;
using GoldBull.Ssh.Server.Policy;

using Microsoft.Extensions.DependencyInjection;

using CancellationTokenSource deadline = new(TimeSpan.FromMinutes(1));
CancellationToken cancellationToken = deadline.Token;

using TempFolder folder = new();
using SshEcdsaPrivateKey hostKey = SampleHosts.NewKey();
using SshEcdsaPrivateKey userKey = SampleHosts.NewKey();

// What the server serves: a folder to work in, one that is read only and one that is closed.
string root = folder.Folder("served");
string readOnly = Directory.CreateDirectory(Path.Combine(root, "published")).FullName;
string closed = Directory.CreateDirectory(Path.Combine(root, "private")).FullName;

// The paths of the file service start at the served folder, so the client and the path rules name "/published".
await File.WriteAllTextAsync(Path.Combine(readOnly, "notes.txt"), "read me", cancellationToken).ConfigureAwait(false);
await File.WriteAllTextAsync(Path.Combine(closed, "secret.txt"), "not for you", cancellationToken).ConfigureAwait(false);

SshAuthorizedKeysFile authorizedKeys = new(folder.File("authorized_keys"));
await authorizedKeys.AddAsync("deploy", new SshAuthorizedKey { Key = userKey.PublicKey }, cancellationToken).ConfigureAwait(false);

#pragma warning disable GBSSH001 // SFTP is experimental.
SampleServer server = await SampleServer.StartAsync(
	builder =>
	{
		builder
			.AddHostKey(SampleHosts.OWNER, "host", hostKey)
			.ConfigureAuthentication(authentication => authentication.UseAuthorizedKeyStore(SampleHosts.OWNER, authorizedKeys))
			.AddAccessPolicy(SampleHosts.OWNER, "rules", options =>
			{
				options.Sessions.Add(new SshSessionAccessRule { Effect = SshAccessRuleEffect.Allow, Kind = SshSessionAccessKind.Login });
				options.Sessions.Add(new SshSessionAccessRule { Effect = SshAccessRuleEffect.Allow, Kind = SshSessionAccessKind.Subsystem, Value = "sftp" });

				// A rule without operations is for all of them; a denial wins over an allowance.
				options.Paths.Add(new SshPathAccessRule { Effect = SshAccessRuleEffect.Allow, Folder = "/" });
				SshPathAccessRule noChanges = new() { Effect = SshAccessRuleEffect.Deny, Folder = "/published" };

				foreach (SshPathOperation operation in (SshPathOperation[])[SshPathOperation.Write, SshPathOperation.Create, SshPathOperation.Delete, SshPathOperation.ChangeAttributes])
				{
					noChanges.Operations.Add(operation);
				}

				options.Paths.Add(noChanges);
				options.Paths.Add(new SshPathAccessRule { Effect = SshAccessRuleEffect.Deny, Folder = "/private" });
			});

		builder.ConfigureChannels(channels =>
		{
			channels.AddSftpServer(SampleHosts.OWNER, options => options.Enabled = true);
			channels.UseSftpLocalFileSystem(SampleHosts.OWNER, root);
		});
	},
	cancellationToken).ConfigureAwait(false);
await using ConfiguredAsyncDisposable serverRelease = server.ConfigureAwait(false);

SshKnownHostsFile knownHosts = await SampleHosts.TrustAsync(folder.File("known_hosts"), [(server.Port, hostKey)], cancellationToken).ConfigureAwait(false);
ServiceProvider services = SampleHosts.BuildClient(client =>
{
	client.ConfigureAuthentication(authentication => authentication.UseKnownHostStore(SampleHosts.OWNER, knownHosts));
	client.ConfigureChannels(channels => channels.AddSftpClient(SampleHosts.OWNER, options => options.Enabled = true));
});
await using ConfiguredAsyncDisposable servicesRelease = services.ConfigureAwait(false);

ISshConnection connection = await services.GetRequiredService<ISshClient>()
	.ConnectAsync(SampleHosts.Identity(server.Port, "deploy", userKey), cancellationToken).ConfigureAwait(false);
await using ConfiguredAsyncDisposable connectionRelease = connection.ConfigureAwait(false);
ISshSftpClient sftp = await services.GetRequiredService<ISshSftpClientFactory>().OpenAsync(connection, cancellationToken).ConfigureAwait(false);
await using ConfiguredAsyncDisposable sftpRelease = sftp.ConfigureAwait(false);

// Upload, list and download.
MemoryStream report = new(Encoding.UTF8.GetBytes("All systems are up."));
await using (report.ConfigureAwait(false))
{
	long sent = await sftp.UploadAsync(report, "/report.txt", cancellationToken: cancellationToken).ConfigureAwait(false);
	Console.WriteLine($"Uploaded report.txt, {sent} bytes.");
}

Console.WriteLine("The served folder holds:");
List<string> names = [];

await foreach (SshSftpEntry entry in sftp.ReadDirectoryAsync("/", cancellationToken).ConfigureAwait(false))
{
	if (entry.Name is not "." and not "..")
	{
		names.Add(entry.Name);
		Console.WriteLine($"  {entry.Name} ({entry.Attributes.Type})");
	}
}

SampleHosts.Expect(names.Contains("report.txt"), "the upload is not listed");

MemoryStream download = new();
await using (download.ConfigureAwait(false))
{
	await sftp.DownloadAsync("/published/notes.txt", download, cancellationToken: cancellationToken).ConfigureAwait(false);
	string notes = Encoding.UTF8.GetString(download.ToArray());
	Console.WriteLine($"Downloaded published/notes.txt: {notes}");
	SampleHosts.Expect(notes == "read me", "the download differs");
}

// The path rules refuse the rest.
await ExpectDeniedAsync("upload into published/", async token =>
{
	MemoryStream source = new("x"u8.ToArray());
	await using ConfiguredAsyncDisposable sourceRelease = source.ConfigureAwait(false);
	await sftp.UploadAsync(source, "/published/new.txt", cancellationToken: token).ConfigureAwait(false);
}, cancellationToken).ConfigureAwait(false);

await ExpectDeniedAsync("download of private/secret.txt", async token =>
{
	MemoryStream destination = new();
	await using ConfiguredAsyncDisposable destinationRelease = destination.ConfigureAwait(false);
	await sftp.DownloadAsync("/private/secret.txt", destination, cancellationToken: token).ConfigureAwait(false);
}, cancellationToken).ConfigureAwait(false);

static async Task ExpectDeniedAsync(string what, Func<CancellationToken, Task> attempt, CancellationToken cancellationToken = default)
{
	try
	{
		await attempt(cancellationToken).ConfigureAwait(false);
	}
	catch (SshException exception) when ((exception as SshSftpException ?? exception.InnerException as SshSftpException) is { Status: SshSftpStatusCode.PermissionDenied })
	{
		Console.WriteLine($"Refused: {what}.");
		return;
	}

	SampleHosts.Expect(false, $"{what} was allowed");
}
#pragma warning restore GBSSH001
