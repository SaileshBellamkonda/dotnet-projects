// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.Ssh.Sftp.Client.Tests.Doubles;

using static GoldBull.Ssh.Sftp.Client.Tests.Doubles.SftpPackets;

namespace GoldBull.Ssh.Sftp.Client.Tests;

// Specification: draft-ietf-secsh-filexfer-extensions-00 section 3. What is there is compared before anything is put
// after it.
public sealed partial class ResumeTests
{
	private const string PART = ".sftp-part";

	/// <summary>A destination that can only be written, as a pipe can.</summary>
	private sealed class Forward : MemoryStream
	{
		public override bool CanSeek => false;
	}

	private static FakeSftpServer Checking(int version = 6)
	{
		FakeSftpServer server = new() { Version = version };
		server.Extensions.Add(("check-file", []));

		return server;
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-029")]
	public async Task UnchangedPrefix_IsKeptAfterItWasCompared()
	{
		await using FakeSftpServer server = Checking();
		server.Files["/a"] = new MemoryStream(_content);
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		using MemoryStream target = Target(PARTIAL);

		await client.DownloadAsync("/a", target, Resume, cancellationToken: Token);

		Assert.Single(server.ReceivedExtension("check-file-handle"));
		Assert.Equal((ulong)PARTIAL, FirstOffset(server, READ));
		Assert.Equal(_content, target.ToArray());
	}

	[Theory]
	[InlineData(false, PARTIAL)]
	[InlineData(true, 0)]
	[Trait("Case", "TC-SFTPSRV-031")]
	public async Task UploadOntoAPrefix_ContinuesOnlyWhenItIsTheSame(bool changed, int start)
	{
		await using FakeSftpServer server = Checking();
		MemoryStream there = Target(PARTIAL);

		if (changed)
		{
			there.GetBuffer().AsSpan(0, PARTIAL).Clear();
		}

		server.Files["/a"] = there;
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		using MemoryStream source = new(_content);

		long length = await client.UploadAsync(source, "/a", Resume, cancellationToken: Token);

		Assert.Equal(LENGTH, length);
		Assert.Single(server.ReceivedExtension("check-file-name"));
		Assert.Equal((ulong)start, FirstOffset(server, WRITE));
		Assert.Equal(_content, server.Files["/a"].ToArray());
	}

	// A check that cannot be made is no leave to put data after what is there.
	[Theory]
	[InlineData("refused")]
	[InlineData("another algorithm")]
	[InlineData("hash cut short")]
	[Trait("Case", "TC-SFTPSRV-031")]
	public async Task CheckThatCannotBeMade_StartsAgainAtZero(string answer)
	{
		await using FakeSftpServer server = Checking();
		server.Files["/a"] = new MemoryStream(_content);
		byte[] hash = SHA256.HashData(_content.AsSpan(0, PARTIAL));
		server.Override = request => request.Type == EXTENDED
			? [answer switch
			{
				"refused" => Status(request.Id, FAILURE),
				"another algorithm" => ExtendedReply(request.Id, new PeerDataWriter().WriteString("md5").WriteRaw(hash).ToArray()),
				_ => ExtendedReply(request.Id, new PeerDataWriter().WriteString("sha256").WriteRaw(hash.AsSpan(0, 31)).ToArray()),
			}]
			: null;
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		using MemoryStream target = Target(PARTIAL);

		await client.DownloadAsync("/a", target, Resume, cancellationToken: Token);

		Assert.Equal(0UL, FirstOffset(server, READ));
		Assert.Equal(_content, target.ToArray());
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-031")]
	public async Task CheckReplyThatIsNotWellFormed_FailsTheTransfer()
	{
		await using FakeSftpServer server = Checking();
		server.Files["/a"] = new MemoryStream(_content);
		server.Override = request => request.Type == EXTENDED ? [ExtendedReply(request.Id, [0, 0, 0])] : null;
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		using MemoryStream target = Target(PARTIAL);

		SshSftpTransferException failure = await Assert.ThrowsAsync<SshSftpTransferException>(
			async () => await client.DownloadAsync("/a", target, Resume, cancellationToken: Token));

		Assert.Equal(SshSftpStatusCode.BadMessage, Assert.IsType<SshSftpException>(failure.InnerException).Status);
		Assert.Equal(PARTIAL, target.Length);
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-031")]
	public async Task CheckRequest_NamesTheRangeThatIsThere()
	{
		await using FakeSftpServer server = Checking();
		server.Files["/a"] = new MemoryStream(_content);
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		using MemoryStream target = Target(PARTIAL);

		await client.DownloadAsync("/a", target, Resume, cancellationToken: Token);

		PeerDataReader body = Assert.Single(server.ReceivedExtension("check-file-handle")).Read();
		_ = body.ReadText();
		_ = body.ReadString();
		Assert.Equal("sha256,sha384,sha512", body.ReadText());
		Assert.Equal(0UL, body.ReadUInt64());
		Assert.Equal((ulong)PARTIAL, body.ReadUInt64());
		Assert.Equal(0U, body.ReadUInt32());
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-SFTPSRV-029")]
	public async Task NothingThereYet_IsNotCompared(bool upload)
	{
		await using FakeSftpServer server = Checking();
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		using MemoryStream local = new();

		if (upload)
		{
			local.Write(_content);
			local.Position = 0;
			await client.UploadAsync(local, "/a", Resume, cancellationToken: Token);
		}
		else
		{
			server.Files["/a"] = new MemoryStream(_content);
			await client.DownloadAsync("/a", local, Resume, cancellationToken: Token);
		}

		Assert.Empty(server.Received(EXTENDED));
		Assert.Equal(_content, server.Files["/a"].ToArray());
		Assert.Equal(_content, local.ToArray());
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-032")]
	public async Task LongerLocalFile_FailsAndStaysAsItWas()
	{
		await using FakeSftpServer server = new();
		server.Files["/a"] = Target(PARTIAL);
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		using MemoryStream target = Target(PARTIAL + 1);

		await Assert.ThrowsAsync<SshSftpTransferException>(async () => await client.DownloadAsync("/a", target, Resume, cancellationToken: Token));

		Assert.Equal(PARTIAL + 1, target.Length);
		Assert.Empty(server.Received(READ));
	}

	// Without the size nothing says that what is there is the start of the file.
	[Fact]
	[Trait("Case", "TC-SFTPSRV-029")]
	public async Task UnknownSize_StartsAgainAtZero()
	{
		await using FakeSftpServer server = new();
		server.Files["/a"] = new MemoryStream(_content);
		server.Override = request => request.Type == FSTAT ? [Status(request.Id, OP_UNSUPPORTED)] : null;
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		using MemoryStream target = new();
		target.Write(new byte[PARTIAL]);

		await client.DownloadAsync("/a", target, Resume, cancellationToken: Token);

		Assert.Equal(_content, target.ToArray());
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-030")]
	public async Task SourceThatStartsFurtherIn_IsTheFileFromThere()
	{
		await using FakeSftpServer server = new();
		server.Files["/a"] = Target(PARTIAL);
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		using MemoryStream source = new([1, 2, 3, .. _content]) { Position = 3 };

		long length = await client.UploadAsync(source, "/a", Resume, cancellationToken: Token);

		Assert.Equal(LENGTH, length);
		Assert.Equal(_content, server.Files["/a"].ToArray());
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-SFTPSRV-029")]
	public async Task StreamThatCannotSeek_CannotResume(bool upload)
	{
		await using FakeSftpServer server = new();
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		using Forward stream = new();

		await Assert.ThrowsAsync<ArgumentException>(async () => _ = upload
			? await client.UploadAsync(stream, "/a", Resume, cancellationToken: Token)
			: await client.DownloadAsync("/a", stream, Resume, cancellationToken: Token));

		Assert.Empty(server.Received(OPEN));
	}

	// A folder: what a transfer left behind is continued, and a whole file is left alone only when it was compared.
	[Theory]
	[InlineData("part", true, PARTIAL)]
	[InlineData("part", false, PARTIAL)]
	[InlineData("changed part", true, 0)]
	[InlineData("whole", true, -1)]
	[InlineData("whole", false, 0)]
	[InlineData("changed whole", true, 0)]
	[InlineData("short whole", true, 0)]
	[Trait("Case", "TC-SFTPSRV-031")]
	public async Task ResumedFolderDownload_ContinuesPartsAndKeepsComparedFiles(string there, bool checks, int start)
	{
		ArgumentNullException.ThrowIfNull(there);
		await using FakeSftpServer server = checks ? Checking() : new FakeSftpServer();
		server.Folders["/data"] = ["a"];
		server.Files["/data/a"] = new MemoryStream(_content);
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		DirectoryInfo local = Directory.CreateTempSubdirectory("sftp-");

		try
		{
			string file = Path.Combine(local.FullName, "a");
			byte[] held = there.StartsWith("changed", StringComparison.Ordinal) ? new byte[LENGTH] : _content;
			// A short whole file is a start of the file of the server, and still not the file.
			await File.WriteAllBytesAsync(
				there.EndsWith("part", StringComparison.Ordinal) ? file + PART : file,
				there.EndsWith("part", StringComparison.Ordinal) || there == "short whole" ? held[..PARTIAL] : held,
				Token);

			await client.DownloadDirectoryAsync("/data", local.FullName, Resume, cancellationToken: Token);

			Assert.Equal(_content, await File.ReadAllBytesAsync(file, Token));
			Assert.False(File.Exists(file + PART));

			// What is there can be read for a comparison before the copy, so only a copy from the start reads no further in.
			if (start < 0)
			{
				Assert.Empty(server.Received(READ));
			}
			else if (start == 0)
			{
				Assert.Equal(0UL, FirstOffset(server, READ));
				Assert.DoesNotContain((ulong)PARTIAL, Offsets(server, READ));
			}
			else
			{
				Assert.Contains((ulong)start, Offsets(server, READ));
			}
		}
		finally
		{
			local.Delete(recursive: true);
		}
	}

	[Theory]
	[InlineData("part", true, PARTIAL)]
	[InlineData("changed part", true, 0)]
	[InlineData("whole", true, -1)]
	[InlineData("whole", false, 0)]
	[InlineData("changed whole", true, 0)]
	[Trait("Case", "TC-SFTPSRV-031")]
	public async Task ResumedFolderUpload_ContinuesPartsAndKeepsComparedFiles(string there, bool checks, int start)
	{
		ArgumentNullException.ThrowIfNull(there);
		await using FakeSftpServer server = checks ? Checking() : new FakeSftpServer();
		server.Folders["/data"] = [];
		byte[] held = there.StartsWith("changed", StringComparison.Ordinal) ? new byte[LENGTH] : _content;

		if (there.EndsWith("part", StringComparison.Ordinal))
		{
			MemoryStream part = new();
			part.Write(held.AsSpan(0, PARTIAL));
			server.Files["/data/a" + PART] = part;
		}
		else
		{
			MemoryStream whole = new();
			whole.Write(held);
			server.Files["/data/a"] = whole;
		}

		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		DirectoryInfo local = Directory.CreateTempSubdirectory("sftp-");

		try
		{
			await File.WriteAllBytesAsync(Path.Combine(local.FullName, "a"), _content, Token);

			await client.UploadDirectoryAsync(local.FullName, "/data", Resume, cancellationToken: Token);

			Assert.Equal(_content, server.Files["/data/a"].ToArray());
			Assert.False(server.Files.ContainsKey("/data/a" + PART));

			if (start < 0)
			{
				Assert.Empty(server.Received(WRITE));
			}
			else
			{
				Assert.Equal((ulong)start, FirstOffset(server, WRITE));
			}
		}
		finally
		{
			local.Delete(recursive: true);
		}
	}
}
