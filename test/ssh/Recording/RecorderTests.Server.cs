// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;

using GoldBull.Ssh.Recording.Doubles;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Recording;

/// <summary>Recording of the sessions of a server.</summary>
public sealed partial class RecorderTests
{
	[Fact]
	[Trait("Case", "TC-REC-001")]
	public async Task PackageNotTurnedOn_WritesNothing()
	{
		await RunShellAsync(options => options.Directory = Folder);

		Assert.Empty(System.IO.Directory.EnumerateFileSystemEntries(Folder));

		// Turned on, the same session leaves a file there.
		await RunShellAsync(options => (options.Enabled, options.Directory) = (true, Folder));
		Assert.NotEmpty(PartFiles());
	}

	[Fact]
	[Trait("Case", "TC-REC-002")]
	public async Task ShellOfTheServer_RecordsBothOutputsTheResizeAndTheExit()
	{
		await using RecordedServer server = await RecordedServer.StartAsync(options => (options.Enabled, options.Directory) = (true, Folder), Token);
		await using ShellClient client = await ShellClient.LoginAsync(server.Connect(), Token);
		(ISshChannel channel, _) = await client.ShellAsync(Token);
		RecordedServer.Shell shell = await server.NextShellAsync(Token);
		await EchoAsync(shell, channel, "one");
		await channel.SendRequestAsync(SshSessionRequests.WindowChange(new SshTerminalSize(100, 40)), Token);
		await UntilAsync(() => shell.Size.Columns == 100);
		await shell.Errors.WriteAsync("oops"u8.ToArray(), Token);
		byte[] errors = new byte[4];
		await channel.GetExtendedDataStream(SshExtendedDataTypes.STANDARD_ERROR).ReadExactlyAsync(errors, Token);
		shell.Exit(3);
		await channel.Stream.CopyToAsync(Stream.Null, Token);

		// The client saw the end of the session, so the recording is complete.
		(List<SshRecordingFrame> frames, SshRecordingException? error) = await ReadAsync([.. PartFiles().Select(File.ReadAllBytes)]);
		Assert.Null(error);
		Assert.Equal(
			[SshRecordingFrameKind.Output, SshRecordingFrameKind.Resize, SshRecordingFrameKind.Output, SshRecordingFrameKind.ExitStatus],
			frames.Select(static frame => frame.Kind));
		Assert.Equal("oneoops", Text(frames, SshRecordingFrameKind.Output));
		Assert.Equal((100u, 40u), (frames[1].Columns, frames[1].Rows));
		Assert.Equal(3u, frames[3].ExitStatus);

		await using Stream first = File.OpenRead(PartFiles()[0]);
		SshRecordingHeader header = await SshRecordingReader.ReadHeaderAsync(first, Token);
		Assert.Equal(("alice", "xterm", 80u, 24u), (header.Session.UserName, header.Session.TerminalType, header.Session.Columns, header.Session.Rows));
		Assert.Null(header.Session.Command);
		Assert.Equal("192.0.2.7:50000", header.RemoteAddress);
	}

	[Fact]
	[Trait("Case", "TC-REC-002")]
	public async Task CommandOfTheServer_IsRecordedWithItsLine()
	{
		await using RecordedServer server = await RecordedServer.StartAsync(options => (options.Enabled, options.Directory) = (true, Folder), Token);
		await using ShellClient client = await ShellClient.LoginAsync(server.Connect(), Token);
		(ISshChannel channel, bool started) = await client.ExecuteAsync("uname -a", Token);
		Assert.True(started);
		RecordedServer.Shell shell = await server.NextShellAsync(Token);
		await EchoAsync(shell, channel, "Linux");
		shell.Exit(0);
		await channel.Stream.CopyToAsync(Stream.Null, Token);

		(List<SshRecordingFrame> frames, SshRecordingException? error) = await ReadAsync([.. PartFiles().Select(File.ReadAllBytes)]);
		Assert.Null(error);
		Assert.Equal("Linux", Text(frames, SshRecordingFrameKind.Output));
		await using Stream first = File.OpenRead(PartFiles()[0]);
		SshRecordingHeader header = await SshRecordingReader.ReadHeaderAsync(first, Token);
		Assert.Equal("uname -a", header.Session.Command);
		Assert.Null(header.Session.TerminalType);
	}

