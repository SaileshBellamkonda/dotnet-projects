// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Sftp.Server.Tests.Doubles;

using static GoldBull.Ssh.Sftp.Server.Tests.Doubles.Sftp;

namespace GoldBull.Ssh.Sftp.Server.Tests;

/// <summary>
/// Requests and their replies: identifiers, order, handles, malformed packets and the limits of a session. The files are
/// those of a consumer's file system in memory, so that what reaches it can be seen.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class DispatchTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public DispatchTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	private Task<SftpHost> StartAsync(MemoryFiles? files = null) => SftpHost.StartAsync(Token, new SftpHostSettings { Files = files ?? new MemoryFiles() });

	[Fact]
	[Trait("Case", "TC-SFTP3-008")]
	public async Task RequestsSentTogether_GetOneReplyEach()
	{
		await using SftpHost host = await StartAsync();
		SftpClient client = await host.OpenAsync(Token);
		List<uint> sent = [];

		for (int request = 0; request < 20; request++)
		{
			sent.Add(await client.SendAsync(STAT, Token, fields => fields.WriteString("/")));
		}

		List<uint> answered = [];

		for (int reply = 0; reply < 20; reply++)
		{
			answered.Add((await client.ReceiveAsync(Token)).Id);
		}

		Assert.Equal(sent, answered.Order());
		Assert.Equal(21U, (await client.PathAsync(STAT, "/", Token)).Id);
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-012")]
	public async Task OverlappingWritesAndARead_KeepTheirOrder()
	{
		await using SftpHost host = await StartAsync();
		SftpClient client = await host.OpenAsync(Token);
		byte[] handle = await client.CreateAsync("a", Token);

		_ = await client.SendAsync(WRITE, Token, fields => fields.WriteString(handle).WriteUInt64(0).WriteString("first!"u8));
		_ = await client.SendAsync(WRITE, Token, fields => fields.WriteString(handle).WriteUInt64(0).WriteString("second"u8));
		uint read = await client.SendAsync(READ, Token, fields => fields.WriteString(handle).WriteUInt64(0).WriteUInt32(6));
		Dictionary<uint, SftpReply> replies = [];

		for (int reply = 0; reply < 3; reply++)
		{
			SftpReply next = await client.ReceiveAsync(Token);
			replies.Add(next.Id, next);
		}

		Assert.Equal("second"u8.ToArray(), replies[read].Data);
	}

	[Theory]
	[Trait("Case", "TC-SFTP3-015")]
	[InlineData(READ)]
	[InlineData(WRITE)]
	[InlineData(FSTAT)]
	[InlineData(FSETSTAT)]
	[InlineData(READDIR)]
	[InlineData(CLOSE)]
	public async Task InventedHandle_Fails(byte type)
	{
		MemoryFiles files = new();
		await using SftpHost host = await StartAsync(files);
		SftpClient client = await host.OpenAsync(Token);

		SftpReply reply = await client.RequestAsync(type, Token, fields =>
		{
			fields.WriteString("invented");

			if (type == READ)
			{
				fields.WriteUInt64(0).WriteUInt32(16);
			}
			else if (type == WRITE)
			{
				fields.WriteUInt64(0).WriteString("x");
			}
			else if (type == FSETSTAT)
			{
				fields.WriteUInt32(0x1).WriteUInt64(0);
			}
		});

		Assert.Equal(FAILURE, reply.Status);
		Assert.Empty(files.Calls);
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-016")]
	public async Task ClosedHandle_Fails()
	{
		await using SftpHost host = await StartAsync();
		SftpClient client = await host.OpenAsync(Token);
		byte[] handle = await client.CreateAsync("a", Token);
		Assert.Equal(OK, (await client.HandleAsync(CLOSE, handle, Token)).Status);

		Assert.Equal(FAILURE, (await client.ReadAsync(handle, 0, 16, Token)).Status);
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-017")]
	public async Task HandleOfAnotherSession_Fails()
	{
		await using SftpHost host = await StartAsync();
		SftpClient first = await host.OpenAsync(Token);
		SftpClient second = await host.OpenAsync(Token);
		byte[] handle = await second.CreateAsync("a", Token);

		Assert.Equal(FAILURE, (await first.ReadAsync(handle, 0, 16, Token)).Status);
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-018")]
	public async Task UnknownExtendedRequest_IsUnsupported()
	{
		await using SftpHost host = await StartAsync();
		SftpClient client = await host.OpenAsync(Token);

		Assert.Equal(OP_UNSUPPORTED, (await client.ExtendedAsync("made-up@example.com", Token)).Status);
	}

	[Theory]
	[Trait("Case", "TC-SFTP3-019")]
	[Trait("Case", "TC-SFTP6-031")]
	[InlineData(3U, 25)]
	[InlineData(6U, 250)]
	public async Task UnknownPacketType_IsUnsupported(uint version, byte type)
	{
		await using SftpHost host = await StartAsync();
		SftpClient client = await host.OpenAsync(Token, version);

		Assert.Equal(OP_UNSUPPORTED, (await client.RequestAsync(type, Token)).Status);
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-024")]
	public async Task WriteOf32768Bytes_IsAccepted()
	{
		MemoryFiles files = new();
		await using SftpHost host = await StartAsync(files);
		SftpClient client = await host.OpenAsync(Token);
		byte[] handle = await client.CreateAsync("a", Token);

		Assert.Equal(OK, await client.WriteAsync(handle, 0, new byte[32768], Token));
		Assert.Equal(32768, files.Files["/a"].Length);
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-026")]
	public async Task TruncatedRead_IsABadMessage()
	{
		await using SftpHost host = await StartAsync();
		SftpClient client = await host.OpenAsync(Token);
		byte[] handle = await client.CreateAsync("a", Token);

		Assert.Equal(BAD_MESSAGE, (await client.HandleAsync(READ, handle, Token)).Status);
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-028")]
	public async Task TruncateOrExclusiveWithoutCreate_IsABadMessage()
	{
		MemoryFiles files = new();
		files.Files["/a"] = "content"u8.ToArray();
		await using SftpHost host = await StartAsync(files);
		SftpClient client = await host.OpenAsync(Token);

		Assert.Equal(BAD_MESSAGE, (await client.OpenFileAsync("a", FXF_WRITE | FXF_TRUNC, Token)).Status);
		Assert.Equal(BAD_MESSAGE, (await client.OpenFileAsync("a", FXF_WRITE | FXF_EXCL, Token)).Status);
		Assert.Equal("content"u8.ToArray(), files.Files["/a"]);
		Assert.Empty(files.Calls);
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-043")]
	public async Task ReadOfAFolderOnAFileHandle_IsABadMessage()
	{
		await using SftpHost host = await StartAsync();
		SftpClient client = await host.OpenAsync(Token);
		byte[] handle = await client.CreateAsync("a", Token);

		Assert.Equal(BAD_MESSAGE, (await client.HandleAsync(READDIR, handle, Token)).Status);
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-015")]
	public async Task ReadPastTheEndOfAFolder_StaysEndOfFile()
	{
		await using SftpHost host = await StartAsync();
		SftpClient client = await host.OpenAsync(Token, 6);
		byte[] handle = (await client.PathAsync(OPENDIR, "/", Token)).Handle;
		SftpReply reply = await client.HandleAsync(READDIR, handle, Token);

		while (reply.Type == NAME)
		{
			reply = await client.HandleAsync(READDIR, handle, Token);
		}

		Assert.Equal(EOF, reply.Status);
		Assert.Equal(EOF, (await client.HandleAsync(READDIR, handle, Token)).Status);
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-030")]
	public async Task BytesAfterARequest_AreIgnored()
	{
		await using SftpHost host = await StartAsync();
		SftpClient client = await host.OpenAsync(Token, 6);

		SftpReply reply = await client.RequestAsync(STAT, Token, fields => fields.WriteString("/").WriteUInt32(0x1).WriteUInt64(7));

		Assert.Equal(ATTRS, reply.Type);
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-042")]
	public async Task InventedHandleInVersion4_IsAnInvalidHandle()
	{
		await using SftpHost host = await StartAsync();
		SftpClient client = await host.OpenAsync(Token, 4);

		Assert.Equal(INVALID_HANDLE, (await client.ReadAsync("invented"u8.ToArray(), 0, 16, Token)).Status);
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-044")]
	public async Task TruncatedAcl_IsABadMessageAndTheSessionGoesOn()
	{
		await using SftpHost host = await StartAsync();
		SftpClient client = await host.OpenAsync(Token, 6);
		byte[] acl = new PeerDataWriter().WriteUInt32(0).WriteUInt32(1000).ToArray();

		SftpReply reply = await client.RequestAsync(SETSTAT, Token, fields => fields.WriteString("/").WriteUInt32(0x40).WriteByte(2).WriteString(acl));

		Assert.Equal(BAD_MESSAGE, reply.Status);
		Assert.Equal(ATTRS, (await client.RequestAsync(STAT, Token, fields => fields.WriteString("/").WriteUInt32(0x1))).Type);
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-017")]
	public async Task Handle129_Fails_UntilOneIsClosed()
	{
		await using SftpHost host = await StartAsync();
		SftpClient client = await host.OpenAsync(Token);
		byte[] first = await client.CreateAsync("file0", Token);

		for (int file = 1; file < 128; file++)
		{
			_ = await client.CreateAsync($"file{file}", Token);
		}

		Assert.Equal(FAILURE, (await client.OpenFileAsync("file0", FXF_READ, Token)).Status);
		_ = await client.HandleAsync(CLOSE, first, Token);
		Assert.Equal(HANDLE, (await client.OpenFileAsync("file0", FXF_READ, Token)).Type);
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-018")]
	public async Task StalledBackend_IsReadNoMoreThan64Ahead()
	{
		MemoryFiles files = new();
		files.Files["/a"] = new byte[16];
		TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
		files.Held = release.Task;
		await using SftpHost host = await SftpHost.StartAsync(Token, new SftpHostSettings { Files = files });
		SftpClient client = await host.OpenAsync(Token);
		byte[] handle = (await client.OpenFileAsync("a", FXF_READ, Token)).Handle;

		for (int request = 0; request < 100; request++)
		{
			_ = await client.SendAsync(READ, Token, fields => fields.WriteString(handle).WriteUInt64(0).WriteUInt32(16));
		}

		await Task.Delay(TimeSpan.FromMilliseconds(500), Token);
		Assert.InRange(files.ReadsStarted, 1, 64);
		release.SetResult();

		for (int reply = 0; reply < 100; reply++)
		{
			Assert.Equal(DATA, (await client.ReceiveAsync(Token)).Type);
		}
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-019")]
	public async Task DroppedChannel_ClosesEveryHandle()
	{
		MemoryFiles files = new();
		files.Files["/a"] = [];
		await using SftpHost host = await SftpHost.StartAsync(Token, new SftpHostSettings { Files = files });
		SftpClient client = await host.OpenAsync(Token);
		_ = (await client.OpenFileAsync("a", FXF_READ, Token)).Handle;
		_ = (await client.PathAsync(OPENDIR, "/", Token)).Handle;
		Assert.Equal(2, files.OpenHandles);

		await client.Channel.DisposeAsync();

		while (files.OpenHandles > 0)
		{
			await Task.Delay(TimeSpan.FromMilliseconds(10), Token);
		}
	}

	[Fact]
	[Trait("Category", "Pending")]
	[Trait("Case", "TC-SFTPSRV-041")]
	public async Task FileOperations_AreAudited()
	{
		RecordingSink sink = new();
		await using SftpHost host = await SftpHost.StartAsync(Token, new SftpHostSettings
		{
			Files = new MemoryFiles(),
			Server = builder => builder.ConfigureGovernance(governance => governance.AddAuditSink(SftpHost.OWNER, "test", sink)),
		});
		SftpClient client = await host.OpenAsync(Token);

		_ = await client.UploadAsync("a", "content"u8.ToArray(), Token);
		byte[] handle = (await client.OpenFileAsync("a", FXF_READ, Token)).Handle;
		_ = await client.ReadAsync(handle, 0, 16, Token);
		_ = await client.HandleAsync(CLOSE, handle, Token);
		_ = await client.RequestAsync(RENAME, Token, fields => fields.WriteString("a").WriteString("b"));
		_ = await client.PathAsync(REMOVE, "b", Token);

		while (sink.Files.Count() < 4)
		{
			await Task.Delay(TimeSpan.FromMilliseconds(10), Token);
		}

		Assert.Equal(4, sink.Files.Count());
		Assert.All(sink.Files, item => Assert.Equal(SftpHost.USER, item.UserName));
	}

	private sealed class RecordingSink : ISshAuditSink
	{
		private readonly ConcurrentQueue<SshAuditEvent> _events = new();

		public IEnumerable<SshAuditEvent> Files => _events.Where(item => item.Type == SshAuditEventTypes.FILE_OPERATION);

		public ValueTask WriteAsync(SshAuditEvent auditEvent, SshAuditChainLink? chain = null, CancellationToken cancellationToken = default)
		{
			_events.Enqueue(auditEvent);

			return ValueTask.CompletedTask;
		}
	}
}
