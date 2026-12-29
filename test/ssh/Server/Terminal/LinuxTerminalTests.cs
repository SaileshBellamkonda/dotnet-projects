// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.InteropServices;

using GoldBull.Ssh.Client.Sessions;
using GoldBull.Ssh.Server.Terminal.Doubles;

namespace GoldBull.Ssh.Server.Terminal;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Collection("terminal")]
public sealed class LinuxTerminalTests : TerminalTests, IAsyncLifetime
{
	private const byte ECHO_MODE = 53;

	protected override bool Supported => OperatingSystem.IsLinux();

	private protected override Dialect Commands { get; } = new()
	{
		ShellPath = "/bin/sh",
		MissingShellPath = "/no/such/shell",
		LineEnd = "\n",
		Exit = static status => string.Create(CultureInfo.InvariantCulture, $"exit {status}"),
		SizePattern = static (columns, rows) => string.Create(CultureInfo.InvariantCulture, $@"\b{rows} {columns}\b"),
		TerminalCheck = "test -t 0 && test -t 1 && echo terminal-$((1+1))\n",
		TerminalCheckMarker = "terminal-2",
		TwoStreams = "echo out-$((1+1)); echo err-$((2+2)) 1>&2; exit 3",
		TypeAndSize = "echo $TERM; stty size",
		ShowSize = "stty size",
		ReadyMarker = "ready-2",
		WaitsForAttention = "trap 'echo attention-$((3+3)); exit 0' INT; echo ready-$((1+1)); while true; do sleep 0.1; done",
		AttentionMarker = "attention-6",
		ShowAccount = "id -un",
		ShowEnvironment = "env",
		StartsAChildAndWaits = "sleep 30 & echo pid=$!; wait",
		LeavesAChild = "trap '' HUP; sleep 30 & echo pid=$!",
		ShowShellProcessId = "echo pid=$$",
		WritesForever = "echo pid=$$ 1>&2; exec yes",
		ReadsNothing = "sleep 30",
		WritesEveryByte = """i=0; while [ $i -lt 256 ]; do printf "\\$(printf %o $i)"; i=$((i+1)); done""",
		AsksForAPassword = "stty -echo; echo prompt-$((1+1)); read secret; stty echo; echo done-$((1+1))",
		PromptMarker = "prompt-2",
	};

