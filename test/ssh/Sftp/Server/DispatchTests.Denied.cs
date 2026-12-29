// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.Ssh.Sftp.Server.Tests.Doubles;

using static GoldBull.Ssh.Sftp.Server.Tests.Doubles.Sftp;

namespace GoldBull.Ssh.Sftp.Server.Tests;

// Specification: none (GoldBull design). What a policy hides is not told by how a request about it fails.
public sealed partial class DispatchTests
{
	private const string WHERE = "where@example.com";

	// "private" is denied and holds a file and a folder; "way" is a link to it; "open" holds a file and is allowed.
	private async Task<(SftpHost Host, SftpClient Client)> StartHidingAsync(ISshSftpExtensionHandler? extension = null)
	{
		RecordingPathPolicy policy = new()
		{
			Denies = static request => request.Path == "/private" || request.Path.StartsWith("/private/", StringComparison.Ordinal),
		};
		SftpHost host = await SftpHost.StartAsync(Token, new SftpHostSettings
		{
			Policy = policy,
			Channels = channels =>
			{
				if (extension is not null)
				{
					channels.AddSftpExtension(SftpHost.OWNER, extension);
				}
			},
		});
		Directory.CreateDirectory(host.Local("private/dir"));
		Directory.CreateDirectory(host.Local("open"));
		await File.WriteAllTextAsync(host.Local("private/file"), "secret", Token);
		await File.WriteAllTextAsync(host.Local("open/file"), "public", Token);
		Directory.CreateSymbolicLink(host.Local("way"), "private");

		return (host, await host.OpenAsync(Token, 6));
	}

	private async Task<uint> AskAsync(SftpClient client, string request, string path) => request switch
	{
		"stat" => (await client.RequestAsync(STAT, Token, fields => fields.WriteString(path).WriteUInt32(0))).Status,
		"lstat" => (await client.RequestAsync(LSTAT, Token, fields => fields.WriteString(path).WriteUInt32(0))).Status,
		"open" => (await client.OpenFileAsync(path, ACE_READ_DATA, OPEN_EXISTING, Token)).Status,
		"opendir" => (await client.PathAsync(OPENDIR, path, Token)).Status,
		"remove" => (await client.PathAsync(REMOVE, path, Token)).Status,
		"rmdir" => (await client.PathAsync(RMDIR, path, Token)).Status,
		"readlink" => (await client.PathAsync(READLINK, path, Token)).Status,
		"mkdir" => (await client.RequestAsync(MKDIR, Token, fields => fields.WriteString(path).WriteUInt32(0).WriteByte(2))).Status,
		"setstat" => await client.SetAttributesAsync(path, Token, permissions: 420),
		"rename-from" => (await client.RequestAsync(RENAME, Token, fields => fields.WriteString(path).WriteString("open/new").WriteUInt32(0))).Status,
		"rename-to" => (await client.RequestAsync(RENAME, Token, fields => fields.WriteString("open/file").WriteString(path).WriteUInt32(0))).Status,
		"symlink" => (await client.RequestAsync(LINK, Token, fields => fields.WriteString(path).WriteString("target").WriteBoolean(true))).Status,
		"link-from" => (await client.RequestAsync(LINK, Token, fields => fields.WriteString("open/new").WriteString(path).WriteBoolean(false))).Status,
		"link-to" => (await client.RequestAsync(LINK, Token, fields => fields.WriteString(path).WriteString("open/file").WriteBoolean(false))).Status,
		_ => (await client.ExtendedAsync("space-available", Token, fields => fields.WriteString(path))).Status,
	};

	// Whether the parent is missing, is a file or is there, and whether the way to it is a link.
	[Theory]
	[Trait("Case", "TC-SFTPSRV-016")]
	[InlineData("stat")]
	[InlineData("lstat")]
	[InlineData("open")]
	[InlineData("opendir")]
	[InlineData("remove")]
	[InlineData("rmdir")]
	[InlineData("readlink")]
	[InlineData("mkdir")]
	[InlineData("setstat")]
	[InlineData("rename-from")]
	[InlineData("rename-to")]
	[InlineData("symlink")]
	[InlineData("link-from")]
	[InlineData("link-to")]
	[InlineData("space")]
	public async Task DeniedPath_AnswersPermissionDeniedWhateverIsThere(string request)
	{
		(SftpHost host, SftpClient client) = await StartHidingAsync();
		await using SftpHost owned = host;
		string[] paths = ["private/missing/x", "private/file/x", "private/dir/x", "way/missing/x", "way/file/x"];
		List<string> answers = [];

		foreach (string path in paths)
		{
			answers.Add($"{path} {await AskAsync(client, request, path)}");
		}

		Assert.Equal(paths.Select(static path => $"{path} {PERMISSION_DENIED}"), answers);
	}

	[Theory]
	[Trait("Case", "TC-SFTPSRV-016")]
	[InlineData("stat")]
	[InlineData("open")]
	[InlineData("remove")]
	public async Task AllowedPath_StillSaysWhatIsMissing(string request)
	{
		(SftpHost host, SftpClient client) = await StartHidingAsync();
		await using SftpHost owned = host;

		Assert.Equal(NO_SUCH_FILE, await AskAsync(client, request, "open/missing/x"));
	}

	// An extension that only resolves a path learns no more than a client does.
	[Theory]
	[Trait("Case", "TC-SFTPSRV-016")]
	[InlineData("/private/file")]
	[InlineData("/private/missing/x")]
	[InlineData("/way/dir")]
	public async Task DeniedPath_IsNotResolvedForAnExtension(string path)
	{
		(SftpHost host, SftpClient client) = await StartHidingAsync(new Where(path));
		await using SftpHost owned = host;

		Assert.Equal(PERMISSION_DENIED, (await client.ExtendedAsync(WHERE, Token)).Status);
	}

	/// <summary>Resolves one path through the files an extension is given.</summary>
	private sealed class Where(string path) : ISshSftpExtensionHandler
	{
		public SshSftpExtension Announcement => new(WHERE, Encoding.ASCII.GetBytes("1"));

		public IReadOnlyList<byte> PacketTypes => [];

		public async ValueTask<SshSftpExtensionReply> HandleAsync(ISshSftpExtensionRequest request, CancellationToken cancellationToken = default)
		{
			_ = await request.FileSystem.ResolvePathAsync(path, followFinalLink: true, cancellationToken);

			return new SshSftpExtensionReply();
		}
	}
}
