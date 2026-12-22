// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Client.Sessions;
using GoldBull.Ssh.Server.Terminal.Doubles;

namespace GoldBull.Ssh.Server.Terminal;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Pending")]
[Collection("terminal")]
public sealed class LinuxTerminalTests : TerminalTests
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

	protected override int? OpenTerminals() =>
		Directory.GetFileSystemEntries("/proc/self/fd").Count(static path => new FileInfo(path).LinkTarget?.EndsWith("ptmx", StringComparison.Ordinal) == true);

	protected override IReadOnlyList<int>? ChildProcesses() =>
		[
			.. Directory.GetDirectories("/proc/self/task")
				.SelectMany(static task => File.ReadAllText(Path.Combine(task, "children")).Split(' ', StringSplitOptions.RemoveEmptyEntries))
				.Select(static id => int.Parse(id, CultureInfo.InvariantCulture))
				.Order(),
		];

	private async Task<string> RunAsync(TerminalHost host, params SshTerminalMode[] modes)
	{
		SshSessionRequest request = new() { Terminal = new SshTerminalRequest { Type = "xterm", Size = new SshTerminalSize(80, 24), Modes = modes } };
		await using ISshRemoteProgram shell = await host.ShellAsync(request, Token);
		await shell.Channel.Stream.WriteAsync("echo typed-$((3+3))\nexit\n"u8.ToArray(), Token);
		using StreamReader output = new(shell.Channel.Stream);

		return await output.ReadToEndAsync(Token);
	}
}
