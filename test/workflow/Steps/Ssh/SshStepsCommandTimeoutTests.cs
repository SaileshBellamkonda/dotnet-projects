// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Steps.Ssh.Internal;

using Renci.SshNet.Common;

namespace GoldBull.Workflow.Steps.Ssh;

/// <summary>
/// Proves a timed-out command never repeats its command line, which can carry secrets. SSH.NET puts the whole command line
/// in the message of its timeout exception, and the step copies the message of a failure into the history and the log.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SshStepsCommandTimeoutTests
{
	private const string COMMAND = "curl -H 'Authorization: Bearer sk-LEAK-7f3a' https://internal.example.test";

	/// <summary>Verifies that the exception of a timed-out command names the host and the timeout only, and keeps no cause.</summary>
	/// <param name="commandNumber">The position of the command in a script, or <see langword="null"/> for a single command.</param>
	/// <param name="expected">The expected message.</param>
	[Theory]
	[InlineData(null, "Command on host 'ssh.example.test' timed out after 00:00:02.")]
	[InlineData(2, "Script execution failed on host 'ssh.example.test': command 2 timed out after 00:00:02.")]
	public async Task AwaitCommandAsync_CommandTimesOut_NeverRepeatsTheCommandLine(int? commandNumber, string expected)
	{
		SshOperationTimeoutException timeout = new($"Command '{COMMAND}' timed out. (CommandTimeout: 00:00:02).");

		Exception thrown = await Assert.ThrowsAnyAsync<Exception>(
			() => SshSteps.AwaitCommandAsync(Task.FromException(timeout), "ssh.example.test", TimeSpan.FromSeconds(2), commandNumber)).ConfigureAwait(true);

		Assert.DoesNotContain("sk-LEAK", thrown.ToString(), StringComparison.Ordinal);
		Assert.IsType<TimeoutException>(thrown);
		Assert.Equal(expected, thrown.Message);
		Assert.Null(thrown.InnerException);
	}

	/// <summary>Verifies that every other failure of a command is passed on as it is.</summary>
	[Fact]
	public async Task AwaitCommandAsync_CommandFailsOtherwise_PassesTheFailureOn()
	{
		SshConnectionException failure = new("closed");

		SshConnectionException thrown = await Assert.ThrowsAsync<SshConnectionException>(
			() => SshSteps.AwaitCommandAsync(Task.FromException(failure), "ssh.example.test", TimeSpan.FromSeconds(2), commandNumber: null)).ConfigureAwait(true);

		Assert.Same(failure, thrown);
	}
}
