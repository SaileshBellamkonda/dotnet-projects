// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;

using GoldBull.Ssh.Sftp.Server.Tests.Doubles;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using static GoldBull.Ssh.Sftp.Server.Tests.Doubles.Sftp;

namespace GoldBull.Ssh.Sftp.Server.Tests;

// Specification: draft-ietf-secsh-filexfer-02 sections 3, 4 and 7. What a client that does not behave is kept from, and
// what it is not told.
public sealed partial class DispatchTests
{
	private const string HOST_PATH = "/srv/host/secret";

	public static TheoryData<string, uint> Failures() => new()
	{
		{ nameof(IOException), FAILURE },
		{ nameof(InvalidOperationException), FAILURE },
		{ nameof(UnauthorizedAccessException), PERMISSION_DENIED },
		{ nameof(FileNotFoundException), NO_SUCH_FILE },
		{ nameof(SshSftpStatusCode.NoSuchFile), NO_SUCH_FILE },
		{ nameof(SshSftpStatusCode.ConnectionLost), FAILURE },
		{ nameof(SshSftpStatusCode.Ok), FAILURE },

		// Version 3 has no code of its own for a missing way to a file.
		{ nameof(SshSftpStatusCode.NoSuchPath), NO_SUCH_FILE },
	};

	private static Exception Thrown(string kind) => kind switch
	{
		nameof(IOException) => new IOException($"Could not read {HOST_PATH}."),
		nameof(InvalidOperationException) => new InvalidOperationException(HOST_PATH),
		nameof(UnauthorizedAccessException) => new UnauthorizedAccessException($"Access to {HOST_PATH} is denied."),
		nameof(FileNotFoundException) => new FileNotFoundException($"No {HOST_PATH}.", HOST_PATH),
		_ => new SshSftpException($"Failed at {HOST_PATH}.") { Status = Enum.Parse<SshSftpStatusCode>(kind) },
	};

