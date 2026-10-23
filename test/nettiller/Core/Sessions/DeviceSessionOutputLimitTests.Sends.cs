// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// The part of <see cref="DeviceSessionOutputLimitTests"/> with the rows about the limit options (their bounds and defaults) and the limit on commands and configuration sends, which run on scripted VyOS and Cisco IOS devices.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class DeviceSessionOutputLimitTests
{
	/// <summary>
	/// Verifies that a limit below 1 is refused on the connection options and on the command options, also through a <c>with</c> expression.
	/// </summary>
	[Fact]
	public void MaxBufferedOutputLength_BelowOne_IsRejected()
	{
		// Act & Assert
		Assert.Throws<ArgumentOutOfRangeException>(() => new DeviceConnectionOptions { Host = "h", Port = 22, DeviceType = "generic", Transport = TransportDescriptor.ForSshLike(), MaxBufferedOutputLength = 0 });
		Assert.Throws<ArgumentOutOfRangeException>(() => new CommandOptions { MaxBufferedOutputLength = 0 });
		Assert.Throws<ArgumentOutOfRangeException>(() => new CommandOptions() with { MaxBufferedOutputLength = -5 });
	}

	/// <summary>
	/// Verifies the defaults: 16 Mi characters on the connection options and no override on the command options.
	/// </summary>
	[Fact]
	public void MaxBufferedOutputLength_Defaults_AreSixteenMebiCharactersAndNoOverride()
	{
		// Act
		DeviceConnectionOptions connection = new() { Host = "h", Port = 22, DeviceType = "generic", Transport = TransportDescriptor.ForSshLike() };

		// Assert
		Assert.Equal(16 * 1024 * 1024, connection.MaxBufferedOutputLength);
		Assert.Equal(connection.MaxBufferedOutputLength, new NetTillerOptions().MaxBufferedOutputLength);
		Assert.Null(new CommandOptions().MaxBufferedOutputLength);
	}

	/// <summary>
	/// Verifies that a limit failure after a confirmed commit is not an ordinary failure: the change is on the device, so it is reported as a commit whose later
	/// step failed (confirmed), with the limit failure inside, and a caller does not retry or roll it back blindly.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheLimitIsExceededAfterAConfirmedCommit_ReportsTheConfirmedCommit()
	{
		// Arrange: measure what the lines alone print, then allow exactly that (plus one character) so that only the commit output tips the sum over the limit.
		VyosScript measuring = new();
		await using (DeviceSession measure = await TestSessions.OpenAsync(measuring.Attach(_time), Options("vyos", 100_000)))
		{
			ConfigResult linesOnly = await measure.SendConfigAsync(["set system host-name edge1"], new ConfigOptions { ExitConfigMode = false }, Ct);
			VyosScript device = new();
			ScriptedDeviceTransport transport = device.Attach(_time);
			await using DeviceSession session = await TestSessions.OpenAsync(transport, Options("vyos", linesOnly.Output.Length + 1));

			// Act
			DeviceCommitOutcomeUnknownException failure = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(
				() => session.SendConfigAsync(["set system host-name edge1"], new ConfigOptions { CommitAfter = true, ExitConfigMode = false }, Ct));

			// Assert
			Assert.True(failure.CommitConfirmed);
			DeviceOutputLimitExceededException inner = Assert.IsType<DeviceOutputLimitExceededException>(failure.InnerException);
			Assert.Equal(linesOnly.Output.Length + 1, inner.Limit);
			Assert.Equal(["commit"], device.Commits);
			Assert.DoesNotContain("host-name", failure.Message, StringComparison.Ordinal);
		}
	}

	/// <summary>
	/// Verifies that a command whose output is longer than the connection limit fails, without quoting the output, and that the failure is not declared
	/// harmless for the shell state (the device may still be sending).
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenTheOutputExceedsTheConnectionLimit_ThrowsAndTheShellStateIsUnknown()
	{
		// Arrange
		(DeviceSession session, CiscoIosScript device) = await OpenIosAsync(300);
		await using DeviceSession scope = session;
		device.ShowOutputs["show run"] = [SECRET_MARKER, .. Enumerable.Repeat(new string('z', 60), 20)];

		// Act
		DeviceOutputLimitExceededException exception = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => session.SendCommandAsync("show run", null, Ct));
		session.NoteOperationFailure(exception);

		// Assert
		AssertFailureNamesTheLimitOnly(exception, 300);
		Assert.False(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that the per-command limit replaces the connection limit in both directions: it can fail a command early, and it can let one command
	/// exceed a small connection limit.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithACommandLimit_OverridesTheConnectionLimit()
	{
		// Arrange
		(DeviceSession session, CiscoIosScript device) = await OpenIosAsync(300);
		await using DeviceSession scope = session;
		device.ShowOutputs["show run"] = [.. Enumerable.Repeat(new string('z', 60), 20)];

		// Act
		CommandResult raised = await session.SendCommandAsync("show run", new CommandOptions { MaxBufferedOutputLength = 100_000 }, Ct);
		DeviceOutputLimitExceededException lowered = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => session.SendCommandAsync("show run", new CommandOptions { MaxBufferedOutputLength = 500 }, Ct));

		// Assert
		Assert.Equal(20, raised.Output.Split('\n').Length);
		Assert.Contains("500", lowered.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the output of a whole configuration send is bounded: every line's reply is within the limit, but the echoes, replies and prompts of
	/// many lines add up, so the send stops at the limit instead of collecting them without end, and the failure names the limit and none of the output.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheOutputOfManyLinesAddsUpBeyondTheLimit_ThrowsWithoutTheOutput()
	{
		// Arrange
		(DeviceSession session, _) = await OpenIosAsync(400);
		await using DeviceSession scope = session;
		string[] lines = [.. Enumerable.Range(1, 20).Select(static index => $"description {SECRET_MARKER}-{index}-{new string('d', 30)}")];

		// Act
		DeviceOutputLimitExceededException exception = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => session.SendConfigAsync(lines, null, Ct));
		session.NoteOperationFailure(exception);

		// Assert
		AssertFailureNamesTheLimitOnly(exception, 400);
		Assert.InRange(session.ConfigLinesSent, 1, 19);
		Assert.False(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies the same for the send without echo verification, which collects the output of all lines by quiet-period reads.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithoutEchoVerification_WhenTheOutputAddsUpBeyondTheLimit_Throws()
	{
		// Arrange
		(DeviceSession session, _) = await OpenIosAsync(400);
		await using DeviceSession scope = session;
		string[] lines = [.. Enumerable.Range(1, 20).Select(static index => $"description {SECRET_MARKER}-{index}-{new string('d', 30)}")];

		// Act
		DeviceOutputLimitExceededException exception = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(
			() => session.SendConfigAsync(lines, new ConfigOptions { VerifyCommandEcho = false, ErrorPattern = "% Invalid input" }, Ct));

		// Assert
		AssertFailureNamesTheLimitOnly(exception, 400);
	}

	/// <summary>
	/// Verifies that a send whose output stays within the limit is unaffected, and that the limit is a ceiling on the sum, not on a line.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheOutputStaysWithinTheLimit_Succeeds()
	{
		// Arrange
		(DeviceSession session, CiscoIosScript device) = await OpenIosAsync(100_000);
		await using DeviceSession scope = session;
		string[] lines = [.. Enumerable.Range(1, 20).Select(static index => $"description line-{index}")];

		// Act
		ConfigResult result = await session.SendConfigAsync(lines, null, Ct);

		// Assert
		Assert.Equal(lines, device.AppliedConfig);
		Assert.Equal(20, session.ConfigLinesSent);
		Assert.True(result.Output.Length < 100_000);
	}

	/// <summary>
	/// Verifies that a failure of the limit after lines were written says so: the message states how many lines were written and that the change may be applied,
	/// so it is not read as a failure that left the device untouched. It still names no line and none of the output.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheLimitIsExceededAfterLinesWereWritten_SaysHowManyLinesWereWritten()
	{
		// Arrange
		(DeviceSession session, _) = await OpenIosAsync(400);
		await using DeviceSession scope = session;
		string[] lines = [.. Enumerable.Range(1, 20).Select(static index => $"description {SECRET_MARKER}-{index}-{new string('d', 30)}")];

		// Act
		DeviceOutputLimitExceededException exception = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => session.SendConfigAsync(lines, null, Ct));

		// Assert
		AssertFailureNamesTheLimitOnly(exception, 400);
		Assert.True(session.ConfigLinesSent > 0);
		Assert.Contains($"{session.ConfigLinesSent} configuration line(s) had already been written", exception.Message, StringComparison.Ordinal);
		Assert.Contains("partly or fully applied", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a failure of the limit before any line was written (while entering configuration mode) does not claim that lines were written.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheLimitIsExceededBeforeTheFirstLine_DoesNotClaimThatLinesWereWritten()
	{
		// Arrange
		(DeviceSession session, _) = await OpenIosAsync(90);
		await using DeviceSession scope = session;

		// Act
		DeviceOutputLimitExceededException exception = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => session.SendConfigAsync(["hostname a"], null, Ct));

		// Assert
		AssertFailureNamesTheLimitOnly(exception, 90);
		Assert.Equal(0, session.ConfigLinesSent);
		Assert.DoesNotContain("had already been written", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the replies to leaving configuration mode and to saving are not added to the total that the limit bounds: a change that is complete and
	/// saved is not reported as a failed send because those replies tipped the sum (a caller that rolls back on a failure would undo a change that is saved).
	/// Each reply is still bounded on its own, like every read. Without this the send failed with the limit exception after the save had succeeded.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenOnlyTheRepliesToLeavingAndSavingTipTheLimit_ReturnsTheCompletedChange()
	{
		// Arrange: measure what the lines alone print, then allow exactly that plus one character.
		string[] lines = [.. Enumerable.Range(1, 3).Select(static index => $"description uplink-{index}-{new string('d', 20)}")];
		(DeviceSession measure, _) = await OpenIosAsync(100_000);
		ConfigResult linesOnly;
		await using (measure)
		{
			linesOnly = await measure.SendConfigAsync(lines, new ConfigOptions { ExitConfigMode = false }, Ct);
		}

		int limit = linesOnly.Output.Length + 1;
		(DeviceSession session, CiscoIosScript device) = await OpenIosAsync(limit);
		await using DeviceSession scope = session;

		// Act
		ConfigResult result = await session.SendConfigAsync(lines, new ConfigOptions { SaveAfter = true }, Ct);

		// Assert
		Assert.True(result.Saved);
		Assert.False(result.ErrorDetected);
		Assert.Equal(lines, device.AppliedConfig);
		Assert.Equal(lines.Length, session.ConfigLinesSent);
		Assert.True(result.Output.Length > limit, "The replies to leaving configuration mode and to the save were expected to make the output longer than the limit.");
	}

	/// <summary>
	/// Verifies that a per-command limit above the connection limit also lets a quiet-period send collect the output (the pauses of the read use the
	/// limit of the command, not the connection limit).
	/// </summary>
	[Fact]
	public async Task SendCommandTimingAsync_WithACommandLimitAboveTheConnectionLimit_CollectsTheOutput()
	{
		// Arrange
		(DeviceSession session, CiscoIosScript device) = await OpenIosAsync(100);
		await using DeviceSession scope = session;
		device.ShowOutputs["show run"] = [.. Enumerable.Repeat(new string('z', 60), 20)];

		// Act
		CommandResult result = await session.SendCommandAsync("show run", new CommandOptions { ReadUntilQuiet = true, MaxBufferedOutputLength = 100_000, StripPrompt = false }, Ct);

		// Assert
		Assert.Equal(20, result.Output.Split('\n').Count(line => line.StartsWith("zzzzzzzzzz", StringComparison.Ordinal)));
	}

	/// <summary>
	/// Verifies that the quiet-period send applies the per-command limit too.
	/// </summary>
	[Fact]
	public async Task SendCommandTimingAsync_WhenTheOutputExceedsTheCommandLimit_Throws()
	{
		// Arrange
		(DeviceSession session, CiscoIosScript device) = await OpenIosAsync(100_000);
		await using DeviceSession scope = session;
		device.ShowOutputs["show run"] = [SECRET_MARKER, .. Enumerable.Repeat(new string('z', 60), 20)];

		// Act
		DeviceOutputLimitExceededException exception = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => session.SendCommandAsync("show run", new CommandOptions { ReadUntilQuiet = true, MaxBufferedOutputLength = 300 }, Ct));

		// Assert
		AssertFailureNamesTheLimitOnly(exception, 300);
	}

	/// <summary>
	/// Verifies that the expansion of an insert-line sequence is measured against the limit of the command: a command limit above it collects the output, and the connection limit refuses it.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenAnInsertLineSequenceExpandsBeyondTheConnectionLimit_UsesTheLimitOfTheCommand()
	{
		// Arrange
		(DeviceSession session, CiscoIosScript device) = await OpenIosAsync(200);
		await using DeviceSession scope = session;
		session.StripEscapeSequences = true;
		device.ShowOutputs["show lines"] = ["\u001b[500L"];

		// Act
		CommandResult result = await session.SendCommandAsync("show lines", new CommandOptions { MaxBufferedOutputLength = 10_000 }, Ct);
		DeviceOutputLimitExceededException exception = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => session.SendCommandAsync("show lines", cancellationToken: Ct));

		// Assert
		Assert.True(result.Output.Length >= 500, "The inserted lines were expected in the output.");
		Assert.Equal(200, exception.Limit);
	}
}
