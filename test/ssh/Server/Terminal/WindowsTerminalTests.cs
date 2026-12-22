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
public sealed class WindowsTerminalTests : TerminalTests
{
	private const string POWERSHELL = "powershell -NoProfile -Command ";

	protected override bool Supported => OperatingSystem.IsWindows();

	private protected override Dialect Commands { get; } = new()
	{
		ShellPath = Environment.GetEnvironmentVariable("ComSpec") ?? "cmd.exe",
		MissingShellPath = @"C:\no\such\shell.exe",
		LineEnd = "\r\n",
		Exit = static status => string.Create(CultureInfo.InvariantCulture, $"exit /b {unchecked((int)status)}"),
		SizePattern = static (columns, rows) => string.Create(CultureInfo.InvariantCulture, $@"(?s)\b{rows}\b.*\b{columns}\b"),
		TerminalCheck = "mode con\r\nset /a 40+2\r\n",
		TerminalCheckMarker = "42",
		TwoStreams = "set /a 1+1>nul & (for %a in (2) do @echo out-%a) & (for %a in (4) do @echo err-%a 1>&2) & exit /b 3",
		TypeAndSize = "echo %TERM% & mode con",
		ShowSize = "mode con",
		ReadyMarker = "127.0.0.1",
		WaitsForAttention = "ping -t 127.0.0.1",
		AttentionMarker = "statistics",
		ShowAccount = "whoami",
		ShowEnvironment = "set",
		StartsAChildAndWaits = POWERSHELL + "\"$p = Start-Process -PassThru -WindowStyle Hidden ping '-n 30 127.0.0.1'; 'pid=' + $p.Id; $p.WaitForExit()\"",
		LeavesAChild = POWERSHELL + "\"'pid=' + (Start-Process -PassThru -WindowStyle Hidden ping '-n 30 127.0.0.1').Id\"",
		ShowShellProcessId = POWERSHELL + "\"'pid=' + (Get-CimInstance Win32_Process -Filter ('ProcessId=' + $PID)).ParentProcessId\"",
		WritesForever = POWERSHELL + "\"[Console]::Error.WriteLine('pid=' + $PID); while ($true) { [Console]::Out.WriteLine('y') }\"",
		ReadsNothing = "ping -n 30 127.0.0.1 >nul",
		WritesEveryByte = POWERSHELL + "\"[Console]::OpenStandardOutput().Write([byte[]](0..255), 0, 256)\"",
		AsksForAPassword = POWERSHELL + "\"'prompt-' + (1+1); $null = Read-Host -AsSecureString; 'done-' + (1+1)\"",
		PromptMarker = "prompt-2",
	};

	[Fact]
	[Trait("Case", "TC-TERMINAL-006")]
	public async Task ModesWithoutAConsoleCounterpart_AreIgnored()
	{
		Assert.SkipUnless(Supported, "The case is for Windows.");
		await using TerminalHost host = await TerminalHost.StartAsync(new TerminalSettings(), Token);
		SshSessionRequest request = new()
		{
			Terminal = new SshTerminalRequest
			{
				Type = "xterm",
				Size = new SshTerminalSize(80, 24),
				Modes = [new SshTerminalMode(1, 3), new SshTerminalMode(53, 0), new SshTerminalMode(159, 1)],
			},
		};

		Assert.Contains("42", await RunAsync(host, request), StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-TERMINAL-007")]
	public async Task UnsupportedSignal_IsIgnored()
	{
		Assert.SkipUnless(Supported, "The case is for Windows.");
		await using TerminalHost host = await TerminalHost.StartAsync(new TerminalSettings(), Token);

		Assert.Contains("42", await RunAsync(host, null, "USR1"), StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-TERMINAL-020")]
	public async Task LargeExitStatus_IsReportedAsAThirtyTwoBitValue()
	{
		Assert.SkipUnless(Supported, "The case is for Windows.");
		await using TerminalHost host = await TerminalHost.StartAsync(new TerminalSettings(), Token);
		await using ISshRemoteProgram command = await host.CommandAsync("exit /b -1073741819", null, Token);

		Assert.Equal(0xC0000005u, (await command.Completion.WaitAsync(Token)).ExitStatus);
	}

	private async Task<string> RunAsync(TerminalHost host, SshSessionRequest? request, string? signal = null)
	{
		await using ISshRemoteProgram shell = await host.ShellAsync(request, Token);

		if (signal is not null)
		{
			await shell.SignalAsync(signal, Token);
		}

		await shell.Channel.Stream.WriteAsync("set /a 40+2\r\nexit\r\n"u8.ToArray(), Token);
		using StreamReader output = new(shell.Channel.Stream);

		return await output.ReadToEndAsync(Token);
	}
}
