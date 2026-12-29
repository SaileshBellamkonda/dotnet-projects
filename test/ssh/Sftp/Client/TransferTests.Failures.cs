// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.Ssh.Sftp.Client.Tests.Doubles;

using static GoldBull.Ssh.Sftp.Client.Tests.Doubles.SftpPackets;

namespace GoldBull.Ssh.Sftp.Client.Tests;

// Specification: draft-ietf-secsh-filexfer-02 sections 6.3, 6.4 and 6.5. What a transfer says when the server does not
// confirm, replace or stop.
public sealed partial class TransferTests
{
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-SFTPSRV-034")]
	public async Task UploadWhoseCloseIsNotAnswered_Fails(bool sessionEnds)
	{
		ManualTimeProvider clock = new();
		await using FakeSftpServer server = new();
		server.Override = request => request.Type == CLOSE ? [] : null;
		SshSftpClientFactory factory = new(new SshSftpClientOptions { Enabled = true }, clock);
		server.Start();
		await using ISshSftpClient client = await factory.OpenAsync(server.Connection, Token);
		using MemoryStream source = new(Content(100));

		Task<long> upload = client.UploadAsync(source, "/a", cancellationToken: Token).AsTask();
		_ = await server.NextAsync(CLOSE, Token);

		if (sessionEnds)
		{
			await server.Connection.Peer.CompleteWritesAsync(Token);
		}
		else
		{
			// The wait for the reply begins after the request is on its way, so the clock moves until it has run out.
			while (!upload.IsCompleted)
			{
				clock.Advance(TimeSpan.FromSeconds(30));
				await Task.Delay(TimeSpan.FromMilliseconds(10), Token);
			}
		}

		SshSftpTransferException failure = await Assert.ThrowsAsync<SshSftpTransferException>(() => upload.WaitAsync(Token));
		Assert.Equal("/a", failure.RemotePath);
		Assert.Equal(100, failure.ConfirmedLength);
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-016")]
	public async Task WrittenFileWhoseCloseIsNotAnswered_FailsAtDisposal()
	{
		ManualTimeProvider clock = new();
		await using FakeSftpServer server = new();
		server.Override = request => request.Type == CLOSE ? [] : null;
		SshSftpClientFactory factory = new(new SshSftpClientOptions { Enabled = true }, clock);
		server.Start();
		await using ISshSftpClient client = await factory.OpenAsync(server.Connection, Token);
		ISshSftpFile file = await client.OpenFileAsync(
			"/a",
			new SshSftpOpenRequest { Access = SshSftpAccessModes.Write, Disposition = SshSftpOpenDisposition.CreateOrTruncate },
			Token);
		await file.WriteAsync(0, Content(10), Token);

		Task closing = file.DisposeAsync().AsTask();
		_ = await server.NextAsync(CLOSE, Token);
		clock.Advance(TimeSpan.FromSeconds(30));

		await Assert.ThrowsAsync<SshSftpException>(() => closing.WaitAsync(Token));
	}

	[Theory]
	[InlineData(3)]
	[InlineData(6)]
	[Trait("Case", "TC-SFTPSRV-034")]
	public async Task ReplacementThatFails_SaysWhereTheNewContentIs(int version)
	{
		await using FakeSftpServer server = new() { Version = version };
		server.Folders["/data"] = [];
		server.Files["/data/a.txt"] = new MemoryStream("old"u8.ToArray());
		server.Override = request => request.Type == RENAME ? [Status(request.Id, FAILURE)] : null;
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		string source = _local.CreateSubdirectory("source").FullName;
		await File.WriteAllTextAsync(Path.Combine(source, "a.txt"), "new", Token);

		SshSftpTransferException failure = await Assert.ThrowsAsync<SshSftpTransferException>(
			async () => await client.UploadDirectoryAsync(source, "/data", cancellationToken: Token));

		Assert.Equal("/data/a.txt", failure.RemotePath);
		Assert.Contains("/data/a.txt" + PART, failure.Message, StringComparison.Ordinal);
		Assert.Equal("new", Text(server, "/data/a.txt" + PART));
	}

	// Versions 3 and 4 remove the old file first: a cancellation does not come between that and the rename.
	[Fact]
	[Trait("Case", "TC-SFTPSRV-040")]
	public async Task CancellationDuringAReplacement_StillGivesTheFileItsName()
	{
		await using FakeSftpServer server = new();
		server.Folders["/data"] = [];
		server.Files["/data/a.txt"] = new MemoryStream("old"u8.ToArray());
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Token);
		server.Override = request =>
		{
			if (request.Type == REMOVE)
			{
				cancel.Cancel();
			}

			return null;
		};
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		string source = _local.CreateSubdirectory("source").FullName;
		await File.WriteAllTextAsync(Path.Combine(source, "a.txt"), "new", Token);

		await Assert.ThrowsAnyAsync<OperationCanceledException>(
			async () => await client.UploadDirectoryAsync(source, "/data", cancellationToken: cancel.Token));

		_ = await server.NextAsync(REMOVE, Token);
		_ = await server.NextAsync(RENAME, Token);

		// Answered after the rename, which was sent before it.
		_ = await client.GetRealPathAsync("/data", Token);
		Assert.Equal("new", Encoding.UTF8.GetString(server.Files["/data/a.txt"].ToArray()));
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-SFTPSRV-034")]
	public async Task DownloadLongerThanTheLimit_Fails(bool sizeKnown)
	{
		await using FakeSftpServer server = new();
		server.Files["/a"] = new MemoryStream(Content(3 * CHUNK));
		server.Override = request => !sizeKnown && request.Type == FSTAT ? [Status(request.Id, OP_UNSUPPORTED)] : null;
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		using MemoryStream target = new();
		SshSftpTransferOptions options = new() { MaximumDownloadSize = (2 * CHUNK) + 1 };

		SshSftpTransferException failure = await Assert.ThrowsAsync<SshSftpTransferException>(
			async () => await client.DownloadAsync("/a", target, options, cancellationToken: Token));

		Assert.Equal("/a", failure.RemotePath);
		Assert.InRange(target.Length, 0, (2 * CHUNK) + 1);

		if (sizeKnown)
		{
			Assert.Empty(server.Received(READ));
		}
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-SFTPSRV-034")]
	public async Task DownloadOfExactlyTheLimit_Succeeds(bool sizeKnown)
	{
		await using FakeSftpServer server = new();
		server.Files["/a"] = new MemoryStream(Content(3 * CHUNK));
		server.Override = request => !sizeKnown && request.Type == FSTAT ? [Status(request.Id, OP_UNSUPPORTED)] : null;
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		using MemoryStream target = new();

		long length = await client.DownloadAsync("/a", target, new SshSftpTransferOptions { MaximumDownloadSize = 3 * CHUNK }, cancellationToken: Token);

		Assert.Equal(3 * CHUNK, length);
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-034")]
	public async Task FolderDownloadWithAFileOverTheLimit_Fails()
	{
		await using FakeSftpServer server = Tree(("a", "small"), ("b", "much too long"));
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		SshSftpTransferOptions options = new() { MaximumDownloadSize = 5 };

		SshSftpTransferException failure = await Assert.ThrowsAsync<SshSftpTransferException>(
			async () => await client.DownloadDirectoryAsync("/data", Target, options, cancellationToken: Token));

		Assert.Equal("/data/b", failure.RemotePath);
		Assert.False(File.Exists(Path.Combine(Target, "b")));
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-034")]
	public async Task NegativeLimit_IsAWrongArgument()
	{
		await using FakeSftpServer server = new();
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		using MemoryStream target = new();
		SshSftpTransferOptions options = new() { MaximumDownloadSize = -1 };

		await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () => await client.DownloadAsync("/a", target, options, cancellationToken: Token));
		await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () => await client.DownloadDirectoryAsync("/a", Target, options, cancellationToken: Token));

		Assert.Empty(server.Received(OPEN));
	}

	// 128 of these are 128 characters and 256 bytes.
	[Fact]
	[Trait("Case", "TC-SFTPSRV-038")]
	public async Task NameWithMoreBytesThanTheFileSystemTakes_RefusesTheFolder()
	{
		Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows counts characters.");
		await using FakeSftpServer server = Tree((new string('\u00e9', 128), "x"));

		_ = await RefusedDownloadAsync(server, Target);

		Assert.Empty(server.Received(OPEN));
	}
}