	// Neither the reply nor the log repeats what the file system said, which can name paths of the host.
	[Theory]
	[Trait("Case", "TC-SFTPSRV-003")]
	[MemberData(nameof(Failures))]
	public async Task FailureOfTheFileSystem_IsAStatusThatNamesNoHostPath(string kind, uint status)
	{
		using RecordingLog log = new();
		MemoryFiles files = SomeFiles();
		await using SftpHost host = await SftpHost.StartAsync(Token, new SftpHostSettings
		{
			Files = files,
			Server = builder => builder.Services.AddSingleton<ILoggerFactory>(log),
		});
		SftpClient client = await host.OpenAsync(Token);
		byte[] handle = (await client.OpenFileAsync("a", FXF_READ, Token)).Handle;
		files.Fail = call => call == "ReadAsync" ? Thrown(kind) : null;

		SftpReply reply = await client.ReadAsync(handle, 0, 16, Token);

		Assert.Equal(status, reply.Status);
		PeerDataReader body = reply.Read();
		_ = body.ReadUInt32();
		Assert.DoesNotContain("srv", body.ReadText(), StringComparison.Ordinal);
		Assert.DoesNotContain(log.Entries, static entry => entry.Contains(HOST_PATH, StringComparison.Ordinal));
		Assert.Equal(ATTRS, (await client.PathAsync(STAT, "a", Token)).Type);
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-003")]
	public async Task ListingThatFailed_DoesNotEndAsIfItWereWhole()
	{
		MemoryFiles files = SomeFiles();
		await using SftpHost host = await StartAsync(files);
		SftpClient client = await host.OpenAsync(Token);
		byte[] handle = (await client.PathAsync(OPENDIR, "/", Token)).Handle;
		files.Fail = call => call == "ReadEntriesAsync" ? new IOException("The disk is gone.") : null;

		Assert.Equal(FAILURE, (await client.HandleAsync(READDIR, handle, Token)).Status);
		files.Fail = _ => null;
		Assert.Equal(FAILURE, (await client.HandleAsync(READDIR, handle, Token)).Status);
		Assert.Equal(OK, (await client.HandleAsync(CLOSE, handle, Token)).Status);
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-001")]
	public async Task OffsetOrSizeBeyondWhatAFileCanHave_DoesNotReachTheFileSystem()
	{
		MemoryFiles files = SomeFiles();
		await using SftpHost host = await StartAsync(files);
		SftpClient client = await host.OpenAsync(Token, 6);
		byte[] handle = (await client.OpenFileAsync("a", ACE_WRITE_DATA, OPEN_EXISTING, Token)).Handle;
		files.Calls.Clear();

		Assert.Equal(INVALID_PARAMETER, await client.WriteAsync(handle, long.MaxValue, "xx"u8.ToArray(), Token));
		Assert.Equal(INVALID_PARAMETER, await client.WriteAsync(handle, ulong.MaxValue, "x"u8.ToArray(), Token));
		Assert.Equal(INVALID_PARAMETER, await client.SetAttributesAsync("a", Token, size: ulong.MaxValue));
		Assert.DoesNotContain(files.Calls, static call => call.StartsWith("WriteAsync ", StringComparison.Ordinal) || call.StartsWith("SetSize ", StringComparison.Ordinal));
	}

	// Attributes given with an open are those of a new file.
	[Theory]
	[Trait("Case", "TC-SFTPSRV-016")]
	[InlineData(FXF_WRITE, false)]
	[InlineData(FXF_WRITE | FXF_CREAT, true)]
	public async Task AttributesOfAnOpen_ArePassedOnOnlyWhereItMayCreate(uint flags, bool passed)
	{
		MemoryFiles files = SomeFiles();
		await using SftpHost host = await StartAsync(files);
		SftpClient client = await host.OpenAsync(Token);

		_ = (await client.RequestAsync(OPEN, Token, fields => fields.WriteString("a").WriteUInt32(flags).WriteUInt32(0x4).WriteUInt32(511))).Handle;

		Assert.Equal(passed ? 511U : null, files.LastOpen?.Attributes.Permissions);
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-018")]
	public async Task ReadThatAsksForEverything_GetsABoundedReply()
	{
		MemoryFiles files = new();
		files.Files["/a"] = new byte[1024 * 1024];
		await using SftpHost host = await StartAsync(files);
		SftpClient client = await host.OpenAsync(Token);
		byte[] handle = (await client.OpenFileAsync("a", FXF_READ, Token)).Handle;

		SftpReply reply = await client.ReadAsync(handle, 0, uint.MaxValue, Token);

		Assert.InRange(reply.Data.Length, 32768, 261120);
		Assert.Equal(EOF, (await client.ReadAsync(handle, ulong.MaxValue, 16, Token)).Status);
		Assert.Empty((await client.ReadAsync(handle, 0, 0, Token)).Data);
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-044")]
	public async Task LongListing_ComesInBoundedReplies()
	{
		MemoryFiles files = new();

		for (int file = 0; file < 1000; file++)
		{
			files.Files[$"/{file:d4}{new string('n', 200)}"] = [];
		}

		await using SftpHost host = await StartAsync(files);
		SftpClient client = await host.OpenAsync(Token);
		byte[] handle = (await client.PathAsync(OPENDIR, "/", Token)).Handle;
		long names = 0;
		int replies = 0;
		SftpReply reply = await client.HandleAsync(READDIR, handle, Token);

		while (reply.Type == NAME)
		{
			Assert.InRange(reply.Body.Length, 1, 64 * 1024);
			names += reply.Read().ReadUInt32();
			replies++;
			reply = await client.HandleAsync(READDIR, handle, Token);
		}

		Assert.Equal(1000, names);
		Assert.InRange(replies, 2, 1000);
		Assert.Equal(EOF, reply.Status);
		Assert.Equal(EOF, (await client.HandleAsync(READDIR, handle, Token)).Status);
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-017")]
	public async Task HandleLimit_HoldsBeforeTheFileSystemIsAsked()
	{
		MemoryFiles files = SomeFiles();
		await using SftpHost host = await SftpHost.StartAsync(Token, new SftpHostSettings { Files = files, Options = options => options.MaximumOpenHandles = 1 });
		SftpClient client = await host.OpenAsync(Token);
		_ = (await client.OpenFileAsync("a", FXF_READ, Token)).Handle;
		files.Calls.Clear();

		Assert.Equal(FAILURE, (await client.OpenFileAsync("a", FXF_READ, Token)).Status);
		Assert.Equal(FAILURE, (await client.PathAsync(OPENDIR, "d", Token)).Status);
		Assert.Empty(files.Calls);
		Assert.Equal(1, files.OpenHandles);
	}

	// With the requests it takes unanswered the server reads no further, so the channel fills and the client waits.
	[Fact]
	[Trait("Case", "TC-SFTPSRV-018")]
	public async Task RequestsBeyondTheOutstandingOnes_WaitInTheChannel()
	{
		const int WRITES = 512;
		MemoryFiles files = SomeFiles();
		TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
		files.Held = release.Task;
		await using SftpHost host = await SftpHost.StartAsync(Token, new SftpHostSettings { Files = files, Options = options => options.MaximumOutstandingRequests = 2 });
		SftpClient client = await host.OpenAsync(Token);
		byte[] handle = await client.CreateAsync("b", Token);
		_ = await client.SendAsync(READ, Token, fields => fields.WriteString(handle).WriteUInt64(0).WriteUInt32(16));
		byte[] data = new byte[32 * 1024];

		Task sending = Task.Run(
			async () =>
			{
				for (int write = 0; write < WRITES; write++)
				{
					_ = await client.SendAsync(WRITE, Token, fields => fields.WriteString(handle).WriteUInt64(0).WriteString(data));
				}
			},
			Token);

		Task first = await Task.WhenAny(sending, Task.Delay(TimeSpan.FromSeconds(1), Token));
		Assert.NotSame(sending, first);
		release.SetResult();

		for (int reply = 0; reply <= WRITES; reply++)
		{
			_ = await client.ReceiveAsync(Token);
		}

		await sending;
	}

	[Theory]
	[Trait("Case", "TC-SFTP3-025")]
	[InlineData(0U)]
	[InlineData(262145U)]
	[InlineData(uint.MaxValue)]
	public async Task PacketWithALengthThatIsNotTaken_EndsTheSubsystemAndItsHandles(uint length)
	{
		MemoryFiles files = SomeFiles();
		await using SftpHost host = await StartAsync(files);
		SftpClient client = await host.OpenAsync(Token);
		_ = (await client.OpenFileAsync("a", FXF_READ, Token)).Handle;
		byte[] header = new byte[4];
		BinaryPrimitives.WriteUInt32BigEndian(header, length);

		await client.SendRawAsync(header, Token);

		Assert.Equal(0, await client.ReadToCloseAsync(Token));
		Assert.Equal(0, files.OpenHandles);
	}

	[Theory]
	[Trait("Case", "TC-SFTP3-027")]
	[InlineData(1)]
	[InlineData(4)]
	public async Task PacketWithoutAnIdentifier_EndsTheSubsystem(int length)
	{
		await using SftpHost host = await StartAsync();
		SftpClient client = await host.OpenAsync(Token);
		byte[] packet = new byte[length];
		packet[0] = STAT;

		await client.SendPacketAsync(packet, Token);

		Assert.Equal(0, await client.ReadToCloseAsync(Token));
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-027")]
	public async Task SecondInit_EndsTheSubsystem()
	{
		await using SftpHost host = await StartAsync();
		SftpClient client = await host.OpenAsync(Token);

		await client.SendPacketAsync(new PeerDataWriter().WriteByte(1).WriteUInt32(3).ToArray(), Token);

		Assert.Equal(0, await client.ReadToCloseAsync(Token));
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-002")]
	public async Task FileSystemChosenLast_ServesTheServer()
	{
		MemoryFiles first = SomeFiles();
		MemoryFiles second = SomeFiles();
		await using SftpHost host = await SftpHost.StartAsync(Token, new SftpHostSettings
		{
			Files = first,
			Channels = channels => channels.UseSftpFileSystem(SftpHost.OWNER, "second", _ => second),
		});
		SftpClient client = await host.OpenAsync(Token);

		Assert.Equal(ATTRS, (await client.PathAsync(STAT, "a", Token)).Type);
		Assert.Empty(first.Calls);
		Assert.NotEmpty(second.Calls);
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-007")]
	public async Task VersionBelowTheOldestServed_EndsTheSubsystem()
	{
		await using SftpHost host = await SftpHost.StartAsync(Token, new SftpHostSettings { Files = new MemoryFiles(), Options = options => options.MinimumVersion = 4 });
		SftpClient client = await host.LogInAsync(Token);
		Assert.True(await client.RequestSubsystemAsync(Token));

		await client.SendPacketAsync(new PeerDataWriter().WriteByte(1).WriteUInt32(3).ToArray(), Token);

		Assert.Equal(0, await client.ReadToCloseAsync(Token));
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-002")]
	public async Task ServerThatIsNotEnabled_RefusesTheSubsystem()
	{
		await using SftpHost host = await SftpHost.StartAsync(Token, new SftpHostSettings { Files = new MemoryFiles(), DefaultOptions = true });
		SftpClient client = await host.LogInAsync(Token);

		Assert.False(await client.RequestSubsystemAsync(Token));
	}

	[Theory]
	[Trait("Case", "TC-SFTPSRV-018")]
	[InlineData(0, 1, 3, 6)]
	[InlineData(1, 0, 3, 6)]
	[InlineData(1, 1, 2, 6)]
	[InlineData(1, 1, 3, 7)]
	[InlineData(1, 1, 5, 4)]
	public async Task LimitOrVersionRangeThatCannotBeServed_StopsTheStart(int handles, int requests, int minimum, int maximum)
	{
		await Assert.ThrowsAsync<OptionsValidationException>(async () => await SftpHost.StartAsync(Token, new SftpHostSettings
		{
			Options = options =>
			{
				options.MaximumOpenHandles = handles;
				options.MaximumOutstandingRequests = requests;
				options.MinimumVersion = minimum;
				options.MaximumVersion = maximum;
			},
			Files = new MemoryFiles(),
		}));
	}

	/// <summary>Keeps every line that is logged, with the exception of each.</summary>
	private sealed class RecordingLog : ILoggerFactory, ILogger
	{
		public ConcurrentQueue<string> Entries { get; } = new();

		public ILogger CreateLogger(string categoryName) => this;

		public void AddProvider(ILoggerProvider provider)
		{
		}

		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
			Entries.Enqueue($"{formatter(state, exception)} {exception}");

		public void Dispose()
		{
		}
	}
}
