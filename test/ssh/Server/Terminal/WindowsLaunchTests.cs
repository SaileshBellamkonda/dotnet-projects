// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Terminal;

/// <summary>The command line and the environment block of a Windows program, which every system can check.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WindowsLaunchTests
{
	private const string PROCESSOR = @"C:\Windows\System32\cmd.exe";
	private const string OTHER = @"C:\tools\sh.exe";

	// The command processor removes the outer quotes and keeps the rest, so nothing in the command is escaped.
	[Theory]
	[InlineData("dir")]
	[InlineData("echo \"a b\" & echo ^| %PATH%")]
	[InlineData("\"C:\\a b\\tool.exe\" \"x\"")]
	[Trait("Case", "TC-TERMINAL-002")]
	public void CommandProcessor_GetsTheCommandUnchanged(string command)
	{
		string line = SshWindowsLaunch.CommandLine(PROCESSOR, command);

		Assert.Equal($"\"{PROCESSOR}\" /d /s /c \"{command}\"", line);
	}

	// Backslashes are doubled only before a quote, the closing one included.
	[Theory]
	[InlineData("plain", "\"plain\"")]
	[InlineData("a b", "\"a b\"")]
	[InlineData("say \"hi\"", "\"say \\\"hi\\\"\"")]
	[InlineData(@"a\b", @"""a\b""")]
	[InlineData(@"end\", @"""end\\""")]
	[InlineData("x\\\"y", "\"x\\\\\\\"y\"")]
	[InlineData("", "\"\"")]
	[Trait("Case", "TC-TERMINAL-002")]
	public void OtherShell_GetsTheCommandAsOneArgument(string command, string quoted)
	{
		Assert.Equal($"\"{OTHER}\" -c {quoted}", SshWindowsLaunch.CommandLine(OTHER, command));
	}

	[Fact]
	[Trait("Case", "TC-TERMINAL-001")]
	public void InteractiveShell_GetsNoCommand()
	{
		Assert.Equal($"\"{PROCESSOR}\" /d", SshWindowsLaunch.CommandLine(PROCESSOR, null));
		Assert.Equal($"\"{OTHER}\"", SshWindowsLaunch.CommandLine(OTHER, null));
	}

	// What a line break or a zero would cut off was still part of what authorization allowed.
	[Theory]
	[InlineData(PROCESSOR, "a\nb")]
	[InlineData(PROCESSOR, "a\rb")]
	[InlineData(PROCESSOR, "a\0b")]
	[InlineData(OTHER, "a\0b")]
	[Trait("Case", "TC-TERMINAL-002")]
	public void CommandThatWouldBeCutShort_IsRefused(string shell, string command)
	{
		Assert.Throws<ArgumentException>(() => SshWindowsLaunch.CommandLine(shell, command));
	}

	[Fact]
	[Trait("Case", "TC-TERMINAL-002")]
	public void CommandBeyondTheSystemsLimit_IsRefused()
	{
		Assert.Throws<ArgumentException>(() => SshWindowsLaunch.CommandLine(PROCESSOR, new string('a', 32767)));
	}

	// A batch file would be read by the command processor's rules, which the quoting here is not made for.
	[Theory]
	[InlineData(@"C:\shell.bat")]
	[InlineData(@"C:\shell.CMD")]
	[InlineData("C:\\a\"b.exe")]
	[Trait("Case", "TC-TERMINAL-017")]
	public void BatchFileOrQuotedPath_IsNoShell(string shell)
	{
		Assert.Throws<IOException>(() => SshWindowsLaunch.CommandLine(shell, "x"));
	}

	[Fact]
	[Trait("Case", "TC-TERMINAL-010")]
	public void EnvironmentBlock_IsSortedWithoutCaseAndLaterWins()
	{
		string block = SshWindowsLaunch.EnvironmentBlock([new("b", "2"), new("PATH", "old"), new("A", "1"), new("Path", "new")]);

		Assert.Equal("A=1\0b=2\0PATH=new\0\0", block);
	}

	[Fact]
	[Trait("Case", "TC-TERMINAL-010")]
	public void EnvironmentBlock_LeavesOutWhatWouldSetAnotherVariable()
	{
		string block = SshWindowsLaunch.EnvironmentBlock([new("", "1"), new("A=B", "2"), new("C\0D", "3"), new("E", "4\0F=5")]);

		Assert.Equal("\0\0", block);
	}
}
