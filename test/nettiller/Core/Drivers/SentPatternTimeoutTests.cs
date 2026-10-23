// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of whether a read that fails because a pattern ran out of match time says that it can be repeated: it does not once the operation has written something that the device may act on.
/// </summary>
/// <remarks>
/// <para>
/// A pattern that uses a lookaround cannot run on the linear-time engine, so it is evaluated by the backtracking engine with the match timeout of the session (5 seconds). The pattern of these tests is the textbook
/// nested quantifier behind a lookahead, which never ends on a reply that holds a long run of the letter followed by anything else, so each test spends one whole timeout of the real clock.
/// </para>
/// <para>
/// The match timeout is fixed at 5 seconds and the clock of a regular expression is the real one, so these tests cannot run on the manual clock. The class is marked <c>Slow</c> so that a developer can leave it out of a
/// local run (<c>--filter-not-trait Category=Slow</c>); the hermetic step of the project does not filter that category, so it still runs in CI.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Slow")]
public sealed class SentPatternTimeoutTests
{
	private const string SLOW_PATTERN = "(?=a)(a+)+$";

	private const string ENGINE_MESSAGE = "Regular expression evaluation timed out.";

	private static readonly string _slowReply = new string('a', 40) + "!";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Token => TestSessions.Token;

	private static void AssertTimedOutRead(Exception? failure, bool retriable)
	{
		DeviceReadException read = Assert.IsType<DeviceReadException>(failure);
		Assert.Equal(ENGINE_MESSAGE, read.Message);
		Assert.Equal(SLOW_PATTERN, Assert.IsType<RegexMatchTimeoutException>(read.InnerException).Pattern);
		Assert.Equal(retriable, read.IsRetriable);
		Assert.Equal(DeviceStateImpact.Unknown, read.DeviceStateImpact);
	}

	/// <summary>
	/// Verifies that a pattern of the prompt that runs out of match time while the reply of a configuration line is read is not retriable: the line is on the device.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WhenAQuestionPatternRunsOutOfMatchTimeOnTheReplyOfALine_IsNotRetriable()
	{
		// Arrange
		CandidateDevice device = new(_time);
		PlatformDescriptor stock = CandidateDescriptors.Base();
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(stock with { Prompt = stock.Prompt with { ArgumentQuestionPattern = SLOW_PATTERN } }, device, _time);
		_ = device.Transport.On("set x\n", "set x\r\n" + _slowReply);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.SendConfigAsync(["set x", "set y"], new ConfigOptions { CommitAfter = true }, Token));

