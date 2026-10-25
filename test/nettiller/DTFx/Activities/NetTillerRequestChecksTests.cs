// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx.Activities.Internal;

namespace GoldBull.NetTiller.DTFx.Activities;

/// <summary>
/// Unit tests of what the command and configuration activities refuse before a session is opened: a negative timeout, a control character in a
/// command line, a request pattern that is not a valid regular expression, and a pattern that Core could not evaluate in time. Each is a
/// non-retriable <c>Unsupported</c> failure, and none reaches the device.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class NetTillerRequestChecksTests
{
	private const string SECRET_COMMAND_TEXT = "S3cr3t-After-The-Line-Break";

	private static NetTillerActivityExecutor Executor(CapturingLogger? logger = null)
		=> TestHarness.Executor(logger: logger);

	private static NetTillerCommandActivities Commands(FakeNetTillerClient client, CapturingLogger? logger = null)
		=> new(client, new ClientDeviceRunner(client), Executor(logger), parser: null);

	private static NetTillerConfigActivities Configs(FakeNetTillerClient client, CapturingLogger? logger = null)
		=> new(client, new ClientDeviceRunner(client), Executor(logger));

	private static async Task<DurableTaskFailureException> ThrowsFailureAsync(Func<Task> action)
		=> await Assert.ThrowsAsync<DurableTaskFailureException>(action).ConfigureAwait(true);

	private static void AssertUnsupported(DurableTaskFailureException failure)
	{
		Assert.StartsWith("[NT:Unsupported] ", failure.Message, StringComparison.Ordinal);
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
	}

	#region Negative timeouts

	/// <summary>
	/// Verifies that a negative read timeout is refused for every activity that takes one, before a session is opened.
	/// </summary>
	/// <param name="milliseconds">The read timeout in milliseconds (-1 is <see cref="Timeout.InfiniteTimeSpan"/>).</param>
	[Theory]
	[InlineData(-1)]
	[InlineData(-30_000)]
	public async Task ReadTimeout_WhenNegative_IsRefusedByEveryActivityBeforeAnythingIsSent(int milliseconds)
	{
		// Arrange
		FakeNetTillerClient client = new();
		TimeSpan negative = TimeSpan.FromMilliseconds(milliseconds);

		// Act
		DurableTaskFailureException single = await ThrowsFailureAsync(() => Commands(client).SendCommandV2Async(new DeviceCommandRequestV2("show version") { ReadTimeout = negative })).ConfigureAwait(true);
		DurableTaskFailureException batch = await ThrowsFailureAsync(() => Commands(client).SendCommandsV2Async(new DeviceCommandBatchRequestV2(["show version"]) { ReadTimeout = negative })).ConfigureAwait(true);
		DurableTaskFailureException config = await ThrowsFailureAsync(() => Configs(client).SendConfigV2Async(new DeviceConfigRequestV2(["ntp server 10.0.0.1"]) { ReadTimeout = negative })).ConfigureAwait(true);

		// Assert
		foreach (DurableTaskFailureException failure in (DurableTaskFailureException[])[single, batch, config])
		{
			AssertUnsupported(failure);
			Assert.Equal("[NT:Unsupported] The read timeout must not be negative (zero means no limit).", failure.Message);
		}

		Assert.Empty(client.Commands);
		Assert.Empty(client.Configs);
	}

	/// <summary>
	/// Verifies that a zero read timeout (no limit, as in Core) is not a negative one and reaches the device.
	/// </summary>
	[Fact]
	public async Task ReadTimeout_WhenZero_IsAccepted()
	{
		// Arrange
		FakeNetTillerClient client = new();

		// Act
		await Commands(client).SendCommandV2Async(new DeviceCommandRequestV2("show version") { ReadTimeout = TimeSpan.Zero }).ConfigureAwait(true);
		await Configs(client).SendConfigV2Async(new DeviceConfigRequestV2(["ntp server 10.0.0.1"]) { ReadTimeout = TimeSpan.Zero }).ConfigureAwait(true);

		// Assert
		Assert.Equal(TimeSpan.Zero, Assert.Single(client.Commands).Options!.ReadTimeout);
		Assert.Equal(TimeSpan.Zero, Assert.Single(client.Configs).Options!.ReadTimeout);
	}

	#endregion

	#region Control characters

	/// <summary>
	/// Verifies that a command with an embedded line break or another control character is refused before anything is sent (it would run several
	/// commands), and that the failure never quotes the command.
	/// </summary>
	/// <param name="command">The command line.</param>
	[Theory]
	[InlineData("show version\nreload")]
	[InlineData("show version\r\nreload")]
	[InlineData("show version\rreload")]
	[InlineData("show\0version")]
	[InlineData("show \u001b[31mversion")]
	[InlineData("show version\u007f")]
	public async Task SendCommandV2Async_WithAControlCharacter_IsRefusedWithoutQuotingTheCommand(string command)
	{
		// Arrange
		FakeNetTillerClient client = new();

		// Act
		DurableTaskFailureException failure = await ThrowsFailureAsync(() => Commands(client).SendCommandV2Async(new DeviceCommandRequestV2(command + SECRET_COMMAND_TEXT))).ConfigureAwait(true);

		// Assert
		AssertUnsupported(failure);
		Assert.Contains("control character", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(SECRET_COMMAND_TEXT, failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("reload", failure.Message, StringComparison.Ordinal);
		Assert.Empty(client.Commands);
	}

	/// <summary>
	/// Verifies the characters that stay allowed, the rule Core applies: a tab inside the line, and a trailing carriage return or line feed.
	/// </summary>
	/// <param name="command">The command line.</param>
	[Theory]
	[InlineData("show\tversion")]
	[InlineData("show version\n")]
	[InlineData("show version\r\n")]
	[InlineData("show version\r\n\r\n")]
	public async Task SendCommandV2Async_WithATabOrATrailingLineBreak_IsSent(string command)
	{
		// Arrange
		FakeNetTillerClient client = new();

		// Act
		await Commands(client).SendCommandV2Async(new DeviceCommandRequestV2(command)).ConfigureAwait(true);

		// Assert
		Assert.Equal(command, Assert.Single(client.Commands).Command);
	}

	/// <summary>
	/// Verifies that a batch names the position of the offending command, and sends nothing (not even the commands before it).
	/// </summary>
	[Fact]
	public async Task SendCommandsV2Async_WithAControlCharacterInOneCommand_NamesItsPositionAndSendsNothing()
	{
		// Arrange
		FakeNetTillerClient client = new();

		// Act
		DurableTaskFailureException failure = await ThrowsFailureAsync(() => Commands(client).SendCommandsV2Async(new DeviceCommandBatchRequestV2(["show clock", $"show version\nreload {SECRET_COMMAND_TEXT}"]))).ConfigureAwait(true);

		// Assert
		AssertUnsupported(failure);
		Assert.Contains("command #1", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(SECRET_COMMAND_TEXT, failure.Message, StringComparison.Ordinal);
		Assert.Empty(client.Commands);
	}

	/// <summary>
	/// Verifies that configuration lines, rollback lines, and the guard command are held to the same rule, and that each failure names which one.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_WithAControlCharacterInALine_IsRefusedAndNamesTheKindOfLine()
	{
		// Arrange
		FakeNetTillerClient client = new();
		NetTillerConfigActivities activities = Configs(client);

		// Act
		DurableTaskFailureException line = await ThrowsFailureAsync(() => activities.SendConfigV2Async(new DeviceConfigRequestV2(["a", "b\nc"]))).ConfigureAwait(true);
		DurableTaskFailureException rollback = await ThrowsFailureAsync(() => activities.SendConfigV2Async(new DeviceConfigRequestV2(["a"]) { RollbackCommands = ["x\0y"] })).ConfigureAwait(true);
		DurableTaskFailureException guard = await ThrowsFailureAsync(() => activities.SendConfigV2Async(new DeviceConfigRequestV2(["a"]) { Guard = new DeviceConfigGuardV2("show run\nreload") })).ConfigureAwait(true);

		// Assert
		Assert.Contains("configuration line #1", line.Message, StringComparison.Ordinal);
		Assert.Contains("rollback line #0", rollback.Message, StringComparison.Ordinal);
		Assert.Contains("guard command", guard.Message, StringComparison.Ordinal);
		Assert.All((DurableTaskFailureException[])[line, rollback, guard], AssertUnsupported);
		Assert.Empty(client.Configs);
		Assert.Empty(client.Commands);
	}

	private static bool Throws<TException>(Action action)
		where TException : Exception
	{
		try
		{
			action();
			return false;
		}
		catch (TException)
		{
			return true;
		}
	}

	#endregion

	#region Request patterns

	/// <summary>
	/// Verifies that an invalid <c>ErrorPattern</c> or <c>ExpectPattern</c> of a command is refused before a session is opened, that the failure does
	/// not quote the pattern, and that it is one Warning line without an exception (not an Error with a stack trace).
	/// </summary>
	/// <param name="which">The pattern that is invalid.</param>
	[Theory]
	[InlineData("error")]
	[InlineData("expect")]
	public async Task SendCommandV2Async_WithAnInvalidPattern_IsRefusedBeforeConnectingAndLoggedOnce(string which)
	{
		// Arrange
		CapturingLogger logger = new();
		FakeNetTillerClient client = new();
		DeviceCommandRequestV2 request = new("show version")
		{
			ErrorPattern = which == "error" ? "S3cr3t-Pattern(" : null,
			ExpectPattern = which == "expect" ? "S3cr3t-Pattern(" : null,
		};

		// Act
		DurableTaskFailureException failure = await ThrowsFailureAsync(() => Commands(client, logger).SendCommandV2Async(request)).ConfigureAwait(true);

		// Assert
		Assert.Equal($"[NT:Unsupported] The {which} pattern is not a valid regular expression.", failure.Message);
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
		Assert.Empty(client.Commands);
		CapturedLog entry = Assert.Single(logger.Entries);
		Assert.Equal(LogLevel.Warning, entry.Level);
		Assert.Null(entry.Exception);
		Assert.Contains("Code=Unsupported", entry.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("S3cr3t-Pattern", logger.AllText, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a batch checks its error pattern before it opens the session, so no command runs on a device for a pattern that cannot work.
	/// </summary>
	[Fact]
	public async Task SendCommandsV2Async_WithAnInvalidErrorPattern_IsRefusedBeforeAnyCommandRuns()
	{
		// Arrange
		FakeNetTillerClient client = new();

		// Act
		DurableTaskFailureException failure = await ThrowsFailureAsync(() => Commands(client).SendCommandsV2Async(new DeviceCommandBatchRequestV2(["show clock", "show version"]) { ErrorPattern = "(" })).ConfigureAwait(true);

		// Assert
		Assert.Equal("[NT:Unsupported] The error pattern is not a valid regular expression.", failure.Message);
		Assert.Empty(client.Commands);
	}

	/// <summary>
	/// Verifies that a configuration push refuses an invalid error pattern or guard pattern before the session opens: the guard command does not run
	/// and no line is sent (Core would otherwise discover the pattern after configuration mode was entered).
	/// </summary>
	/// <param name="which">Which pattern is invalid.</param>
	/// <param name="expectedDescription">The description the failure names.</param>
	[Theory]
	[InlineData("error", "error")]
	[InlineData("skip", "guard skip")]
	[InlineData("require", "guard requirement")]
	public async Task SendConfigV2Async_WithAnInvalidPattern_IsRefusedBeforeTheGuardOrAnyLineRuns(string which, string expectedDescription)
	{
		// Arrange
		CapturingLogger logger = new();
		FakeNetTillerClient client = new();
		DeviceConfigRequestV2 request = new(["ntp server 10.0.0.1"])
		{
			ErrorPattern = which == "error" ? "[" : null,
			Guard = new DeviceConfigGuardV2("show run", which == "skip" ? "(" : null, which == "require" ? "(" : null),
		};

		// Act
		DurableTaskFailureException failure = await ThrowsFailureAsync(() => Configs(client, logger).SendConfigV2Async(request)).ConfigureAwait(true);

		// Assert
		Assert.Equal($"[NT:Unsupported] The {expectedDescription} pattern is not a valid regular expression.", failure.Message);
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
		Assert.Empty(client.Commands);
		Assert.Empty(client.Configs);
		Assert.Equal(LogLevel.Warning, Assert.Single(logger.Entries).Level);
	}

	/// <summary>
	/// Verifies that a regular expression that times out inside Core while it judges the output with the REQUEST's error pattern is a non-retriable
	/// <c>Unsupported</c> failure with a fixed message, one Warning line, and no rollback (the rollback would evaluate the same pattern again). The lines had
	/// been written, so the failure says in its reason that the device may hold part of the change, and that the rollback was not run and why.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_WhenCoreTimesOutOnTheRequestsErrorPattern_IsUnsupportedWithoutARollback()
	{
		// Arrange
		CapturingLogger logger = new();
		FakeNetTillerClient client = new()
		{
			OnSendConfig = (_, _, _) => throw new DeviceReadException("Regular expression evaluation timed out.", new RegexMatchTimeoutException("input", "(a+)+$", TimeSpan.FromSeconds(5))),
		};

		// Act
		DurableTaskFailureException failure = await ThrowsFailureAsync(() => Configs(client, logger).SendConfigV2Async(new DeviceConfigRequestV2(["ntp server 10.0.0.1"]) { ErrorPattern = "(a+)+$", RollbackCommands = ["no ntp server 10.0.0.1"] })).ConfigureAwait(true);

		// Assert
		Assert.Equal(
			$"[NT:Unsupported] [NT:Rollback=Unknown] [NT:Partial=Yes] {NetTillerFailureMapper.REGEX_TIMEOUT_MESSAGE} The rollback commands were not run, because they use the same error pattern. Configuration lines had been accepted, so the device may hold part of the change. Read its configuration to verify it.",
			failure.Message);
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
		Assert.True(NetTillerFailure.IsPartiallyApplied(failure));
		Assert.Equal(NetTillerRollbackOutcome.Unknown, NetTillerFailure.GetRollbackOutcome(failure));
		Assert.Single(client.Configs);
		CapturedLog entry = Assert.Single(logger.Entries);
		Assert.Equal(LogLevel.Warning, entry.Level);
		Assert.Null(entry.Exception);
		Assert.Contains("Code=Unsupported", entry.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the same timeout before any line was written leaves the device untouched: the failure is the same code and message, and it does not
	/// claim a partial change.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_WhenTheRequestsErrorPatternTimesOutBeforeAnyLine_DoesNotClaimAPartialChange()
	{
		// Arrange
		FakeNetTillerClient client = new()
		{
			OnSendConfig = (_, _, _) => throw new DeviceReadException("Regular expression evaluation timed out.", new RegexMatchTimeoutException("input", "(a+)+$", TimeSpan.FromSeconds(5))),
			LinesSentFor = static (_, _) => 0,
		};

		// Act
		DurableTaskFailureException failure = await ThrowsFailureAsync(() => Configs(client).SendConfigV2Async(new DeviceConfigRequestV2(["ntp server 10.0.0.1"]) { ErrorPattern = "(a+)+$" })).ConfigureAwait(true);

		// Assert
		Assert.Equal($"[NT:Unsupported] {NetTillerFailureMapper.REGEX_TIMEOUT_MESSAGE}", failure.Message);
		Assert.False(NetTillerFailure.IsPartiallyApplied(failure));
	}

	/// <summary>
	/// Verifies that a regular expression that times out on a pattern of the DRIVER while the request supplied none (the platform's default error pattern is
	/// in use) is not the request's fault: it is not <c>Unsupported</c>, the message does not tell the caller to simplify a pattern they never wrote, and the
	/// rollback runs like it does after any read failure.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_WhenCoreTimesOutOnADriverPattern_IsAnOrdinaryReadFailureAndRollsBack()
	{
		// Arrange
		int call = 0;
		FakeNetTillerClient client = new()
		{
			OnSendConfig = (_, _, _) => ++call == 1
				? throw new DeviceReadException("Regular expression evaluation timed out.", new RegexMatchTimeoutException("input", "^% (Invalid|Ambiguous)(.*)+$", TimeSpan.FromSeconds(5)))
				: Task.FromResult(new ConfigResult { Output = "ok" }),
		};

		// Act
		DurableTaskFailureException failure = await ThrowsFailureAsync(() => Configs(client).SendConfigV2Async(new DeviceConfigRequestV2(["ntp server 10.0.0.1"]) { RollbackCommands = ["no ntp server 10.0.0.1"] })).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:ReadFailed] [NT:Rollback=RolledBack] ", failure.Message, StringComparison.Ordinal);
		Assert.Contains(NetTillerFailureMapper.DRIVER_REGEX_TIMEOUT_MESSAGE, failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("simplify", failure.Message, StringComparison.OrdinalIgnoreCase);
		Assert.False(NetTillerFailure.IsNonRetriable(failure));
		Assert.Equal(2, client.Configs.Count);
	}

	/// <summary>
	/// Verifies that a timeout of a pattern that is not the request's own (another pattern than the one the request supplied) is not blamed on the request
	/// even when the request supplied an error pattern.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_WhenCoreTimesOutOnAnotherPatternThanTheRequests_IsNotUnsupported()
	{
		// Arrange
		FakeNetTillerClient client = new()
		{
			OnSendConfig = (_, _, _) => throw new DeviceReadException("Regular expression evaluation timed out.", new RegexMatchTimeoutException("input", "some-driver-pattern.*", TimeSpan.FromSeconds(5))),
		};

		// Act
		DurableTaskFailureException failure = await ThrowsFailureAsync(() => Configs(client).SendConfigV2Async(new DeviceConfigRequestV2(["ntp server 10.0.0.1"]) { ErrorPattern = "^ERR" })).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:ReadFailed] ", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the same timeout while the rollback runs (it sends the request's error pattern too) is reported next to the original failure with the
	/// fixed request message, not with the driver message, and does not mask the original failure.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_WhenTheRollbackTimesOutOnTheRequestsErrorPattern_ReportsItInTheRollbackError()
	{
		// Arrange
		int call = 0;
		FakeNetTillerClient client = new()
		{
			OnSendConfig = (_, _, _) => ++call == 1
				? Task.FromResult(new ConfigResult { Output = "% Invalid", ErrorDetected = true, ErrorLine = "description uplink" })
				: throw new DeviceReadException("Regular expression evaluation timed out.", new RegexMatchTimeoutException("input", "^ERR", TimeSpan.FromSeconds(5))),
		};

		// Act
		DeviceConfigResultV2 result = await Configs(client).SendConfigV2Async(new DeviceConfigRequestV2(["interface Gi0/1", "description uplink"]) { ErrorPattern = "^ERR", RollbackCommands = ["no description"] }).ConfigureAwait(true);

		// Assert
		Assert.True(result.ErrorDetected);
		Assert.True(result.RollbackAttempted);
		Assert.False(result.RolledBack);
		Assert.Equal(NetTillerFailureMapper.REGEX_TIMEOUT_MESSAGE, result.RollbackError);
	}

	/// <summary>
	/// Verifies that the same timeout while a command's expect pattern is evaluated is <c>Unsupported</c> too, and never a retriable failure: the pattern the
	/// request supplied is the one that ran, with or without the <c>.*$</c> that Core appends to strip the echo from the first line.
	/// </summary>
	/// <param name="evaluatedPattern">The pattern the timeout exception names.</param>
	[Theory]
	[InlineData("(a+)+$")]
	[InlineData("(a+)+$.*$")]
	public async Task SendCommandV2Async_WhenCoreTimesOutOnTheRequestsExpectPattern_IsUnsupported(string evaluatedPattern)
	{
		// Arrange
		FakeNetTillerClient client = new()
		{
			OnSendCommand = (_, _, _) => throw new DeviceReadException("Regular expression evaluation timed out.", new RegexMatchTimeoutException("input", evaluatedPattern, TimeSpan.FromSeconds(5))),
		};

		// Act
		DurableTaskFailureException failure = await ThrowsFailureAsync(() => Commands(client).SendCommandV2Async(new DeviceCommandRequestV2("show version") { ExpectPattern = "(a+)+$" })).ConfigureAwait(true);

		// Assert
		AssertUnsupported(failure);
		Assert.Equal($"[NT:Unsupported] {NetTillerFailureMapper.REGEX_TIMEOUT_MESSAGE}", failure.Message);
	}

	/// <summary>
	/// Verifies that a timeout of the prompt pattern (a command sent without an expect pattern waits for the prompt) is not blamed on the request.
	/// </summary>
	[Fact]
	public async Task SendCommandV2Async_WhenCoreTimesOutOnThePromptPattern_IsNotUnsupported()
	{
		// Arrange
		FakeNetTillerClient client = new()
		{
			OnSendCommand = (_, _, _) => throw new DeviceReadException("Regular expression evaluation timed out.", new RegexMatchTimeoutException("input", "r1\\#", TimeSpan.FromSeconds(5))),
		};

		// Act
		DurableTaskFailureException failure = await ThrowsFailureAsync(() => Commands(client).SendCommandV2Async(new DeviceCommandRequestV2("show version"))).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:ReadFailed] ", failure.Message, StringComparison.Ordinal);
		Assert.Contains(NetTillerFailureMapper.DRIVER_REGEX_TIMEOUT_MESSAGE, failure.Message, StringComparison.Ordinal);
		Assert.False(NetTillerFailure.IsNonRetriable(failure));
	}

	/// <summary>
	/// Verifies that a driver pattern timeout that Core reports as not retriable, because a line had been sent, is the non-retriable pattern timeout code, with the rollback token of the push.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_WhenADriverPatternTimeoutIsNotRetriable_IsPatternTimeoutAndIsNotRetried()
	{
		// Arrange
		int call = 0;
		FakeNetTillerClient client = new()
		{
			OnSendConfig = (_, _, _) => ++call == 1
				? throw new DeviceReadException("Regular expression evaluation timed out.", new RegexMatchTimeoutException("input", "^% (Invalid|Ambiguous)(.*)+$", TimeSpan.FromSeconds(5))) { IsRetriable = false }
				: Task.FromResult(new ConfigResult { Output = "ok" }),
		};

		// Act
		DurableTaskFailureException failure = await ThrowsFailureAsync(() => Configs(client).SendConfigV2Async(new DeviceConfigRequestV2(["ntp server 10.0.0.1"]) { RollbackCommands = ["no ntp server 10.0.0.1"] })).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:PatternTimeout] [NT:Rollback=RolledBack] ", failure.Message, StringComparison.Ordinal);
		Assert.Contains(NetTillerFailureMapper.DRIVER_REGEX_TIMEOUT_MESSAGE, failure.Message, StringComparison.Ordinal);
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
	}

	/// <summary>
	/// Verifies that a pattern that runs out of match time on the guard read of a push is an ordinary read failure that a retry policy repeats: the guard is declared as a read and nothing has been applied. The fake answers as the library does, which keeps such a failure retriable only for a command declared as reading.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_WhenTheGuardReadRunsOutOfPatternTime_IsARetriableReadFailureAndNothingIsSent()
	{
		// Arrange
		FakeNetTillerClient client = new()
		{
			OnSendCommand = (_, _, options) => throw new DeviceReadException("Regular expression evaluation timed out.", new RegexMatchTimeoutException("input", "r1\\#", TimeSpan.FromSeconds(5))) { IsRetriable = options?.Intent == CommandIntent.ReadOnly },
		};

		// Act
		DurableTaskFailureException failure = await ThrowsFailureAsync(() => Configs(client).SendConfigV2Async(new DeviceConfigRequestV2(["ntp server 10.0.0.1"]) { Guard = new DeviceConfigGuardV2("show run | include ntp", SkipIfMatches: "ntp server 10.0.0.1") })).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:ReadFailed] ", failure.Message, StringComparison.Ordinal);
		Assert.Contains(NetTillerFailureMapper.DRIVER_REGEX_TIMEOUT_MESSAGE, failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("[NT:Rollback", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("[NT:Partial", failure.Message, StringComparison.Ordinal);
		Assert.False(NetTillerFailure.IsNonRetriable(failure));
		Assert.Empty(client.Configs);
	}

	/// <summary>
	/// Verifies that a rollback that fails after a pattern timeout on a line is judged on its own: the failure stays the one of the push, and its rollback token says that the rollback was sent and did not succeed.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_WhenTheRollbackAfterAPatternTimeoutFails_ReportsItSeparately()
	{
		// Arrange
		int call = 0;
		FakeNetTillerClient client = new()
		{
			OnSendConfig = (_, _, _) => ++call == 1
				? throw new DeviceReadException("Regular expression evaluation timed out.", new RegexMatchTimeoutException("input", "^% (Invalid|Ambiguous)(.*)+$", TimeSpan.FromSeconds(5))) { IsRetriable = false }
				: throw new DeviceReadTimeoutException("The rollback timed out."),
		};

		// Act
		DurableTaskFailureException failure = await ThrowsFailureAsync(() => Configs(client).SendConfigV2Async(new DeviceConfigRequestV2(["ntp server 10.0.0.1"]) { RollbackCommands = ["no ntp server 10.0.0.1"] })).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:PatternTimeout] [NT:Rollback=Failed] ", failure.Message, StringComparison.Ordinal);
		Assert.Equal(2, call);
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
	}

	/// <summary>
	/// Verifies that the same read failure of a command is not retried either.
	/// </summary>
	[Fact]
	public async Task SendCommandV2Async_WhenADriverPatternTimeoutIsNotRetriable_IsPatternTimeoutAndIsNotRetried()
	{
		// Arrange
		FakeNetTillerClient client = new()
		{
			OnSendCommand = (_, _, _) => throw new DeviceReadException("Regular expression evaluation timed out.", new RegexMatchTimeoutException("input", "r1\\#", TimeSpan.FromSeconds(5))) { IsRetriable = false },
		};

		// Act
		DurableTaskFailureException failure = await ThrowsFailureAsync(() => Commands(client).SendCommandV2Async(new DeviceCommandRequestV2("clear counters"))).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:PatternTimeout] ", failure.Message, StringComparison.Ordinal);
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
	}

	/// <summary>
	/// Verifies that a raw <see cref="RegexMatchTimeoutException"/> that escapes Core without its wrapper (a replace that is not wrapped) is recognized as the
	/// request's own when it names the request's pattern, instead of being read as a retriable timeout.
	/// </summary>
	[Fact]
	public async Task SendCommandV2Async_WhenARawRegexTimeoutNamesTheRequestsPattern_IsUnsupported()
	{
		// Arrange
		FakeNetTillerClient client = new()
		{
			OnSendCommand = (_, _, _) => throw new RegexMatchTimeoutException("input", "(a+)+$.*$", TimeSpan.FromSeconds(5)),
		};

		// Act
		DurableTaskFailureException failure = await ThrowsFailureAsync(() => Commands(client).SendCommandV2Async(new DeviceCommandRequestV2("show version") { ExpectPattern = "(a+)+$" })).ConfigureAwait(true);

		// Assert
		AssertUnsupported(failure);
	}

	/// <summary>
	/// Verifies that a read failure that is not a regular expression timeout keeps its classification: it is not swept into <c>Unsupported</c>.
	/// </summary>
	[Fact]
	public async Task SendCommandV2Async_WhenTheChannelClosed_IsReadFailedAndRetriable()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnSendCommand = (_, _, _) => throw new DeviceReadException("The channel was closed by the device.") };

		// Act
		DurableTaskFailureException failure = await ThrowsFailureAsync(() => Commands(client).SendCommandV2Async(new DeviceCommandRequestV2("show version"))).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:ReadFailed] ", failure.Message, StringComparison.Ordinal);
		Assert.False(NetTillerFailure.IsNonRetriable(failure));
	}

	#endregion
}
