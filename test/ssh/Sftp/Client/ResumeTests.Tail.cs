// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Sftp.Client.Tests.Doubles;

using static GoldBull.Ssh.Sftp.Client.Tests.Doubles.SftpPackets;

namespace GoldBull.Ssh.Sftp.Client.Tests;

// Specification: draft-ietf-secsh-filexfer-02 sections 6.3 and 6.4. Without check-file the end of what is there is
// compared, so that a source that was rewritten is not continued.
public sealed partial class ResumeTests
{
	private const int COMPARED = 65536;

	private MemoryStream Changed(int length, int at)
	{
		MemoryStream partial = Target(length);
		partial.GetBuffer()[at] ^= 1;

		return partial;
	}

	[Theory]
	[InlineData(PARTIAL, 0)]
	[InlineData(PARTIAL, PARTIAL - 1)]
	[InlineData(80_000, 80_000 - COMPARED)]
	[Trait("Case", "TC-SFTPSRV-031")]
	public async Task DownloadOntoAChangedEnd_StartsAgain(int held, int changed)
	{
		await using FakeSftpServer server = new();
		server.Files["/a"] = new MemoryStream(_content);
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		using MemoryStream target = Changed(held, changed);

		await client.DownloadAsync("/a", target, Resume, cancellationToken: Token);

		Assert.Equal(_content, target.ToArray());
	}

	[Theory]
	[InlineData(PARTIAL, 0)]
	[InlineData(PARTIAL, PARTIAL - 1)]
	[InlineData(80_000, 80_000 - COMPARED)]
	[Trait("Case", "TC-SFTPSRV-031")]
	public async Task UploadOntoAChangedEnd_StartsAgain(int held, int changed)
	{
		await using FakeSftpServer server = new();
		server.Files["/a"] = Changed(held, changed);
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		using MemoryStream source = new(_content);

		await client.UploadAsync(source, "/a", Resume, cancellationToken: Token);

		Assert.Equal(_content, server.Files["/a"].ToArray());
		Assert.Equal(0UL, FirstOffset(server, WRITE));
	}

	// The comparison costs no more than the last block, whatever is there.
	[Fact]
	[Trait("Case", "TC-SFTPSRV-029")]
	public async Task LongPartialFile_IsComparedOverItsLastBlockOnly()
	{
		await using FakeSftpServer server = new();
		server.Files["/a"] = new MemoryStream(_content);
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		using MemoryStream target = Target(80_000);

		await client.DownloadAsync("/a", target, Resume, cancellationToken: Token);

		Assert.Equal(80_000UL - COMPARED, FirstOffset(server, READ));
		Assert.Contains(80_000UL, Offsets(server, READ));
		Assert.Equal(_content, target.ToArray());
	}

	// A folder where files can be written and not read back.
	[Fact]
	[Trait("Case", "TC-SFTPSRV-030")]
	public async Task UploadWhosePartialFileCannotBeRead_StartsAgain()
	{
		await using FakeSftpServer server = new();
		server.Files["/a"] = Target(PARTIAL);
		server.Override = request => request.Type == OPEN && AsksToReadOnly(request) ? [Status(request.Id, PERMISSION_DENIED)] : null;
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		using MemoryStream source = new(_content);

		long length = await client.UploadAsync(source, "/a", Resume, cancellationToken: Token);

		Assert.Equal(LENGTH, length);
		Assert.Equal(0UL, FirstOffset(server, WRITE));
		Assert.Equal(_content, server.Files["/a"].ToArray());
	}

	// A server that gives less of the file than its size says: the comparison ends, and the copy starts again.
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-SFTPSRV-031")]
	public async Task UploadWhosePartialFileGivesNoDataToCompare_StartsAgain(bool endOfFile)
	{
		await using FakeSftpServer server = new();
		server.Files["/a"] = Target(PARTIAL);
		server.Override = request => request.Type == READ ? [endOfFile ? Status(request.Id, EOF) : Data(request.Id, [])] : null;
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		using MemoryStream source = new(_content);

		long length = await client.UploadAsync(source, "/a", Resume, cancellationToken: Token);

		Assert.Equal(LENGTH, length);
		Assert.Equal(0UL, FirstOffset(server, WRITE));
		Assert.Equal(_content, server.Files["/a"].ToArray());
	}

	private static bool AsksToReadOnly(FakeRequest request)
	{
		PeerDataReader body = request.Read();
		_ = body.ReadString();

		return body.ReadUInt32() == 1;
	}
}
