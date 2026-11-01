// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Linux;

/// <summary>
/// Tests of how the Linux platform words the commands it sends: the quoting of every value, and the shape of the <c>sh -c</c> command line, so that the login shell
/// (POSIX shells, and fish) reads the paths exactly as they are and never interprets the scripts.
/// </summary>
/// <remarks>
/// A real POSIX shell runs the same command lines in <c>LinuxFileScriptShellTests</c>. fish and csh are not available to the tests: the invariants below
/// (no backslash and no quote inside a single-quoted segment) are what makes the wire form mean the same to fish as to sh, and were reasoned about, not run against fish.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LinuxShellQuoteTests
{
	/// <summary>The values the shell must hand back unchanged: spaces, quotes, backslashes in every position, substitutions, options, and glob and history characters.</summary>
	public static TheoryData<string> HostilePaths =>
	[
		"/var/tmp/backup.tgz",
		"/var/tmp/my file.bin",
		"/var/tmp/it's a file",
		"/var/tmp/'quoted'",
		"/var/tmp/'",
		"/var/tmp/back\\slash",
		"/var/tmp/two\\\\slashes",
		"/var/tmp/trailing\\",
		"\\",
		"\\'",
		"'\\",
		"/var/tmp/\\'\\\\'",
		"/var/tmp/$(reboot);x",
		"/var/tmp/`reboot`",
		"/var/tmp/${HOME}",
		"/var/tmp/a;b&c|d",
		"/var/tmp/*?[!x]",
		"/var/tmp/!history",
		"/var/tmp/#hash",
		"-rf",
		"/var/tmp/\"double\"",
		"/var/tmp/tab\there",
		string.Empty,
	];

	/// <summary>
	/// Verifies the quoting table: each value is one single-quoted word, with a quote and a backslash written outside the quotes.
	/// </summary>
	[Theory]
	[InlineData("/var/tmp/a.bin", "'/var/tmp/a.bin'")]
	[InlineData("", "''")]
	[InlineData("a b", "'a b'")]
	[InlineData("it's", "'it'\\''s'")]
	[InlineData("'", "''\\'''")]
	[InlineData("a\\b", "'a'\\\\'b'")]
	[InlineData("\\", "''\\\\''")]
	[InlineData("trailing\\", "'trailing'\\\\''")]
	[InlineData("\\\\", "''\\\\''\\\\''")]
	[InlineData("\\'", "''\\\\''\\'''")]
	[InlineData("$(reboot); rm -rf /", "'$(reboot); rm -rf /'")]
	[InlineData("`id`", "'`id`'")]
	[InlineData("!x", "'!x'")]
	public void ShellQuote_WithAValue_ReturnsTheSingleQuotedWordWithQuotesAndBackslashesOutsideTheQuotes(string value, string expected)
	{
		// Act
		string quoted = LinuxFileTransferCommandSet.ShellQuote(value);

		// Assert
		Assert.Equal(expected, quoted);
	}

	/// <summary>
	/// Verifies that no backslash and no quote is ever inside a single-quoted segment of a quoted value, which is why fish (where <c>\'</c> and <c>\\</c> mean something
	/// inside single quotes) reads the word the way a POSIX shell does, and that the word splits back into exactly the value.
	/// </summary>
	[Theory]
	[MemberData(nameof(HostilePaths))]
	public void ShellQuote_WithHostileValues_LeavesNoBackslashInsideAQuotedSegmentAndRoundTrips(string value)
	{
		// Act
		string quoted = LinuxFileTransferCommandSet.ShellQuote(value);

		// Assert
		AssertNoBackslashInsideQuotes(quoted);
		Assert.Equal([value], ScriptedLinuxFileDevice.Words(quoted));
	}

	/// <summary>
	/// Verifies the command line for hostile paths: it is <c>sh -c</c>, the fixed script, the script name, and the paths, each a separate word; the paths are never part of the
	/// script; no backslash is inside a quoted segment; and the words read back exactly.
	/// </summary>
	[Theory]
	[MemberData(nameof(HostilePaths))]
	public void ShellCommand_WithHostilePaths_SendsTheScriptAndEachPathAsSeparateWords(string path)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(path);

		// Act
		string command = LinuxFileTransferCommandSet.ShellCommand(LinuxFileTransferCommandSet.MODE_SCRIPT, "/var/tmp/.nettiller-t0k.part", path);

		// Assert
		AssertNoBackslashInsideQuotes(command);
		Assert.Equal(["sh", "-c", LinuxFileTransferCommandSet.MODE_SCRIPT, "nettiller", "/var/tmp/.nettiller-t0k.part", path], ScriptedLinuxFileDevice.Words(command));
		if (path.Length > 3)
		{
			Assert.DoesNotContain(path, LinuxFileTransferCommandSet.MODE_SCRIPT, StringComparison.Ordinal);
		}
	}

	/// <summary>
	/// Verifies that every command builder wraps its own script and passes its paths in order.
	/// </summary>
	[Fact]
	public void CommandBuilders_WrapTheirOwnScriptAndPassThePathsInOrder()
	{
		// Act & Assert
		Assert.Equal(["sh", "-c", LinuxFileTransferCommandSet.EXISTS_SCRIPT, "nettiller", "/a b"], ScriptedLinuxFileDevice.Words(LinuxFileTransferCommandSet.ExistsCommand("/a b")));
		Assert.Equal(["sh", "-c", LinuxFileTransferCommandSet.MODE_SCRIPT, "nettiller", "/s", "/d"], ScriptedLinuxFileDevice.Words(LinuxFileTransferCommandSet.ModeCommand("/s", "/d")));
		Assert.Equal(["sh", "-c", LinuxFileTransferCommandSet.STAGE_SCRIPT, "nettiller", "/v/.nettiller-t.part"], ScriptedLinuxFileDevice.Words(LinuxFileTransferCommandSet.StageCommand("/v/.nettiller-t.part")));
		Assert.Equal(
			["sh", "-c", LinuxFileTransferCommandSet.MOVE_SCRIPT, "nettiller", "/v/.nettiller-t.part/upload", "/d", "/v/.nettiller-t.part"],
			ScriptedLinuxFileDevice.Words(LinuxFileTransferCommandSet.MoveCommand("/v/.nettiller-t.part/upload", "/d")));
		Assert.Equal(["sh", "-c", LinuxFileTransferCommandSet.DELETE_SCRIPT, "nettiller", "/x"], ScriptedLinuxFileDevice.Words(LinuxFileTransferCommandSet.DeleteCommand("/x")));
		Assert.Equal(
			["sh", "-c", LinuxFileTransferCommandSet.DELETE_STAGED_SCRIPT, "nettiller", "/v/.nettiller-t.part/upload", "/v/.nettiller-t.part"],
			ScriptedLinuxFileDevice.Words(LinuxFileTransferCommandSet.DeleteStagedCommand("/v/.nettiller-t.part/upload")));
	}

	/// <summary>
	/// Verifies the properties of the fixed scripts that the quoting relies on: none holds a single quote or a backslash (so the wire form is one literal word for every
	/// shell), none is longer than a command line the terminal echoes without wrapping, and none spells a marker in one piece (so the echo of the command is never taken for the answer).
	/// </summary>
	[Theory]
	[InlineData(LinuxFileTransferCommandSet.EXISTS_SCRIPT)]
	[InlineData(LinuxFileTransferCommandSet.STAGE_SCRIPT)]
	[InlineData(LinuxFileTransferCommandSet.MODE_SCRIPT)]
	[InlineData(LinuxFileTransferCommandSet.MOVE_SCRIPT)]
	[InlineData(LinuxFileTransferCommandSet.DELETE_SCRIPT)]
	[InlineData(LinuxFileTransferCommandSet.DELETE_STAGED_SCRIPT)]
	public void Scripts_HoldNoQuoteNoBackslashNoWholeMarkerAndStayShort(string script)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(script);

		// Assert
		Assert.DoesNotContain("'", script, StringComparison.Ordinal);
		Assert.DoesNotContain("\\", script, StringComparison.Ordinal);
		Assert.DoesNotContain("\n", script, StringComparison.Ordinal);
		Assert.DoesNotContain("NETTILLER_EXISTS", script, StringComparison.Ordinal);
		Assert.DoesNotContain("NETTILLER_ABSENT", script, StringComparison.Ordinal);
		Assert.DoesNotContain("NETTILLER_MOVED", script, StringComparison.Ordinal);
		Assert.DoesNotContain("NETTILLER_STAGED", script, StringComparison.Ordinal);
		Assert.DoesNotContain("NETTILLER_MODE_", script, StringComparison.Ordinal);

		// The terminal has 511 columns (SshShellTransport.TERMINAL_COLUMNS); a command line longer than that would be redrawn by the shell in the middle of the echo.
		Assert.True(script.Length <= 300, $"The script is {script.Length} characters long.");
	}

	private static void AssertNoBackslashInsideQuotes(string command)
	{
		// A backslash outside quotes escapes the character after it (the quote of '\'' and the backslash of '\\'), which does not open or close a segment.
		bool inQuote = false;
		for (int i = 0; i < command.Length; i++)
		{
			char c = command[i];
			if (inQuote)
			{
				if (c == '\\')
				{
					Assert.Fail($"A backslash sits inside a single-quoted segment of: {command}");
				}

				inQuote = c != '\'';
			}
			else if (c == '\\')
			{
				i++;
			}
			else if (c == '\'')
			{
				inQuote = true;
			}
		}

		Assert.False(inQuote, $"A quote is left open in: {command}");
	}
}
