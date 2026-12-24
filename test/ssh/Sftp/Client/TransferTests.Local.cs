// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Sftp.Client.Tests.Doubles;

using static GoldBull.Ssh.Sftp.Client.Tests.Doubles.SftpPackets;

namespace GoldBull.Ssh.Sftp.Client.Tests;

// Specification: draft-ietf-secsh-filexfer-02 sections 6.3 to 6.5. What the local folder can hold that is no file, and
// what another program can change while a transfer runs. The server's requests mark the moments.
public sealed partial class TransferTests
{
	// Opening a named pipe waits for somebody to write to it, so one must not be opened.
	[Fact]
	[Trait("Case", "TC-SFTPSRV-037")]
	public async Task NamedPipeInAnUploadedFolder_DoesNotStopTheTransfer()
	{
		Assert.SkipUnless(OperatingSystem.IsLinux(), "The pipe is made with mkfifo.");
		await using FakeSftpServer server = new();
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		string source = _local.CreateSubdirectory("source").FullName;
		await File.WriteAllTextAsync(Path.Combine(source, "a.txt"), "a", Token);
		await ShellAsync("mkfifo pipe && ln -s pipe through", source);
		SshSftpTransferOptions options = new() { FollowLinks = true };

		await CompletesAsync(Task.Run(() => client.UploadDirectoryAsync(source, "/data", options, cancellationToken: Token).AsTask(), Token), source, "pipe");

		Assert.Equal("a", Text(server, "/data/a.txt"));
		Assert.Equal(string.Empty, Text(server, "/data/pipe"));
		Assert.Equal(string.Empty, Text(server, "/data/through"));
	}

	[Theory]
	[InlineData("a")]
	[InlineData("a" + PART)]
	[Trait("Case", "TC-SFTPSRV-037")]
	public async Task NamedPipeWhereADownloadGoes_IsReplaced(string name)
	{
		Assert.SkipUnless(OperatingSystem.IsLinux(), "The pipe is made with mkfifo.");
		await using FakeSftpServer server = Tree(("a", "whole"));
		server.Extensions.Add(("check-file", []));
		server.Version = 6;
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		string target = Target;
		await ShellAsync($"mkfifo '{name}'", target);
		SshSftpTransferOptions options = new() { Resume = true };

		await CompletesAsync(Task.Run(() => client.DownloadDirectoryAsync("/data", target, options, cancellationToken: Token).AsTask(), Token), target, name);

		Assert.Equal("whole", await File.ReadAllTextAsync(Path.Combine(target, "a"), Token));
	}

	// A link that takes the place of a partial file between the checks must not be written through.
	[Fact]
	[Trait("Case", "TC-SFTPSRV-039")]
	public async Task PartialFileThatBecomesALink_IsNotWrittenThrough()
	{
		await using FakeSftpServer server = Tree(("a", "from the server"));
		server.Extensions.Add(("check-file", []));
		server.Version = 6;
		string target = Target;
		string outside = Path.Combine(Outside, "kept");
		string partial = Path.Combine(target, "a" + PART);
		await File.WriteAllTextAsync(outside, "kept", Token);
		await File.WriteAllTextAsync(Path.Combine(target, "a"), "another content", Token);
		await File.WriteAllTextAsync(partial, "f", Token);
		server.Override = request =>
		{
			if (request.Type == EXTENDED && File.Exists(partial) && new FileInfo(partial).LinkTarget is null)
			{
				File.Delete(partial);
				Link(partial, outside, folder: false);
			}

			return null;
		};

		_ = await RefusedDownloadAsync(server, target, new SshSftpTransferOptions { Resume = true });

		Assert.Equal("kept", await File.ReadAllTextAsync(outside, Token));
	}

	// The second file is changed once the first is done, after the folder was listed.
	[Fact]
	[Trait("Case", "TC-SFTPSRV-039")]
	public async Task LocalFileThatBecomesALink_IsNotUploadedThrough()
	{
		await using FakeSftpServer server = new();
		string source = _local.CreateSubdirectory("source").FullName;
		string secret = Path.Combine(Outside, "secret");
		await File.WriteAllTextAsync(secret, "secret", Token);
		await File.WriteAllTextAsync(Path.Combine(source, "a"), "a", Token);
		await File.WriteAllTextAsync(Path.Combine(source, "b"), "b", Token);
		string? other = null;
		bool swapped = false;
		server.Override = request =>
		{
			if (request.Type == OPEN)
			{
				other ??= Path.Combine(source, request.Read().ReadText() == "/data/a" + PART ? "b" : "a");
			}
			else if (request.Type == CLOSE && !swapped)
			{
				swapped = true;
				File.Delete(other!);
				Link(other!, secret, folder: false);
			}

			return null;
		};
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		SshSftpTransferOptions options = new() { MaximumParallelFiles = 1 };

		// The walk of the folder runs beside the uploads: the link fails the transfer where the walk listed the file before
		// the swap, and is left out where it lists it after.
		Exception? failure = await Record.ExceptionAsync(
			async () => await client.UploadDirectoryAsync(source, "/data", options, cancellationToken: Token));

		Assert.True(failure is null or SshSftpTransferException, failure?.ToString());
		Assert.True(swapped);

		Assert.DoesNotContain(server.Files.Values, file => file.ToArray().AsSpan().SequenceEqual("secret"u8));
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-039")]
	public async Task LocalFolderThatBecomesALink_IsNotUploadedThrough()
	{
		await using FakeSftpServer server = new();
		string source = _local.CreateSubdirectory("source").FullName;
		string folder = Directory.CreateDirectory(Path.Combine(source, "sub")).FullName;
		string outside = Outside;
		await File.WriteAllTextAsync(Path.Combine(outside, "secret"), "secret", Token);
		server.Override = request =>
		{
			if (request.Type == MKDIR && request.Read().ReadText() == "/data/sub")
			{
				Directory.Delete(folder);
				Link(folder, outside, folder: true);
			}

			return null;
		};
		await using ISshSftpClient client = await server.OpenClientAsync(Token);

		await Assert.ThrowsAsync<SshSftpTransferException>(
			async () => await client.UploadDirectoryAsync(source, "/data", cancellationToken: Token));

		Assert.Empty(server.Files);
	}

	// Frees a transfer that waits on a pipe, so that a failing test ends.
	private async Task CompletesAsync(Task transfer, string folder, string pipe)
	{
		try
		{
			await transfer.WaitAsync(TimeSpan.FromSeconds(10), Token);
		}
		finally
		{
			if (!transfer.IsCompleted)
			{
				await ShellAsync($": > '{pipe}'", folder);
			}
		}
	}
}
