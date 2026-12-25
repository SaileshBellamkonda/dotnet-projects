// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Sftp.Client.Tests.Doubles;

using static GoldBull.Ssh.Sftp.Client.Tests.Doubles.SftpPackets;

namespace GoldBull.Ssh.Sftp.Client.Tests;

/// <summary>
/// Whole files and folders: pipelining, short and failed replies, hostile names and cancellation.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class TransferTests : IDisposable
{
	private const int CHUNK = 32768;

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly DirectoryInfo _local = Directory.CreateTempSubdirectory("sftp-");

	public TransferTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	private static TimeSpan Pause => TimeSpan.FromMilliseconds(100);

	public void Dispose()
	{
		_local.Delete(recursive: true);
		_timeout.Dispose();
	}

	private static byte[] Content(int length) => [.. Enumerable.Range(0, length).Select(index => (byte)(index % 251))];

	[Fact]
	[Trait("Case", "TC-SFTPSRV-033")]
	public async Task Upload_KeepsAtMost64RequestsOf32768BytesOutstanding()
	{
		await using FakeSftpServer server = new();
		server.Override = request => request.Type == WRITE ? [] : null;
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		using MemoryStream source = new(Content(10 * 1024 * 1024));

		Task<long> upload = client.UploadAsync(source, "/a", cancellationToken: Token).AsTask();
		List<FakeRequest> outstanding = [];
		long written = 0;
		int most = 0;

		while (written < source.Length)
		{
			// Without a reply the client sends what it keeps outstanding and then waits.
			for (FakeRequest? request = await server.NextAsync(WRITE, Token); request is not null; request = await server.NextWithinAsync(WRITE, Pause, Token))
			{
				PeerDataReader body = request.Read();
				_ = body.ReadString();
				_ = body.ReadUInt64();
				int length = body.ReadString().Length;
				Assert.InRange(length, 1, CHUNK);
				written += length;
				outstanding.Add(request);
			}

			most = Math.Max(most, outstanding.Count);

			foreach (FakeRequest request in outstanding)
			{
				await server.SendAsync(Status(request.Id, OK), Token);
			}

			outstanding.Clear();
		}

		Assert.Equal(source.Length, await upload);
		Assert.InRange(most, 2, 64);
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-034")]
	public async Task FailedWrite_ReportsTheLengthConfirmedBeforeIt()
	{
		await using FakeSftpServer server = new();
		server.Override = request =>
		{
			if (request.Type != WRITE)
			{
				return null;
			}

			PeerDataReader body = request.Read();
			_ = body.ReadString();

			return body.ReadUInt64() == 3 * CHUNK ? [Status(request.Id, FAILURE)] : null;
		};
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		using MemoryStream source = new(Content(8 * CHUNK));

		SshSftpTransferException failure = await Assert.ThrowsAsync<SshSftpTransferException>(
			async () => await client.UploadAsync(source, "/a", cancellationToken: Token));

		Assert.Equal("/a", failure.RemotePath);
		Assert.Equal(3 * CHUNK, failure.ConfirmedLength);
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-035")]
	public async Task ShortReads_AreAskedForAgain()
	{
		byte[] content = Content(100_000);
		await using FakeSftpServer server = new() { MaximumReadLength = 1000 };
		server.Files["/a"] = new MemoryStream(content);
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		using MemoryStream target = new();

		long length = await client.DownloadAsync("/a", target, cancellationToken: Token);

		Assert.Equal(content.Length, length);
		Assert.Equal(content, target.ToArray());
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-036")]
	public async Task EmptyReplies_FailTheTransfer()
	{
		await using FakeSftpServer server = new();
		server.Files["/a"] = new MemoryStream(Content(100));
		server.Override = request => request.Type == READ ? [Data(request.Id, [])] : null;
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		using MemoryStream target = new();

		await Assert.ThrowsAsync<SshSftpTransferException>(
			async () => await client.DownloadAsync("/a", target, cancellationToken: Token));

		// The first read and two more for the same place.
		Assert.Equal(3, server.Received(READ).Count());
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-037")]
	public async Task RecursiveDownload_CopiesTheTree()
	{
		await using FakeSftpServer server = new();
		server.Folders["/data"] = ["sub", "a.txt"];
		server.Folders["/data/sub"] = ["b.txt"];
		server.Files["/data/a.txt"] = new MemoryStream("a"u8.ToArray());
		server.Files["/data/sub/b.txt"] = new MemoryStream("b"u8.ToArray());
		await using ISshSftpClient client = await server.OpenClientAsync(Token);

		await client.DownloadDirectoryAsync("/data", _local.FullName, cancellationToken: Token);

		Assert.Equal("a", await File.ReadAllTextAsync(Path.Combine(_local.FullName, "a.txt"), Token));
		Assert.Equal("b", await File.ReadAllTextAsync(Path.Combine(_local.FullName, "sub", "b.txt"), Token));
	}

	[Theory]
	[Trait("Case", "TC-SFTPSRV-038")]
	[InlineData("/etc/x", true)]
	[InlineData("a/b", true)]
	[InlineData("a\\b", true)]
	[InlineData("C:x", true)]
	[InlineData("..", false)]
	[InlineData(".", false)]
	public async Task HostileName_WritesNothingOutsideTheTarget(string name, bool refused)
	{
		await using FakeSftpServer server = new();
		server.Folders["/data"] = [name];
		server.Files[$"/data/{name}"] = new MemoryStream("x"u8.ToArray());
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		string target = _local.CreateSubdirectory("target").FullName;

		Exception? failure = await Record.ExceptionAsync(
			async () => await client.DownloadDirectoryAsync("/data", target, cancellationToken: Token));

		if (refused)
		{
			Assert.IsType<SshSftpTransferException>(failure);
		}
		else
		{
			Assert.Null(failure);
		}

		Assert.Empty(Directory.EnumerateFileSystemEntries(target));
		Assert.Equal(target, Assert.Single(Directory.EnumerateFileSystemEntries(_local.FullName)));
		Assert.Empty(server.Received(OPEN));
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-039")]
	public async Task LinkToTheParent_IsSkipped()
	{
		await using FakeSftpServer server = new();
		server.Folders["/data"] = ["up", "a.txt"];
		server.Links.Add("/data/up");
		server.Files["/data/a.txt"] = new MemoryStream("a"u8.ToArray());
		await using ISshSftpClient client = await server.OpenClientAsync(Token);

		await client.DownloadDirectoryAsync("/data", _local.FullName, cancellationToken: Token);

		Assert.Equal([Path.Combine(_local.FullName, "a.txt")], Directory.EnumerateFileSystemEntries(_local.FullName));
		Assert.Single(server.Received(OPENDIR));
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-040")]
	public async Task CancelledUpload_SendsNoMoreWritesAndClosesTheHandle()
	{
		await using FakeSftpServer server = new();
		server.Override = request => request.Type == WRITE ? [] : null;
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Token);
		using MemoryStream source = new(Content(10 * 1024 * 1024));

		Task<long> upload = client.UploadAsync(source, "/a", cancellationToken: cancel.Token).AsTask();
		_ = await server.NextAsync(WRITE, Token);

		while (await server.NextWithinAsync(WRITE, Pause, Token) is not null)
		{
		}

		int sent = server.Received(WRITE).Count();
		await cancel.CancelAsync();

		await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await upload);
		_ = await server.NextAsync(CLOSE, Token);
		Assert.Null(await server.NextWithinAsync(WRITE, Pause, Token));
		Assert.Equal(sent, server.Received(WRITE).Count());
		Assert.Equal(CLOSE, server.Requests.Last().Type);
	}
}