	[Fact]
	[Trait("Case", "TC-TERMINAL-005")]
	public async Task EchoMode_TurnsEchoOffAndUnknownModesAreSkipped()
	{
		Assert.SkipUnless(Supported, "The case is for Linux.");
		await using TerminalHost host = await TerminalHost.StartAsync(new TerminalSettings { Terminal = static options => options.ShellPath = "/bin/sh" }, Token);

		string echoed = await RunAsync(host);
		string silent = await RunAsync(host, new SshTerminalMode(ECHO_MODE, 0), new SshTerminalMode(159, 1));

		Assert.Contains("typed-$((3+3))", echoed, StringComparison.Ordinal);
		Assert.Contains("typed-6", silent, StringComparison.Ordinal);
		Assert.DoesNotContain("typed-$((3+3))", silent, StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-TERMINAL-007")]
	public async Task Signal_ReachesTheProgram()
	{
		Assert.SkipUnless(Supported, "The case is for Linux.");
		await using TerminalHost host = await TerminalHost.StartAsync(new TerminalSettings { Terminal = static options => options.ShellPath = "/bin/sh" }, Token);
		await using ISshRemoteProgram command = await host.CommandAsync(
			"trap 'echo got-$((2+3)); exit 5' INT; echo ready-$((1+1)); while true; do sleep 0.1; done",
			null,
			Token);
		byte[] ready = new byte["ready-2\n".Length];
		await command.Channel.Stream.ReadExactlyAsync(ready, Token);

		await command.SignalAsync(SshSignalNames.INTERRUPT, Token);
		using StreamReader output = new(command.Channel.Stream);

		Assert.Contains("got-5", await output.ReadToEndAsync(Token), StringComparison.Ordinal);
		Assert.Equal(5u, (await command.Completion.WaitAsync(Token)).ExitStatus);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-TERMINAL-010")]
	public async Task Program_HoldsNoDescriptorOfTheServer(bool terminal)
	{
		Assert.SkipUnless(Supported, "The case is for Linux.");

		// Opened so that a child of this process would inherit it, which the runtime's own files are not.
		int inheritable = Open("/etc/hostname\0"u8.ToArray(), 0);
		Assert.True(inheritable >= 0);

		try
		{
			await using TerminalHost host = await TerminalHost.StartAsync(new TerminalSettings { Terminal = static options => options.ShellPath = "/bin/sh" }, Token);
			SshSessionRequest? request = terminal ? new() { Terminal = new SshTerminalRequest { Type = "xterm" } } : null;
			await using ISshRemoteProgram command = await host.CommandAsync("ls /proc/$$/fd", request, Token);
			using StreamReader output = new(command.Channel.Stream);

			Assert.Equal(["0", "1", "2"], (await output.ReadToEndAsync(Token)).Split(['\r', '\n', ' ', '\t'], StringSplitOptions.RemoveEmptyEntries));
		}
		finally
		{
			_ = Close(inheritable);
		}
	}

	[Fact]
	[Trait("Case", "TC-TERMINAL-011")]
	public async Task EndedSessions_LeaveNoDescriptorBehind()
	{
		Assert.SkipUnless(Supported, "The case is for Linux.");
		await using TerminalHost host = await TerminalHost.StartAsync(new TerminalSettings { Terminal = static options => options.ShellPath = "/bin/sh" }, Token);
		await RunAsync(host);
		await RunPipedAsync(host);
		await Task.Delay(TimeSpan.FromMilliseconds(500), Token);
		int before = StreamDescriptors();

		for (int i = 0; i < 5; i++)
		{
			await RunAsync(host);
			await RunPipedAsync(host);
		}

		while (StreamDescriptors() > before)
		{
			await Task.Delay(20, Token);
		}
	}

	ValueTask IAsyncLifetime.InitializeAsync() => ValueTask.CompletedTask;

	// After every test: no process this one started is left, nor an unreaped one, nor an open terminal.
	async ValueTask IAsyncDisposable.DisposeAsync()
	{
		if (!Supported)
		{
			return;
		}

		using CancellationTokenSource limit = new(TimeSpan.FromSeconds(10));

		while (ChildProcesses()!.Count > 0 || OpenTerminals() > 0)
		{
			Assert.False(limit.IsCancellationRequested, $"Left behind: processes {string.Join(' ', ChildProcesses()!)}, {OpenTerminals()} terminals.");
			await Task.Delay(20, CancellationToken.None);
		}
	}

	protected override int? OpenTerminals() =>
		Directory.GetFileSystemEntries("/proc/self/fd").Count(static path => new FileInfo(path).LinkTarget?.EndsWith("ptmx", StringComparison.Ordinal) == true);

	protected override IReadOnlyList<int>? ChildProcesses()
	{
		while (true)
		{
			try
			{
				return
				[
					.. Directory.GetDirectories("/proc/self/task")
						.SelectMany(static task => File.ReadAllText(Path.Combine(task, "children")).Split(' ', StringSplitOptions.RemoveEmptyEntries))
						.Select(static id => int.Parse(id, CultureInfo.InvariantCulture))
						.Order(),
				];
			}
			catch (IOException)
			{
				// A thread ended while we looked. Its children moved to another one, perhaps one already read, so start over.
			}
		}
	}

	// Pipes, terminals and event descriptors, which are what a program's streams and their waiting use.
	private static int StreamDescriptors() =>
		Directory.GetFileSystemEntries("/proc/self/fd").Count(static path => new FileInfo(path).LinkTarget is { } target
			&& (target.StartsWith("pipe:", StringComparison.Ordinal) || target.EndsWith("ptmx", StringComparison.Ordinal) || target.Contains("eventfd", StringComparison.Ordinal)));

	[DllImport("libc", EntryPoint = "open")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	private static extern int Open(byte[] path, int flags);

	[DllImport("libc", EntryPoint = "close")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	private static extern int Close(int descriptor);

	private async Task RunPipedAsync(TerminalHost host)
	{
		await using ISshRemoteProgram command = await host.CommandAsync("echo piped", null, Token);
		using StreamReader output = new(command.Channel.Stream);
		Assert.Contains("piped", await output.ReadToEndAsync(Token), StringComparison.Ordinal);
	}

	private async Task<string> RunAsync(TerminalHost host, params SshTerminalMode[] modes)
	{
		SshSessionRequest request = new() { Terminal = new SshTerminalRequest { Type = "xterm", Size = new SshTerminalSize(80, 24), Modes = modes } };
		await using ISshRemoteProgram shell = await host.ShellAsync(request, Token);
		await shell.Channel.Stream.WriteAsync("echo typed-$((3+3))\nexit\n"u8.ToArray(), Token);
		using StreamReader output = new(shell.Channel.Stream);

		return await output.ReadToEndAsync(Token);
	}
}
