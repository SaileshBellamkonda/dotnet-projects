// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;

using GoldBull.Ssh.Recording.Doubles;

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

	[Fact]
	[Trait("Case", "TC-REC-005")]
	public async Task SecretAnswer_IsInTheServerRecordingAndNowhereOnTheClient()
	{
		RecordingLogger log = new();

		await RunShellAsync(
			options => (options.Enabled, options.RecordInput, options.Directory) = (true, true, Folder),
			typed: "s3cret-answer\n",
			clientLog: log);

		(List<SshRecordingFrame> frames, SshRecordingException? error) = await ReadAsync([.. PartFiles().Select(File.ReadAllBytes)]);
		Assert.Null(error);
		Assert.Equal("s3cret-answer\n", Text(frames, SshRecordingFrameKind.Input));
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
		await shell.Stream.WriteAsync("second"u8.ToArray(), Token);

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
	[Trait("Case", "TC-REC-018")]
	public async Task SlowStorage_HoldsTheProgramBackAndLosesNothing()
	{
		const long TOTAL = 64 * 1024 * 1024;
		const long BUFFER = 16 * 1024 * 1024;
		MemoryStorage storage = new(clock: _time, delay: TimeSpan.FromSeconds(1));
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

		while (!reading.IsCompleted)
		{
			_time.Advance(TimeSpan.FromSeconds(1));
			await Task.Delay(1, Token);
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
