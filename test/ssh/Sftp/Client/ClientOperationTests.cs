// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Sftp.Client.Tests.Doubles;

using static GoldBull.Ssh.Sftp.Client.Tests.Doubles.SftpPackets;

namespace GoldBull.Ssh.Sftp.Client.Tests;

/// <summary>
/// Requests of the client, their replies and what a server can get wrong.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Pending")]
public sealed class ClientOperationTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public ClientOperationTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	private static SshSftpOpenRequest ForReading => new() { Access = SshSftpAccessModes.Read, Disposition = SshSftpOpenDisposition.OpenExisting };

	[Fact]
	[Trait("Case", "TC-SFTP3-003")]
	public async Task DefaultSettings_FailBeforeAnyRequest()
	{
		await using FakeSftpServer server = new();
		SshSftpClientFactory factory = new(new SshSftpClientOptions());

		await Assert.ThrowsAsync<InvalidOperationException>(async () => await factory.OpenAsync(server.Connection, Token));

		Assert.Empty(server.Connection.Opened);
		Assert.Empty(server.Connection.Channel.Requests);
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-009")]
	public async Task RepliesInReverseOrder_ReachTheirOwnCallers()
	{
		await using FakeSftpServer server = new();
		server.Override = request => request.Type == STAT ? [] : null;
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		string[] paths = ["/a", "/b", "/c"];

		Task<SshSftpAttributes>[] calls = [.. paths.Select(path => client.GetAttributesAsync(path, followFinalLink: true, Token).AsTask())];
		List<FakeRequest> requests = [];

		foreach (string _ in paths)
		{
			requests.Add(await server.NextAsync(STAT, Token));
		}

		foreach (FakeRequest request in requests.AsEnumerable().Reverse())
		{
			ulong size = (ulong)request.Read().ReadText()[1];
			await server.SendAsync(Attributes(request.Id, 3, REGULAR, size), Token);
		}

		SshSftpAttributes[] attributes = await Task.WhenAll(calls);
		Assert.Equal(new ulong?[] { 'a', 'b', 'c' }, attributes.Select(attribute => attribute.Size));
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-010")]
	public async Task ReplyWithAnUnknownIdentifier_ClosesAndFailsWhatWaits()
	{
		await using FakeSftpServer server = new();
		server.Override = request => request.Type == STAT ? [Status(request.Id + 1000, OK)] : null;
		await using ISshSftpClient client = await server.OpenClientAsync(Token);

		SshSftpException failed = await Assert.ThrowsAsync<SshSftpException>(async () => await client.GetAttributesAsync("/a", followFinalLink: true, Token));

		Assert.Equal(SshSftpStatusCode.BadMessage, failed.Status);
		Assert.True(await server.ClientClosedAsync(Token));
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-011")]
	public async Task SecondReplyForOneRequest_Closes()
	{
		await using FakeSftpServer server = new();
		server.Override = request => request.Type == REMOVE ? [Status(request.Id, OK), Status(request.Id, OK)] : null;
		await using ISshSftpClient client = await server.OpenClientAsync(Token);

		await client.RemoveFileAsync("/a", Token);

		Assert.True(await server.ClientClosedAsync(Token));
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-013")]
	public async Task BinaryHandleOf256Bytes_IsSentBackAsItCame()
	{
		byte[] handle = [.. Enumerable.Range(0, 256).Select(value => (byte)value)];
		await using FakeSftpServer server = new();
		server.Override = request => request.Type switch
		{
			OPEN => [Handle(request.Id, handle)],
			READ => [Status(request.Id, EOF)],
			CLOSE => [Status(request.Id, OK)],
			_ => null,
		};
		await using ISshSftpClient client = await server.OpenClientAsync(Token);

		await using (ISshSftpFile file = await client.OpenFileAsync("/a", ForReading, Token))
		{
			Assert.Equal(0, await file.ReadAsync(0, new byte[16], Token));
		}

		Assert.Equal(handle, Assert.Single(server.Received(READ)).Read().ReadString().ToArray());
		Assert.Equal(handle, Assert.Single(server.Received(CLOSE)).Read().ReadString().ToArray());
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-014")]
	public async Task HandleOf257Bytes_Closes()
	{
		await using FakeSftpServer server = new();
		server.Override = request => request.Type == OPEN ? [Handle(request.Id, new byte[257])] : null;
		await using ISshSftpClient client = await server.OpenClientAsync(Token);

		SshSftpException failed = await Assert.ThrowsAsync<SshSftpException>(async () => await client.OpenFileAsync("/a", ForReading, Token));

		Assert.Equal(SshSftpStatusCode.BadMessage, failed.Status);
		Assert.True(await server.ClientClosedAsync(Token));
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-031")]
	public async Task Listing_TakesTypeAndSizeFromTheAttributes()
	{
		await using FakeSftpServer server = new() { Longname = "drwxr-xr-x 1 root root 999999 Jan 1 1970 wrong" };
		server.Folders["/data"] = ["notes.txt"];
		server.Files["/data/notes.txt"] = new MemoryStream(new byte[12]);
		await using ISshSftpClient client = await server.OpenClientAsync(Token);

		List<SshSftpEntry> entries = await client.ReadDirectoryAsync("/data", Token).ToListAsync(Token);

		SshSftpEntry entry = Assert.Single(entries);
		Assert.Equal("notes.txt", entry.Name);
		Assert.Equal(12UL, entry.Attributes.Size);
		Assert.Equal(SshSftpFileType.Regular, entry.Attributes.Type);
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-033")]
	public async Task FailedReadOfAFolder_ClosesItsHandle()
	{
		await using FakeSftpServer server = new();
		server.Folders["/data"] = ["a"];
		int reads = 0;
		server.Override = request => request.Type == READDIR && ++reads == 2 ? [Status(request.Id, FAILURE)] : null;
		await using ISshSftpClient client = await server.OpenClientAsync(Token);

		SshSftpException failure = await Assert.ThrowsAsync<SshSftpException>(
			async () => await client.ReadDirectoryAsync("/data", Token).ToListAsync(Token));

		Assert.Equal(SshSftpStatusCode.Failure, failure.Status);
		Assert.Single(server.Received(CLOSE));
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-012")]
	public async Task RefusedReadOfText_IsReportedAsUnsupported()
	{
		await using FakeSftpServer server = new() { Version = 4 };
		server.Files["/a"] = new MemoryStream("one\ntwo\n"u8.ToArray());
		server.Override = request => request.Type == READ ? [Status(request.Id, OP_UNSUPPORTED)] : null;
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		await using ISshSftpFile file = await client.OpenFileAsync("/a", ForReading with { Options = SshSftpOpenOptions.Text }, Token);

		SshSftpException failure = await Assert.ThrowsAsync<SshSftpException>(async () => await file.ReadAsync(0, new byte[16], Token));

		Assert.Equal(SshSftpStatusCode.OperationUnsupported, failure.Status);
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-040")]
	public async Task UnknownStatusCode_IsAFailure()
	{
		await using FakeSftpServer server = new() { Version = 6 };
		server.Override = request => request.Type == REMOVE ? [Status(request.Id, 200)] : null;
		await using ISshSftpClient client = await server.OpenClientAsync(Token);

		SshSftpException failure = await Assert.ThrowsAsync<SshSftpException>(async () => await client.RemoveFileAsync("/a", Token));

		Assert.Equal(SshSftpStatusCode.Failure, failure.Status);
	}
}