		// Assert
		AssertTimedOutRead(failure, retriable: false);
		Assert.Equal(1, session.ConfigLinesSent);
		Assert.DoesNotContain("set y\n", device.Transport.Writes);
		Assert.Empty(device.Commits);
	}

	/// <summary>
	/// Verifies that the pattern of the question of a save that runs out of match time is not retriable: the save command is on the device.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WhenTheConfirmPatternOfTheSaveRunsOutOfMatchTime_IsNotRetriable()
	{
		// Arrange
		CandidateDevice device = new(_time) { SaveQuestion = _slowReply };
		SaveSpec save = new() { Command = "save", RunsIn = PlatformMode.Config, Confirm = true, ConfirmPattern = SLOW_PATTERN, ConfirmResponse = "y", EmptyReplyIsSuccess = true };
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(CandidateDescriptors.Base() with { Save = save }, device, _time);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.SendConfigAsync([], new ConfigOptions { EnterConfigMode = false, ExitConfigMode = false, SaveAfter = true }, Token));

		// Assert
		AssertTimedOutRead(failure, retriable: false);
		Assert.Contains("save\n", device.Transport.Writes);
		Assert.DoesNotContain("y\n", device.Transport.Writes);
	}

	/// <summary>
	/// Verifies that a pattern that runs out of match time on the reply of a command of the caller is not retriable: the device may have run the command.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WhenAPagerPatternRunsOutOfMatchTimeOnTheReply_IsNotRetriable()
	{
		// Arrange
		CandidateDevice device = new(_time);
		PlatformDescriptor stock = CandidateDescriptors.Base();
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(stock with { Prompt = stock.Prompt with { PagerPattern = SLOW_PATTERN } }, device, _time);
		_ = device.Transport.On("clear counters\n", "clear counters\r\n" + _slowReply);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.SendCommandAsync("clear counters", null, Token));

		// Assert
		AssertTimedOutRead(failure, retriable: false);
	}

	/// <summary>
	/// Verifies that a pattern that runs out of match time on the reply of the configuration command of the platform leaves the failure retriable: the call only reads.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task GetConfigAsync_WhenAPatternRunsOutOfMatchTimeOnTheReplyOfThePlatformCommand_IsRetriable()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await OpenWithSlowPagerAsync(device);
		_ = device.Transport.On("show configuration\n", "show configuration\r\n" + _slowReply);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.GetConfigAsync(ConfigSource.Running, Token));

		// Assert
		AssertTimedOutRead(failure, retriable: true);
	}

	/// <summary>
	/// Verifies that a configuration retrieval with a command of the caller is judged the same way: the call says that it reads a configuration, whatever the command is.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task GetConfigAsync_WhenAPatternRunsOutOfMatchTimeOnTheReplyOfACallersCommand_IsRetriable()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await OpenWithSlowPagerAsync(device);
		_ = device.Transport.On("show configuration brief\n", "show configuration brief\r\n" + _slowReply);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.GetConfigAsync(ConfigSource.Running, new ConfigRetrievalOptions { Command = "show configuration brief" }, Token));

		// Assert
		AssertTimedOutRead(failure, retriable: true);
		Assert.True(session.HasSentCommands);
	}

	private Task<DeviceSession> OpenWithSlowPagerAsync(CandidateDevice device)
	{
		PlatformDescriptor stock = CandidateDescriptors.Base();
		return CandidateDescriptors.OpenAsync(stock with { Prompt = stock.Prompt with { PagerPattern = SLOW_PATTERN }, Retrieval = new ConfigRetrievalSpec { RunningCommand = "show configuration" } }, device, _time);
	}

	/// <summary>
	/// Verifies that a pattern that runs out of match time while a probe of the device is judged leaves the failure retriable: a probe only reads.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task RunProbesAsync_WhenAPatternRunsOutOfMatchTimeOnAReply_IsRetriable()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(CandidateDescriptors.Base(), device, _time);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.RunProbesAsync<bool>(
			async (channel, token) =>
			{
				await channel.WriteLineAsync("show version", token);
				return channel.Pattern(SLOW_PATTERN, RegexOptions.None).IsMatch(_slowReply);
			},
			Token));

		// Assert
		AssertTimedOutRead(failure, retriable: true);
	}

	/// <summary>
	/// Verifies that an operation of a driver is judged the same way: once it wrote a line, a pattern that runs out of match time is not retriable.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task RunDriverAsync_WhenAPatternRunsOutOfMatchTimeAfterAWrite_IsNotRetriable()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(CandidateDescriptors.Base(), device, _time);
		_ = device.Transport.On("restart\n", "restart\r\n" + _slowReply);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.RunDriverAsync(
			static async (context, token) =>
			{
				await context.WriteLineAsync("restart", token);
				DriverReadResult read = await context.ReadUntilAsync(new DriverRead { Patterns = [new ReadPattern { Pattern = SLOW_PATTERN, Role = ReadPatternRole.Expect }] }, token);
				return read.Text;
			},
			Token));

		// Assert
		AssertTimedOutRead(failure, retriable: false);
	}

	/// <summary>
	/// Verifies that the Enter that finds a prompt is no write the device may act on: after it alone a pattern that runs out of match time stays retriable.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task RunDriverAsync_WhenAPatternRunsOutOfMatchTimeAfterAnEnterAlone_IsRetriable()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(CandidateDescriptors.Base(), device, _time);
		_ = device.Transport.On("\n", "\r\n" + _slowReply);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.RunDriverAsync(
			static async (context, token) =>
			{
				await context.WriteAsync("\n", token);
				DriverReadResult read = await context.ReadUntilAsync(new DriverRead { Patterns = [new ReadPattern { Pattern = SLOW_PATTERN, Role = ReadPatternRole.Expect }] }, token);
				return read.Text;
			},
			Token));

		// Assert
		AssertTimedOutRead(failure, retriable: true);
	}

	/// <summary>
	/// Verifies that a pattern that runs out of match time before the first configuration line is written stays retriable, also on a session that sent a command before: what one operation sent does not count for the next one.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WhenAPatternRunsOutOfMatchTimeBeforeTheFirstLine_IsRetriable()
	{
		// Arrange
		CandidateDevice device = new(_time);
		PlatformDescriptor stock = CandidateDescriptors.Base();
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(stock with { Config = stock.Config! with { EnterExpect = SLOW_PATTERN } }, device, _time);
		_ = await session.SendCommandAsync("show clock", null, Token);
		_ = device.Transport.On("configure\n", "configure\r\n" + _slowReply);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.SendConfigAsync(["set x"], new ConfigOptions { CommitAfter = true }, Token));

		// Assert
		AssertTimedOutRead(failure, retriable: true);
		Assert.Equal(0, session.ConfigLinesSent);
		Assert.DoesNotContain("set x\n", device.Transport.Writes);
	}
}
