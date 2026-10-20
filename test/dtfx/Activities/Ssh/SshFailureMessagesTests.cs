// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Activities.Ssh.Internal;

/// <summary>
/// Tests <see cref="SshFailureMessages"/>: a persisted failure message identifies the host and exit status but
/// never carries the command line.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SshFailureMessagesTests
{
	private const string MARKER = "SECRET_MARKER_123";
	private const string HOST = "ssh.example.com";

	[Fact]
	public void CommandFailed_NonZeroExit_NamesHostAndStatusButNotCommand()
	{
		SshCommandResultV1 result = new("echo " + MARKER, ExitStatus: 3);

		string message = SshFailureMessages.CommandFailed(HOST, result, includeStandardError: false);

		Assert.DoesNotContain(MARKER, message, StringComparison.Ordinal);
		Assert.DoesNotContain("echo", message, StringComparison.Ordinal);
		Assert.Contains(HOST, message, StringComparison.Ordinal);
		Assert.Contains("3", message, StringComparison.Ordinal);
	}

	[Fact]
	public void CommandFailed_Signal_NamesSignalButNotCommand()
	{
		SshCommandResultV1 result = new("echo " + MARKER, ExitStatus: null, ExitSignal: "KILL");

		string message = SshFailureMessages.CommandFailed(HOST, result, includeStandardError: false);

		Assert.DoesNotContain(MARKER, message, StringComparison.Ordinal);
		Assert.Contains("KILL", message, StringComparison.Ordinal);
	}

	[Fact]
	public void CommandFailed_StandardErrorOptedIn_AppendsErrorOnly()
	{
		SshCommandResultV1 result = new("echo " + MARKER, ExitStatus: 1, Error: "boom");

		string message = SshFailureMessages.CommandFailed(HOST, result, includeStandardError: true);

		Assert.Contains("Standard error: boom", message, StringComparison.Ordinal);
		Assert.DoesNotContain(MARKER, message, StringComparison.Ordinal);
	}

	[Fact]
	public void ScriptFailed_FailedCommand_NamesPositionAndStatusButNotCommand()
	{
		SshCommandResultV1 failure = new("echo " + MARKER, ExitStatus: 2);

		string message = SshFailureMessages.ScriptFailed(HOST, failure, commandNumber: 4);

		Assert.DoesNotContain(MARKER, message, StringComparison.Ordinal);
		Assert.Contains(HOST, message, StringComparison.Ordinal);
		Assert.Contains("4", message, StringComparison.Ordinal);
		Assert.Contains("2", message, StringComparison.Ordinal);
	}

	[Fact]
	public void ScriptFailed_NoResult_ReportsIncompleteScript()
	{
		string message = SshFailureMessages.ScriptFailed(HOST, firstFailure: null, commandNumber: 0);

		Assert.Contains("did not complete", message, StringComparison.Ordinal);
	}
}
