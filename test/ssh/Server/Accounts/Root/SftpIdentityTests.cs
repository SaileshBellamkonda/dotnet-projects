// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Runtime.Versioning;

using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Sftp.Client;
using GoldBull.Ssh.Sftp.FileSystem;
using GoldBull.Ssh.Sftp.Models;
using GoldBull.Ssh.Sftp.Server;

namespace GoldBull.Ssh.Server.Accounts.Root;

/// <summary>SFTP on a server with accounts: the files are reached as the account, by every operation.</summary>
/// <remarks>Specification: draft-ietf-secsh-filexfer-02 sections 6 and 9.</remarks>
[SupportedOSPlatform("linux")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Collection(nameof(KeyHomes))]
public sealed class SftpIdentityTests
{
	private const string ALICE_HOME = KeyHomes.HOMES + "/goldbull-pam";

	/// <summary>TC-ACCOUNTS-115: what is made is owned by the account, and what it may not read is refused by the system.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-115")]
	public async Task SftpIdentity_CreatedFiles_AreTheAccounts()
	{
		KeyHomes.SkipUnlessContainer();
		CancellationToken token = TestContext.Current.CancellationToken;
		string secret = "/root/goldbull-sftp-" + Guid.NewGuid().ToString("N");
		await File.WriteAllTextAsync(secret, "root only", token);
		await using LoginServer server = await SftpSessions.StartAsync();
		await using ISshSftpClient client = await SftpSessions.OpenAsync(server);
		string folder = $"{ALICE_HOME}/identity-{Guid.NewGuid():N}";

		await client.CreateDirectoryAsync(folder, new SshSftpAttributes(), token);
		await SftpSessions.WriteAsync(client, $"{folder}/file", "content");

		Assert.Equal(PamSessions.USER, await SftpSessions.OwnerAsync(folder));
		Assert.Equal(PamSessions.USER, await SftpSessions.OwnerAsync($"{folder}/file"));
		Assert.Equal(SshSftpStatusCode.PermissionDenied, await SftpSessions.StatusAsync(() => SftpSessions.ReadAsync(client, secret)));
		Assert.Equal(
			SshSftpStatusCode.PermissionDenied,
			await SftpSessions.StatusAsync(() => SftpSessions.WriteAsync(client, "/root/goldbull-new", "x")));
	}

	/// <summary>TC-ACCOUNTS-116: each operation on a path works through the two processes.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-116")]
	public async Task SftpIdentity_PathOperations_AreCarriedOut()
	{
		KeyHomes.SkipUnlessContainer();
		CancellationToken token = TestContext.Current.CancellationToken;
		await using LoginServer server = await SftpSessions.StartAsync();
		await using ISshSftpClient client = await SftpSessions.OpenAsync(server);
		string folder = $"{ALICE_HOME}/paths-{Guid.NewGuid():N}";
		await client.CreateDirectoryAsync(folder, new SshSftpAttributes(), token);
		await SftpSessions.WriteAsync(client, $"{folder}/file", "content");

		await client.CreateSymbolicLinkAsync($"{folder}/link", $"{folder}/file", token);
		Assert.Equal($"{folder}/file", await client.ReadLinkAsync($"{folder}/link", token));
		Assert.Equal(SshSftpFileType.SymbolicLink, (await client.GetAttributesAsync($"{folder}/link", followFinalLink: false, token)).Type);
		Assert.Equal(SshSftpFileType.Regular, (await client.GetAttributesAsync($"{folder}/link", followFinalLink: true, token)).Type);
		Assert.Equal($"{folder}/file", await client.GetRealPathAsync($"{folder}/link", token));

		await client.CreateHardLinkAsync($"{folder}/hard", $"{folder}/file", token);
		Assert.Equal("content", await SftpSessions.ReadAsync(client, $"{folder}/hard"));
		await client.SetAttributesAsync($"{folder}/file", new SshSftpAttributes { Permissions = 0x180 }, token);
		Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode($"{folder}/file"));
		await client.RenameAsync($"{folder}/hard", $"{folder}/renamed", cancellationToken: token);
		await client.CopyFileAsync($"{folder}/file", $"{folder}/copy", cancellationToken: token);
		Assert.Equal("content", await SftpSessions.ReadAsync(client, $"{folder}/copy"));
		Assert.True((await client.GetSpaceAsync(folder, token)).BytesOnDevice > 0);

		List<string> names = [];

		await foreach (SshSftpEntry entry in client.ReadDirectoryAsync(folder, token))
		{
			names.Add(entry.Name);
		}

		Assert.Equal(["copy", "file", "link", "renamed"], names.Where(static name => name is not ("." or "..")).Order(StringComparer.Ordinal));

		string temporary = await client.CreateTemporaryDirectoryAsync(token);
		Assert.StartsWith(ALICE_HOME + "/", temporary, StringComparison.Ordinal);
		await client.RemoveDirectoryAsync(temporary, token);

		foreach (string name in new[] { "copy", "file", "link", "renamed" })
		{
			await client.RemoveFileAsync($"{folder}/{name}", token);
		}

		await client.RemoveDirectoryAsync(folder, token);
		Assert.False(Directory.Exists(folder));
	}

	/// <summary>TC-ACCOUNTS-117: an open file is read, written in pieces larger than a message, described and changed.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-117")]
	public async Task SftpIdentity_HandleOperations_AreCarriedOut()
	{
		KeyHomes.SkipUnlessContainer();
		CancellationToken token = TestContext.Current.CancellationToken;
		await using LoginServer server = await SftpSessions.StartAsync();
		await using ISshSftpClient client = await SftpSessions.OpenAsync(server);
		string path = $"{ALICE_HOME}/handle-{Guid.NewGuid():N}";
		byte[] sent = new byte[1024 * 1024];
		System.Security.Cryptography.RandomNumberGenerator.Fill(sent);

		using (MemoryStream source = new(sent))
		{
			_ = await client.UploadAsync(source, path, cancellationToken: token);
		}

		using MemoryStream received = new();
		_ = await client.DownloadAsync(path, received, cancellationToken: token);
		Assert.Equal(sent, received.ToArray());

		await using (ISshSftpFile file = await client.OpenFileAsync(
			path,
			new SshSftpOpenRequest { Access = SshSftpAccessModes.Read | SshSftpAccessModes.Write, Disposition = SshSftpOpenDisposition.OpenExisting },
			token))
		{
			Assert.Equal((ulong)sent.Length, (await file.GetAttributesAsync(token)).Size);
			await file.SetAttributesAsync(new SshSftpAttributes { Size = 3 }, token);
			await file.LockAsync(0, 2, SshSftpLockModes.Write | SshSftpLockModes.Advisory, token);
			await file.UnlockAsync(0, 2, token);
		}

		Assert.Equal(3, new FileInfo(path).Length);
		File.Delete(path);
	}

	/// <summary>TC-ACCOUNTS-118: a server with accounts does not start with a file system of its own for SFTP.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-118")]
	public async Task SftpIdentity_WithAFileSystemProvider_DoesNotStart()
	{
		KeyHomes.SkipUnlessContainer();

		InvalidOperationException refused = await Assert.ThrowsAsync<InvalidOperationException>(() => SftpSessions.StartAsync(
			more: static builder => builder.ConfigureChannels(channels => channels.UseSftpLocalFileSystem("test", "/tmp"))));

		Assert.Contains("file system provider", refused.Message, StringComparison.Ordinal);
	}
}
