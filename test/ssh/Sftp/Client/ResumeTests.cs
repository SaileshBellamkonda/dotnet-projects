// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Sftp.Client.Tests.Doubles;

using static GoldBull.Ssh.Sftp.Client.Tests.Doubles.SftpPackets;

namespace GoldBull.Ssh.Sftp.Client.Tests;

/// <summary>
/// Transfers that continue a partial target.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class ResumeTests : IDisposable
{
	private const int LENGTH = 100_000;
	private const int PARTIAL = 40_000;

	private static readonly SshSftpTransferOptions Resume = new() { Resume = true };

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly byte[] _content = [.. Enumerable.Range(0, LENGTH).Select(index => (byte)(index % 251))];

	public ResumeTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	/// <summary>Gets where the requests of a type start.</summary>
	private static List<ulong> Offsets(FakeSftpServer server, byte type) => [.. server.Received(type).Select(request =>
	{
		PeerDataReader body = request.Read();
		_ = body.ReadString();

		return body.ReadUInt64();
	})];

	/// <summary>Gets where the first request of a type starts.</summary>
	private static ulong FirstOffset(FakeSftpServer server, byte type) => Offsets(server, type).Min();

	private MemoryStream Target(int length)
	{
		MemoryStream target = new();
		target.Write(_content, 0, length);

		return target;
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-029")]
	public async Task ResumedDownload_ReadsFromTheLocalLength()
	{
		await using FakeSftpServer server = new();
		server.Files["/a"] = new MemoryStream(_content);
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		using MemoryStream target = Target(PARTIAL);

		long length = await client.DownloadAsync("/a", target, Resume, cancellationToken: Token);

		Assert.Equal(LENGTH, length);

		// The end of what is there is read first, to compare it; the copy then goes on at the local length.
		Assert.Contains((ulong)PARTIAL, Offsets(server, READ));
		Assert.Equal(_content, target.ToArray());
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-030")]
	public async Task ResumedUpload_WritesFromTheRemoteSize()
	{
		await using FakeSftpServer server = new();
		server.Files["/a"] = Target(PARTIAL);
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		using MemoryStream source = new(_content);

		long length = await client.UploadAsync(source, "/a", Resume, cancellationToken: Token);

		Assert.Equal(LENGTH, length);
		Assert.Equal((ulong)PARTIAL, FirstOffset(server, WRITE));
		Assert.Equal(_content, server.Files["/a"].ToArray());
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-031")]
	public async Task ChangedPrefix_StartsAgainAtZero()
	{
		await using FakeSftpServer server = new() { Version = 6 };
		server.Extensions.Add(("check-file", []));
		server.Files["/a"] = new MemoryStream(_content);
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		using MemoryStream target = new();
		target.Write(new byte[PARTIAL]);

		long length = await client.DownloadAsync("/a", target, Resume, cancellationToken: Token);

		Assert.Equal(LENGTH, length);
		Assert.Equal(0UL, FirstOffset(server, READ));
		Assert.Equal(_content, target.ToArray());
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-032")]
	public async Task LongerTarget_FailsAndStaysAsItWas()
	{
		await using FakeSftpServer server = new();
		server.Files["/a"] = Target(PARTIAL);
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		using MemoryStream source = new(_content, 0, PARTIAL - 1);

		await Assert.ThrowsAsync<SshSftpTransferException>(
			async () => await client.UploadAsync(source, "/a", Resume, cancellationToken: Token));

		Assert.Empty(server.Received(WRITE));
		Assert.Equal(PARTIAL, server.Files["/a"].Length);
	}
}
