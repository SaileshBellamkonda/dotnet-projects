// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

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
await File.WriteAllTextAsync(Path.Combine(readOnly, "notes.txt"), "read me", cancellationToken);
await File.WriteAllTextAsync(Path.Combine(closed, "secret.txt"), "not for you", cancellationToken);

SshAuthorizedKeysFile authorizedKeys = new(folder.File("authorized_keys"));
await authorizedKeys.AddAsync("deploy", new SshAuthorizedKey { Key = userKey.PublicKey }, cancellationToken);

#pragma warning disable GBSSH001 // SFTP is experimental.
await using SampleServer server = await SampleServer.StartAsync(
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
	cancellationToken);

SshKnownHostsFile knownHosts = await SampleHosts.TrustAsync(folder.File("known_hosts"), (server.Port, hostKey));
await using ServiceProvider services = SampleHosts.BuildClient(client =>
{
	client.ConfigureAuthentication(authentication => authentication.UseKnownHostStore(SampleHosts.OWNER, knownHosts));
	client.ConfigureChannels(channels => channels.AddSftpClient(SampleHosts.OWNER, options => options.Enabled = true));
});

await using ISshConnection connection = await services.GetRequiredService<ISshClient>()
	.ConnectAsync(SampleHosts.Identity(server.Port, "deploy", userKey), cancellationToken);
await using ISshSftpClient sftp = await services.GetRequiredService<ISshSftpClientFactory>().OpenAsync(connection, cancellationToken);

// Upload, list and download.
using (MemoryStream source = new(Encoding.UTF8.GetBytes("All systems are up.")))
{
	long sent = await sftp.UploadAsync(source, "/report.txt", cancellationToken: cancellationToken);
	Console.WriteLine($"Uploaded report.txt, {sent} bytes.");
}

Console.WriteLine("The served folder holds:");
List<string> names = [];

await foreach (SshSftpEntry entry in sftp.ReadDirectoryAsync("/", cancellationToken))
{
	if (entry.Name is not "." and not "..")
	{
		names.Add(entry.Name);
		Console.WriteLine($"  {entry.Name} ({entry.Attributes.Type})");
	}
}

SampleHosts.Expect(names.Contains("report.txt"), "the upload is not listed");

using (MemoryStream destination = new())
{
	await sftp.DownloadAsync("/published/notes.txt", destination, cancellationToken: cancellationToken);
	string notes = Encoding.UTF8.GetString(destination.ToArray());
	Console.WriteLine($"Downloaded published/notes.txt: {notes}");
	SampleHosts.Expect(notes == "read me", "the download differs");
}

// The path rules refuse the rest.
await ExpectDeniedAsync("upload into published/", async () =>
{
	using MemoryStream source = new("x"u8.ToArray());
	await sftp.UploadAsync(source, "/published/new.txt", cancellationToken: cancellationToken);
});

await ExpectDeniedAsync("download of private/secret.txt", async () =>
{
	using MemoryStream destination = new();
	await sftp.DownloadAsync("/private/secret.txt", destination, cancellationToken: cancellationToken);
});

static async Task ExpectDeniedAsync(string what, Func<Task> attempt)
{
	try
	{
		await attempt();
	}
	catch (SshException exception) when ((exception as SshSftpException ?? exception.InnerException as SshSftpException) is { Status: SshSftpStatusCode.PermissionDenied })
	{
		Console.WriteLine($"Refused: {what}.");
		return;
	}

	SampleHosts.Expect(false, $"{what} was allowed");
}
#pragma warning restore GBSSH001
