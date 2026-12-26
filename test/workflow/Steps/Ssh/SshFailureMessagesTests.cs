// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ssh.Internal;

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

	[Fact]
	public void ScriptFailed_CommandWithoutAStatus_SaysSo()
	{
		SshCommandResultV1 failure = new("echo " + MARKER, ExitStatus: null, ExitSignal: "KILL");

		string message = SshFailureMessages.ScriptFailed(HOST, failure, commandNumber: 1);

		Assert.Equal($"Script execution failed on host '{HOST}': command 1 exited with status null.", message);
	}

	[Fact]
	public void CommandFailed_OptedInWithoutStandardError_AppendsNothing()
	{
		SshCommandResultV1 result = new("echo " + MARKER, ExitStatus: 1, Error: string.Empty);

		string message = SshFailureMessages.CommandFailed(HOST, result, includeStandardError: true);

		Assert.Equal($"Command on host '{HOST}' exited with status 1.", message);
	}

	[Fact]
	public void LocalPathRejected_UnresolvableLink_NamesTheComponent()
	{
		ConfinedPathException refusal = new(ConfinedPathReason.UnresolvableLink, "/data/junction");

		string message = SshFailureMessages.LocalPathRejected("/data/junction/file.txt", refusal);

		Assert.Equal(
			"LocalPath '/data/junction/file.txt' is not allowed: '/data/junction' is a reparse point this provider cannot resolve.",
			message);
	}
}
