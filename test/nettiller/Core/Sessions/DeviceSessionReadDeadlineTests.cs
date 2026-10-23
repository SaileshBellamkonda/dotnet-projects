// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the time limits of <see cref="DeviceSession.SendCommandAsync"/>: the one deadline that the echo and the prompt share in the read to the prompt, the quiet period and the overall limit of the timing
/// mode, the budget of output a reply may use, and what a timeout leaves of the session. All durations are fake time.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceSessionReadDeadlineTests
{
	private const string COMMAND = "show x";

	private static readonly TimeSpan _tolerance = TimeSpan.FromMilliseconds(500);

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	private async Task<(DeviceSession Session, ScriptedDeviceTransport Transport)> OpenAsync(int connectionSeconds = 0, int overrideSeconds = 0)
	{
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync(
			transport,
			TestSessions.Options(
				"cisco_ios",
				_time,
				readTimeout: connectionSeconds == 0 ? null : TimeSpan.FromSeconds(connectionSeconds),
				readTimeoutOverride: overrideSeconds == 0 ? null : TimeSpan.FromSeconds(overrideSeconds)));
		return (session, transport);
	}

	private static void Answer(ScriptedDeviceTransport transport, int echoAtMilliseconds, int promptAtMilliseconds) =>
		transport.On(
			COMMAND + "\n",
			[
				new ScriptChunk("show x\r\n", TimeSpan.FromMilliseconds(echoAtMilliseconds)),
				new ScriptChunk("out\r\nrouter#", TimeSpan.FromMilliseconds(promptAtMilliseconds)),
			]);

	private static void AssertSpent(TimeSpan expected, TimeSpan spent) => Assert.InRange(spent, expected, expected + _tolerance);

	#region The deadline shared by the echo and the prompt

	/// <summary>
	/// Verifies that the echo wait and the prompt wait share one deadline counted from the write, and that the echo wait alone never takes more than ten seconds: a reply in time returns, a prompt after the deadline
	/// fails at the deadline, and an echo after ten seconds fails at ten seconds with the failure about the echo.
	/// </summary>
	/// <param name="readTimeoutSeconds">The read timeout of the call, or zero for none.</param>
	/// <param name="echoAtMilliseconds">When the echo arrives.</param>
	/// <param name="promptAtMilliseconds">When the prompt arrives.</param>
	/// <param name="failureAtSeconds">When the call fails, or zero when it succeeds.</param>
	/// <param name="echoFailure">Whether the failure is about the echo.</param>
	[Theory]
	[InlineData(20, 8_000, 19_000, 0, false)]
	[InlineData(10, 0, 9_000, 0, false)]
	[InlineData(20, 8_000, 25_000, 20, false)]
	[InlineData(10, 9_990, 10_500, 10, false)]
	[InlineData(10, 0, 11_000, 10, false)]
	[InlineData(60, 12_000, 12_000, 10, true)]
	[InlineData(0, 12_000, 12_000, 10, true)]
	public async Task SendCommandAsync_WithAnEchoAndAPrompt_ReadsThemUnderOneDeadline(int readTimeoutSeconds, int echoAtMilliseconds, int promptAtMilliseconds, int failureAtSeconds, bool echoFailure)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync();
		await using DeviceSession scope = session;
		Answer(transport, echoAtMilliseconds, promptAtMilliseconds);
		CommandOptions options = new() { ReadTimeout = TimeSpan.FromSeconds(readTimeoutSeconds) };
		TimeSpan before = _time.Elapsed;

		// Act
		if (failureAtSeconds == 0)
		{
			CommandResult result = await session.SendCommandAsync(COMMAND, options, Ct);

			// Assert
			Assert.Equal("out", result.Output);
			Assert.True(_time.Elapsed - before <= TimeSpan.FromMilliseconds(promptAtMilliseconds) + _tolerance);
		}
		else
		{
			DeviceReadTimeoutException failure = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => session.SendCommandAsync(COMMAND, options, Ct));

			// Assert
			AssertSpent(TimeSpan.FromSeconds(failureAtSeconds), _time.Elapsed - before);
			if (echoFailure)
			{
				Assert.Contains("echo", failure.Message, StringComparison.OrdinalIgnoreCase);
			}
		}
	}

	/// <summary>
	/// Verifies that a read timeout of zero leaves the wait for the prompt without a limit: the call ends only when the clock of the test double runs out.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithNoReadTimeoutAndNoPrompt_WaitsWithoutALimit()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On(COMMAND + "\n", "show x\r\nout\r\n");
		TimeSpan before = _time.Elapsed;

		// Act
		_ = await Assert.ThrowsAnyAsync<Exception>(() => session.SendCommandAsync(COMMAND, new CommandOptions { ReadTimeout = TimeSpan.Zero }, Ct));

		// Assert
		Assert.True(_time.Elapsed - before > TimeSpan.FromHours(5));
	}

	#endregion

	#region The timing mode

	/// <summary>
	/// Verifies how long the timing mode waits after the last data: two seconds by default, a tenth of a second for a quiet period of zero, and the time asked for otherwise.
	/// </summary>
	/// <param name="quietMilliseconds">The quiet period in milliseconds, or minus one for the default.</param>
	/// <param name="expectedMilliseconds">The time between the data and the end of the read.</param>
	[Theory]
	[InlineData(-1, 2_000)]
	[InlineData(0, 100)]
	[InlineData(500, 500)]
	[InlineData(5_000, 5_000)]
	public async Task SendCommandAsync_InTimingMode_EndsAfterTheQuietPeriod(int quietMilliseconds, int expectedMilliseconds)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On(COMMAND + "\n", "alpha\r\n");
		CommandOptions options = quietMilliseconds < 0
			? new CommandOptions { ReadUntilQuiet = true }
			: new CommandOptions { ReadUntilQuiet = true, QuietPeriod = TimeSpan.FromMilliseconds(quietMilliseconds) };
		TimeSpan before = _time.Elapsed;

		// Act
		CommandResult result = await session.SendCommandAsync(COMMAND, options, Ct);

		// Assert
		Assert.Contains("alpha", result.Output, StringComparison.Ordinal);
		AssertSpent(TimeSpan.FromMilliseconds(expectedMilliseconds), _time.Elapsed - before);
	}

	/// <summary>
	/// Verifies how the timing mode treats a gap in the data: a gap shorter than the quiet period, and one that is exactly as long, keep the read going; a longer gap ends it before the late data.
	/// </summary>
	/// <param name="gapMilliseconds">The time between the two pieces of data.</param>
	/// <param name="includesLateData">Whether the second piece is part of the output.</param>
	[Theory]
	[InlineData(1_500, true)]
	[InlineData(2_000, true)]
	[InlineData(2_500, false)]
	public async Task SendCommandAsync_InTimingMode_KeepsReadingThroughAGapUpToTheQuietPeriod(int gapMilliseconds, bool includesLateData)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On(COMMAND + "\n", [new ScriptChunk("alpha\r\n"), new ScriptChunk("beta\r\n", TimeSpan.FromMilliseconds(gapMilliseconds))]);

		// Act
		CommandResult result = await session.SendCommandAsync(COMMAND, new CommandOptions { ReadUntilQuiet = true }, Ct);

		// Assert
		Assert.Contains("alpha", result.Output, StringComparison.Ordinal);
		Assert.Equal(includesLateData, result.Output.Contains("beta", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies the overall limit of the timing mode: data that keeps arriving does not extend it, and the call fails when it is reached, after 120 seconds by default and after the time asked for otherwise.
	/// </summary>
	/// <param name="readTimeoutSeconds">The read timeout of the call, or zero for the default.</param>
	/// <param name="expectedSeconds">When the call fails.</param>
	[Theory]
	[InlineData(0, 120)]
	[InlineData(30, 30)]
	public async Task SendCommandAsync_InTimingModeWithDataThatNeverStops_FailsAtTheOverallLimit(int readTimeoutSeconds, int expectedSeconds)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On(COMMAND + "\n", [.. Enumerable.Range(0, 300).Select(static second => new ScriptChunk("tick\r\n", TimeSpan.FromSeconds(second)))]);
		CommandOptions options = new() { ReadUntilQuiet = true, ReadTimeout = readTimeoutSeconds == 0 ? null : TimeSpan.FromSeconds(readTimeoutSeconds) };
		TimeSpan before = _time.Elapsed;

		// Act
		_ = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => session.SendCommandAsync(COMMAND, options, Ct));

		// Assert
		AssertSpent(TimeSpan.FromSeconds(expectedSeconds), _time.Elapsed - before);
	}

	/// <summary>
	/// Verifies where the overall limit of the timing mode comes from when the device sends nothing: the override of the connection, then the timeout of the call, then 120 seconds; the read timeout of the
	/// connection does not apply.
	/// </summary>
	/// <param name="connectionSeconds">The read timeout of the connection, or zero for the default.</param>
	/// <param name="callSeconds">The read timeout of the call, or zero for none.</param>
	/// <param name="overrideSeconds">The override of the connection, or zero for none.</param>
	/// <param name="expectedSeconds">When the call fails.</param>
	[Theory]
	[InlineData(0, 0, 0, 120)]
	[InlineData(4, 0, 0, 120)]
	[InlineData(4, 30, 0, 30)]
	[InlineData(0, 0, 7, 7)]
	[InlineData(0, 30, 7, 7)]
	public async Task SendCommandAsync_InTimingModeWithASilentDevice_FailsAtTheOverallLimit(int connectionSeconds, int callSeconds, int overrideSeconds, int expectedSeconds)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync(connectionSeconds, overrideSeconds);
		await using DeviceSession scope = session;
		transport.On(COMMAND + "\n", string.Empty);
		CommandOptions options = new() { ReadUntilQuiet = true, ReadTimeout = callSeconds == 0 ? null : TimeSpan.FromSeconds(callSeconds) };
		TimeSpan before = _time.Elapsed;

		// Act
		_ = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => session.SendCommandAsync(COMMAND, options, Ct));

		// Assert
		AssertSpent(TimeSpan.FromSeconds(expectedSeconds), _time.Elapsed - before);
	}

	/// <summary>
	/// Verifies that an overall limit of zero is no limit in the timing mode: a silent device is waited for until the clock of the test double runs out.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_InTimingModeWithNoReadTimeout_WaitsWithoutALimit()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On(COMMAND + "\n", string.Empty);
		TimeSpan before = _time.Elapsed;

		// Act
		_ = await Assert.ThrowsAnyAsync<Exception>(() => session.SendCommandAsync(COMMAND, new CommandOptions { ReadUntilQuiet = true, ReadTimeout = TimeSpan.Zero }, Ct));

		// Assert
		Assert.True(_time.Elapsed - before > TimeSpan.FromHours(5));
	}

	/// <summary>
	/// Verifies that a negative quiet period is refused when it is assigned.
	/// </summary>
	[Fact]
	public void QuietPeriod_WhenNegative_ThrowsWhenAssigned()
	{
		// Act and Assert
		_ = Assert.Throws<ArgumentOutOfRangeException>(() => new CommandOptions { QuietPeriod = TimeSpan.FromMilliseconds(-1) });
	}

	#endregion

	#region The output budget

	/// <summary>
	/// Verifies that the output limit is one budget for the echo, the output and the prompt together, counted on the cleaned text: a reply of twenty characters passes a limit of twenty and fails a smaller one.
	/// </summary>
	/// <param name="limit">The limit of the call.</param>
	/// <param name="passes">Whether the reply passes.</param>
	[Theory]
	[InlineData(20, true)]
	[InlineData(19, false)]
	[InlineData(12, false)]
	[InlineData(11, false)]
	public async Task SendCommandAsync_WithAReplyOfTwentyCharacters_PassesOnlyALimitOfTwentyOrMore(int limit, bool passes)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On(COMMAND + "\n", "show x\r\nbody1\r\nrouter#");
		CommandOptions options = new() { MaxBufferedOutputLength = limit, RefreshPrompt = false };

		// Act
		Task<CommandResult> send = session.SendCommandAsync(COMMAND, options, Ct);

		// Assert
		if (passes)
		{
			Assert.Equal("body1", (await send).Output);
		}
		else
		{
			DeviceOutputLimitExceededException failure = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => send);
			Assert.Equal(limit, failure.Limit);
			Assert.Equal(NetTillerFailureKind.OutputLimitExceeded, failure.FailureKind);
			Assert.False(failure.IsRetriable);
		}
	}

	/// <summary>
	/// Verifies that a longer reply fails a limit that would hold the prompt and the echo, and that an echo which is longer than the limit fails on its own.
	/// </summary>
	/// <param name="limit">The limit of the call.</param>
	/// <param name="bodyLength">The length of the body of the reply.</param>
	[Theory]
	[InlineData(30, 46)]
	[InlineData(5, 0)]
	public async Task SendCommandAsync_WithAReplyBeyondTheLimit_Throws(int limit, int bodyLength)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On(COMMAND + "\n", "show x\r\n" + new string('b', bodyLength) + "\r\nrouter#");

		// Act
		Task<CommandResult> send = session.SendCommandAsync(COMMAND, new CommandOptions { MaxBufferedOutputLength = limit, RefreshPrompt = false }, Ct);

		// Assert
		_ = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => send);
	}

	#endregion

	#region After a timeout

	/// <summary>
	/// Verifies that after a timeout, of the echo or of the prompt, the shell state is unknown and the session cannot be reused, while the channel stays open.
	/// </summary>
	/// <param name="swallowTheEcho">Whether the device swallows the command, otherwise it echoes it and never prints a prompt.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task SendCommandAsync_AfterATimeout_LeavesTheShellStateUnknown(bool swallowTheEcho)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On(COMMAND + "\n", swallowTheEcho ? string.Empty : "show x\r\nout\r\n");

		// Act
		_ = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => session.SendCommandAsync(COMMAND, null, Ct));

		// Assert
		Assert.False(session.IsShellStateKnown);
		Assert.False(session.IsReusable);
		Assert.True(session.IsAlive);
	}

	#endregion
}
