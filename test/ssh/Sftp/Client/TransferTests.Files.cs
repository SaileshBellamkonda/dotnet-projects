// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Sftp.Client.Tests.Doubles;

using static GoldBull.Ssh.Sftp.Client.Tests.Doubles.SftpPackets;

namespace GoldBull.Ssh.Sftp.Client.Tests;

// Specification: draft-ietf-secsh-filexfer-02 sections 6.3 and 6.4. One file: what a failure reports, what is told about
// the progress and what a cancellation leaves.
public sealed partial class TransferTests
{
	/// <summary>Keeps what a transfer told, on the thread that told it.</summary>
	private sealed class Told : IProgress<SshSftpProgress>
	{
		public List<SshSftpProgress> Values { get; } = [];

		public void Report(SshSftpProgress value)
		{
			lock (Values)
			{
				Values.Add(value);
			}
		}
	}

	private static ulong OffsetOf(FakeRequest request)
	{
		PeerDataReader body = request.Read();
		_ = body.ReadString();

		return body.ReadUInt64();
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-034")]
	public async Task FailedRead_ReportsTheLengthWrittenBeforeIt()
	{
		await using FakeSftpServer server = new();
		server.Files["/a"] = new MemoryStream(Content(8 * CHUNK));
		server.Override = request => request.Type == READ && OffsetOf(request) == 3 * CHUNK ? [Status(request.Id, FAILURE)] : null;
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		using MemoryStream target = new();

		SshSftpTransferException failure = await Assert.ThrowsAsync<SshSftpTransferException>(
			async () => await client.DownloadAsync("/a", target, cancellationToken: Token));

		Assert.Equal("/a", failure.RemotePath);
		Assert.Equal(3 * CHUNK, failure.ConfirmedLength);
		Assert.Equal(3 * CHUNK, target.Length);
		Assert.Equal(SshSftpStatusCode.Failure, Assert.IsType<SshSftpException>(failure.InnerException).Status);
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-035")]
	public async Task EndBeforeTheSizeTheServerGave_IsNotACompleteFile()
	{
		await using FakeSftpServer server = new();
		server.Files["/a"] = new MemoryStream(Content(100));
		server.Override = request => request.Type == READ
			? [OffsetOf(request) == 0 ? Data(request.Id, Content(10)) : Status(request.Id, EOF)]
			: null;
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		using MemoryStream target = new();

		SshSftpTransferException failure = await Assert.ThrowsAsync<SshSftpTransferException>(
			async () => await client.DownloadAsync("/a", target, cancellationToken: Token));

		Assert.Equal(10, failure.ConfirmedLength);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData((3 * CHUNK) + 5)]
	[Trait("Case", "TC-SFTPSRV-033")]
	public async Task Progress_GoesFromStartToTheWholeLength(int length)
	{
		await using FakeSftpServer server = new();
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		using MemoryStream source = new(Content(length));
		using MemoryStream target = new();
		Told up = new();
		Told down = new();

		Assert.Equal(length, await client.UploadAsync(source, "/a", progress: up, cancellationToken: Token));
		Assert.Equal(length, await client.DownloadAsync("/a", target, progress: down, cancellationToken: Token));

		Assert.Equal(source.ToArray(), target.ToArray());

		foreach (Told told in (Told[])[up, down])
		{
			Assert.Equal(new SshSftpProgress("/a", length, length), told.Values[^1]);
			Assert.Equal(told.Values.Select(value => value.TransferredBytes).Order(), told.Values.Select(value => value.TransferredBytes));
		}
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-035")]
	public async Task SmallFile_IsNotAskedForFarBeyondItsEnd()
	{
		await using FakeSftpServer server = new();
		server.Files["/a"] = new MemoryStream(Content(100));
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		using MemoryStream target = new();

		await client.DownloadAsync("/a", target, cancellationToken: Token);

		// The piece, the rest of it, which there is none of, and nothing more.
		Assert.InRange(server.Received(READ).Count(), 1, 2);
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-040")]
	public async Task CancelledDownload_SendsNoMoreReadsAndClosesTheHandle()
	{
		await using FakeSftpServer server = new();
		server.Files["/a"] = new MemoryStream(Content(10 * 1024 * 1024));
		server.Override = request => request.Type == READ ? [] : null;
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Token);
		using MemoryStream target = new();

		Task<long> download = client.DownloadAsync("/a", target, cancellationToken: cancel.Token).AsTask();
		_ = await server.NextAsync(READ, Token);

		while (await server.NextWithinAsync(READ, Pause, Token) is not null)
		{
		}

		int sent = server.Received(READ).Count();
		await cancel.CancelAsync();

		await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await download);
		_ = await server.NextAsync(CLOSE, Token);
		Assert.InRange(sent, 2, 64);
		Assert.Equal(sent, server.Received(READ).Count());
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-034")]
	public async Task MissingFile_FailsWithTheStatusOfTheServer()
	{
		await using FakeSftpServer server = new();
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		using MemoryStream target = new();

		SshSftpTransferException failure = await Assert.ThrowsAsync<SshSftpTransferException>(
			async () => await client.DownloadAsync("/none", target, cancellationToken: Token));

		Assert.Equal("/none", failure.RemotePath);
		Assert.Equal(SshSftpStatusCode.NoSuchFile, Assert.IsType<SshSftpException>(failure.InnerException).Status);
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-034")]
	public async Task CloseTheServerRefuses_FailsAnUpload()
	{
		await using FakeSftpServer server = new();
		server.Override = request => request.Type == CLOSE ? [Status(request.Id, FAILURE)] : null;
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		using MemoryStream source = new(Content(100));

		SshSftpTransferException failure = await Assert.ThrowsAsync<SshSftpTransferException>(
			async () => await client.UploadAsync(source, "/a", cancellationToken: Token));

		Assert.Equal("/a", failure.RemotePath);
	}
}