	[Fact]
	[Trait("Case", "TC-AUDIT-041")]
	public async Task RedactedCommand_IsTheOneInTheHeader()
	{
		await using RecordedServer server = new(
			options => (options.Enabled, options.Directory) = (true, Folder),
			configure: static builder => builder.UseCommandRedactor(RecordedServer.OWNER, new Masking()));
		await server.StartServicesAsync(Token);
		await using ShellClient client = await ShellClient.LoginAsync(server.Connect(), Token);
		(ISshChannel channel, bool started) = await client.ExecuteAsync("login hunter2", Token);
		Assert.True(started);
		RecordedServer.Shell shell = await server.NextShellAsync(Token);
		shell.Exit(0);
		await channel.Stream.CopyToAsync(Stream.Null, Token);

		await using Stream first = File.OpenRead(PartFiles()[0]);
		SshRecordingHeader header = await SshRecordingReader.ReadHeaderAsync(first, Token);
		Assert.Equal("login ***", header.Session.Command);
		Assert.DoesNotContain(server.Events, static record => record.Target?.Contains("hunter2", StringComparison.Ordinal) == true);
	}

	private sealed class Masking : ISshCommandRedactor
	{
		public string Redact(string command) => command.Replace("hunter2", "***", StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-REC-004")]
	public async Task InputRecording_MarksTheTypedBytesAsInput()
	{
		await RunShellAsync(
			options => (options.Enabled, options.RecordInput, options.Directory) = (true, true, Folder),
			typed: "ls -l\n");

		(List<SshRecordingFrame> frames, SshRecordingException? error) = await ReadAsync([.. PartFiles().Select(File.ReadAllBytes)]);

		Assert.Null(error);
		Assert.Equal("ls -l\n", Text(frames, SshRecordingFrameKind.Input));
		Assert.DoesNotContain("ls -l", Text(frames, SshRecordingFrameKind.Output), StringComparison.Ordinal);
		Assert.Contains("$ ", Text(frames, SshRecordingFrameKind.Output), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-REC-005")]
	public async Task SecretTypedWithEchoOff_IsRecordedOnlyWhenAskedFor(bool keep)
	{
		RecordingLogger log = new();
		await using (RecordedServer server = await RecordedServer.StartAsync(
			options => (options.Enabled, options.RecordInput, options.RecordUnechoedInput, options.Directory) = (true, true, keep, Folder),
			Token))
		{
			await using ShellClient client = await ShellClient.LoginAsync(server.Connect(), Token, logger: log);
			(ISshChannel channel, _) = await client.ShellAsync(Token);
			RecordedServer.Shell shell = await server.NextShellAsync(Token);
			await TypeAsync(shell, channel, "sudo -v\n");
			shell.Echoes = false;
			await EchoAsync(shell, channel, "Password: ");
			await TypeAsync(shell, channel, "s3cret-answer\n");
			shell.Echoes = true;
			await TypeAsync(shell, channel, "ok\n");
			shell.Exit(0);
			await channel.Stream.CopyToAsync(Stream.Null, Token);
		}

		(List<SshRecordingFrame> frames, SshRecordingException? error) = await ReadAsync([.. PartFiles().Select(File.ReadAllBytes)]);
		Assert.Null(error);
		Assert.Equal(keep ? "sudo -v\ns3cret-answer\nok\n" : "sudo -v\nok\n", Text(frames, SshRecordingFrameKind.Input));
		byte[] written = await File.ReadAllBytesAsync(PartFiles()[0], Token);
		Assert.Equal(keep, written.AsSpan().IndexOf("s3cret-answer"u8) >= 0);
		Assert.NotEmpty(log.Text);
		Assert.DoesNotContain("s3cret-answer", log.Text, StringComparison.Ordinal);
		Assert.DoesNotContain(Convert.ToHexString("s3cret-answer"u8), log.Text, StringComparison.OrdinalIgnoreCase);
	}

	[Fact]
	[Trait("Case", "TC-REC-010")]
	public async Task RecordingFile_IsForTheServiceAccountAloneAndOnlyGrows()
	{
		await using RecordedServer server = await RecordedServer.StartAsync(options => (options.Enabled, options.Directory) = (true, Folder), Token);
		await using ShellClient client = await ShellClient.LoginAsync(server.Connect(), Token);
		(ISshChannel channel, _) = await client.ShellAsync(Token);
		RecordedServer.Shell shell = await server.NextShellAsync(Token);
		await EchoAsync(shell, channel, "first");
		string file = Assert.Single(PartFiles());
		AssertPrivate(file);
		byte[] early = await ReadSharedAsync(file);

		await EchoAsync(shell, channel, "second");
		shell.Exit(0);
		await channel.Stream.CopyToAsync(Stream.Null, Token);

		await UntilAsync(() => new FileInfo(file).Length > early.Length);
		byte[] late = await ReadSharedAsync(file);
		Assert.Equal(early, late[..early.Length]);
		AssertPrivate(file);
	}

	[Fact]
	[Trait("Case", "TC-REC-011")]
	public async Task HostileUserName_DoesNotLeaveTheDirectory()
	{
		string inside = System.IO.Directory.CreateDirectory(Path.Combine(Folder, "a", "recordings")).FullName;

		await RunShellAsync(options => (options.Enabled, options.Directory) = (true, inside), user: "../../etc/passwd");

		string[] written = System.IO.Directory.GetFiles(Folder, "*", SearchOption.AllDirectories);
		Assert.NotEmpty(written);
		Assert.All(written, file => Assert.Equal(inside, Path.GetDirectoryName(file)));
	}

	[Fact]
	[Trait("Case", "TC-REC-015")]
	public async Task FailingStorage_EndsTheSessionAndRefusesNewOnes()
	{
		MemoryStorage storage = new();
		await using RecordedServer server = await RecordedServer.StartAsync(options => (options.Enabled, options.Storage) = (true, storage), Token);
		await using ShellClient client = await ShellClient.LoginAsync(server.Connect(), Token);
		(ISshChannel channel, _) = await client.ShellAsync(Token);
		RecordedServer.Shell shell = await server.NextShellAsync(Token);
		await EchoAsync(shell, channel, "first");

		storage.Fails = true;
		await Assert.ThrowsAsync<IOException>(async () => await shell.Stream.WriteAsync("second"u8.ToArray(), Token));

		using MemoryStream rest = new();
		await channel.Stream.CopyToAsync(rest, Token);
		Assert.DoesNotContain("second", Encoding.ASCII.GetString(rest.ToArray()), StringComparison.Ordinal);
		(_, bool started) = await client.ShellAsync(Token);
		Assert.False(started);
	}

	[Fact]
	[Trait("Case", "TC-REC-016")]
	public async Task FailingStorageSetToContinue_KeepsTheSessionAndRaisesAnEvent()
	{
		MemoryStorage storage = new();
		await using RecordedServer server = await RecordedServer.StartAsync(
			options => (options.Enabled, options.Storage, options.ContinueUnrecorded) = (true, storage, true),
			Token);
		await using ShellClient client = await ShellClient.LoginAsync(server.Connect(), Token);
		(ISshChannel channel, _) = await client.ShellAsync(Token);
		RecordedServer.Shell shell = await server.NextShellAsync(Token);
		await EchoAsync(shell, channel, "first");

		storage.Fails = true;
		await EchoAsync(shell, channel, "second");
		await EchoAsync(shell, channel, "third");

		await UntilAsync(() => server.Events.Any(static record => record.Type == SshAuditEventTypes.RECORDING && record.Outcome == SshAuditOutcome.Failure));
		SshAuditEvent stopped = server.Events.First(static record => record.Type == SshAuditEventTypes.RECORDING && record.Outcome == SshAuditOutcome.Failure);
		Assert.NotNull(stopped.ConnectionId);
		Assert.Equal("alice", stopped.UserName);

		(_, bool started) = await client.ShellAsync(Token);
		Assert.True(started);
	}

	[Fact]
	[Trait("Case", "TC-REC-017")]
	public async Task DirectoryThatCannotBeWritten_StopsTheStartAndIsNamed()
	{
		// A file where the directory should be cannot be written to, whoever runs the test.
		string blocked = Path.Combine(Folder, "blocked");
		await File.WriteAllTextAsync(blocked, "not a directory", Token);
		await using RecordedServer server = new(options => (options.Enabled, options.Directory) = (true, blocked));

		OptionsValidationException error = await Assert.ThrowsAsync<OptionsValidationException>(() => server.StartServicesAsync(Token));

		Assert.Contains(error.Failures, text => text.Contains(blocked, StringComparison.Ordinal));
	}

	[Fact]
	[Trait("Case", "TC-REC-017")]
	public async Task CommandTooLongForAPart_RefusesTheSessionEvenWhenSetToContinue()
	{
		SshSessionRecorder recorder = new(
			Options(static options => (options.MaximumPartBytes, options.ContinueUnrecorded) = (64 * 1024, true)),
			timeProvider: _time);
		SshRecordingContext session = new() { ConnectionId = "connection-1", UserName = "alice", Command = new string('x', 70_000) };

		await Assert.ThrowsAsync<SshRecordingException>(async () => await recorder.StartAsync(session, Token));
	}

	[Fact]
	[Trait("Case", "TC-REC-017")]
	public async Task AuditThatRefusesTheStart_RefusesTheSessionAndLeavesNoFile()
	{
		SshSessionRecorder recorder = new(Options(), new RefusingAudit(), _time);

		SshRecordingException error = await Assert.ThrowsAsync<SshRecordingException>(async () => await StartAsync(recorder));

		Assert.Equal(SshRecordingFault.NotAudited, error.Fault);
		Assert.Empty(PartFiles());
	}

	[Fact]
	[Trait("Case", "TC-REC-018")]
	public async Task SlowStorage_HoldsTheProgramBackAndLosesNothing()
	{
		const long TOTAL = 64 * 1024 * 1024;
		const long BUFFER = 16 * 1024 * 1024;
		MemoryStorage storage = new(clock: _time, delay: TimeSpan.FromSeconds(1), abandoned: Token);
		await using RecordedServer server = await RecordedServer.StartAsync(options => (options.Enabled, options.Storage) = (true, storage), Token, _time);
		await using ShellClient client = await ShellClient.LoginAsync(server.Connect(), Token);
		Task<(ISshChannel Channel, bool Started)> opening = client.ShellAsync(Token);
		await AdvanceUntilAsync(opening);
		(ISshChannel channel, _) = await opening;
		RecordedServer.Shell shell = await server.NextShellAsync(Token);
		Task reading = channel.Stream.CopyToAsync(Stream.Null, Token);
		long produced = 0;
		long largest = 0;

		Task producing = Task.Run(
			async () =>
			{
				byte[] chunk = new byte[32 * 1024];

				for (long sent = 0; sent < TOTAL; sent += chunk.Length)
				{
					await shell.Stream.WriteAsync(chunk, Token);
					Interlocked.Add(ref produced, chunk.Length);
				}

				shell.Exit(0);
			},
			Token);

		// One second for each write that waits, and no sleep: one lasts 15 ms on Windows, and there are thousands of writes.
		// More time than the writes take would reach the key exchange limits of the connection, which run on this clock.
		for (long seen = 0; !reading.IsCompleted;)
		{
			if (storage.Waits > seen)
			{
				seen++;
				_time.Advance(TimeSpan.FromSeconds(1));
			}

			await Task.Yield();
			Token.ThrowIfCancellationRequested();
			largest = Math.Max(largest, Interlocked.Read(ref produced) - storage.Written);
		}

		await producing;
		await reading;
		Assert.InRange(largest, long.MinValue, BUFFER);
		await UntilAsync(() => storage.Written > TOTAL);
		long recorded = 0;

		await foreach (SshRecordingFrame frame in SshRecordingReader.ReadAsync(storage.Parts(), Token))
		{
			recorded += frame.Kind == SshRecordingFrameKind.Output ? frame.Data.Length : 0;
		}

		Assert.Equal(TOTAL, recorded);
	}

	[Fact]
	[Trait("Case", "TC-REC-002")]
	public async Task WhatComesWhileTheRecordingIsCompleted_IsNotSentAndDoesNotEndTheSession()
	{
		MemoryStorage storage = new();
		await using RecordedServer server = await RecordedServer.StartAsync(options => (options.Enabled, options.Storage) = (true, storage), Token);
		await using ShellClient client = await ShellClient.LoginAsync(server.Connect(), Token);
		(ISshChannel channel, _) = await client.ShellAsync(Token);
		RecordedServer.Shell shell = await server.NextShellAsync(Token);
		await EchoAsync(shell, channel, "last");
		TaskCompletionSource held = storage.HoldClosing();
		shell.Exit(3);
		await storage.Closing.WaitAsync(Token);

		try
		{
			await Assert.ThrowsAsync<IOException>(() => shell.Stream.WriteAsync("late"u8.ToArray(), Token).AsTask().WaitAsync(Token));
			await channel.SendRequestAsync(SshSessionRequests.WindowChange(new SshTerminalSize(100, 40)), Token);
			await UntilAsync(() => shell.Size.Columns == 100);
			Assert.False(channel.Closed.IsCompleted);
		}
		finally
		{
			held.SetResult();
		}

		using MemoryStream rest = new();
		await channel.Stream.CopyToAsync(rest, Token);
		Assert.Empty(rest.ToArray());
		List<SshRecordingFrame> frames = [];

		await foreach (SshRecordingFrame frame in SshRecordingReader.ReadAsync(storage.Parts(), Token))
		{
			frames.Add(frame);
		}

		Assert.Equal([SshRecordingFrameKind.Output, SshRecordingFrameKind.ExitStatus], frames.Select(static frame => frame.Kind));
	}

	[Fact]
	[Trait("Case", "TC-REC-002")]
	public async Task AddedToANamedServer_GivesThatServerItsRecorder()
	{
		ServiceCollection services = new();
		services.AddSshServer("edge").ConfigureObservability(observability => observability.AddSessionRecording(
			RecordedServer.OWNER,
			options => (options.Enabled, options.Directory) = (true, Folder)));

		await using ServiceProvider provider = services.BuildServiceProvider();

		Assert.NotNull(provider.GetRequiredKeyedService<SshSessionRecorder>("edge"));
	}

	/// <summary>Runs one shell that prompts, reads what the client types and ends with status 0.</summary>
	private async Task RunShellAsync(Action<SshRecordingOptions> recording, string typed = "exit\n", string user = "alice", RecordingLogger? clientLog = null)
	{
		await using RecordedServer server = await RecordedServer.StartAsync(recording, Token);
		await using ShellClient client = await ShellClient.LoginAsync(server.Connect(), Token, user, clientLog);
		(ISshChannel channel, bool started) = await client.ShellAsync(Token);
		Assert.True(started);
		RecordedServer.Shell shell = await server.NextShellAsync(Token);
		await EchoAsync(shell, channel, "$ ");

		await channel.Stream.WriteAsync(Encoding.ASCII.GetBytes(typed), Token);
		await shell.Stream.ReadExactlyAsync(new byte[typed.Length], Token);
		shell.Exit(0);
		await channel.Stream.CopyToAsync(Stream.Null, Token);
		await channel.DisposeAsync();
		await Task.Delay(100, Token);
	}

	// The program reads what the client types, so the recorder has seen it.
	private async Task TypeAsync(RecordedServer.Shell shell, ISshChannel channel, string typed)
	{
		byte[] bytes = Encoding.ASCII.GetBytes(typed);
		await channel.Stream.WriteAsync(bytes, Token);
		byte[] read = new byte[bytes.Length];
		await shell.Stream.ReadExactlyAsync(read, Token);
		Assert.Equal(bytes, read);
	}

	private sealed class RefusingAudit : ISshAuditRecorder
	{
		public ValueTask<bool> RecordAsync(SshAuditEvent auditEvent, CancellationToken cancellationToken = default) => ValueTask.FromResult(false);
	}

	// The output reaches the client, so the recorder has seen it.
	private async Task EchoAsync(RecordedServer.Shell shell, ISshChannel channel, string output)
	{
		byte[] bytes = Encoding.ASCII.GetBytes(output);
		await shell.Stream.WriteAsync(bytes, Token);
		byte[] received = new byte[bytes.Length];
		await channel.Stream.ReadExactlyAsync(received, Token);
		Assert.Equal(bytes, received);
	}

	private static string Text(List<SshRecordingFrame> frames, SshRecordingFrameKind kind) =>
		Encoding.ASCII.GetString([.. frames.Where(frame => frame.Kind == kind).SelectMany(static frame => frame.Data.ToArray())]);

	private async Task<byte[]> ReadSharedAsync(string path)
	{
		await using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
		using MemoryStream content = new();
		await stream.CopyToAsync(content, Token);

		return content.ToArray();
	}

	// A folder that was there already keeps its mode, so the operator has to be told that others can get at it.
	[Theory]
	[InlineData(UnixFileMode.GroupRead | UnixFileMode.GroupExecute, true)]
	[InlineData(UnixFileMode.OtherExecute, true)]
	[InlineData(UnixFileMode.None, false)]
	[Trait("Case", "TC-REC-019")]
	public async Task FolderOpenToOtherAccounts_IsWarnedAboutAtStartAndLeftAsItIs(UnixFileMode others, bool warned)
	{
		Assert.SkipWhen(OperatingSystem.IsWindows(), "Unix file modes.");
		UnixFileMode mode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | others;

		if (!OperatingSystem.IsWindows())
		{
			File.SetUnixFileMode(Folder, mode);
		}

		using LogDouble log = new();

		await using RecordedServer server = await RecordedServer.StartAsync(
			options => (options.Enabled, options.Directory) = (true, Folder),
			Token,
			logs: log);

		(int Id, string Text)[] records = [.. log.Records.Where(static record => record.Id == 17650)];
		Assert.Equal(warned ? 1 : 0, records.Length);
		Assert.All(records, record => Assert.Contains(Folder, record.Text, StringComparison.Ordinal));

		if (!OperatingSystem.IsWindows())
		{
			Assert.Equal(mode, File.GetUnixFileMode(Folder));
		}
	}

	// The parent hands its list down, so a folder that is made takes a list of its own.
	[Fact]
	[Trait("Case", "TC-REC-019")]
	[SupportedOSPlatform("windows")]
	public async Task NewFolderOfWindows_IsProtectedAndOnlyTheOwners()
	{
		Assert.SkipUnless(OperatingSystem.IsWindows(), "Access lists.");
		string path = Path.Combine(Folder, "new");

		await new SshRecordingDirectory(path).VerifyAsync(Token);

		DirectorySecurity security = new DirectoryInfo(path).GetAccessControl();
		Assert.True(security.AreAccessRulesProtected);
		using WindowsIdentity current = WindowsIdentity.GetCurrent();
		AuthorizationRuleCollection rules = security.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier));
		Assert.NotEmpty(rules);
		Assert.All(rules.Cast<FileSystemAccessRule>(), rule => Assert.Equal(current.User, rule.IdentityReference));
	}

	private static void AssertPrivate(string path)
	{
		if (OperatingSystem.IsWindows())
		{
			SecurityIdentifier? account = WindowsIdentity.GetCurrent().User;
			AuthorizationRuleCollection rules = new FileInfo(path).GetAccessControl().GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier));


			foreach (FileSystemAccessRule rule in rules)
			{
				if (rule.AccessControlType == AccessControlType.Allow)
				{
					Assert.Equal(account, rule.IdentityReference);
				}
			}
		}
		else
		{
			Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
		}
	}

	private async Task AdvanceUntilAsync(Task task)
	{
		while (!task.IsCompleted)
		{
			_time.Advance(TimeSpan.FromSeconds(1));
			await Task.WhenAny(task, Task.Delay(10, Token));
			Token.ThrowIfCancellationRequested();
		}

		await task;
	}
}
