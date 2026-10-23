// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the expressions that the session evaluates outside the read engine: one that runs out of match time is the same read failure as inside it, never a raw <see cref="RegexMatchTimeoutException"/>.
/// </summary>
/// <remarks>
/// <para>
/// A pattern that uses a lookaround cannot run on the linear-time engine, so it is evaluated by the backtracking engine with the match timeout of the session (5 seconds). The pattern of these tests is the textbook
/// nested quantifier behind a lookahead, which never ends on a text that holds a long run of the letter followed by anything else, so each test spends one whole timeout of the real clock.
/// </para>
/// <para>
/// The match timeout is fixed at 5 seconds and the clock of a regular expression is the real one, so these tests cannot run on the manual clock. The class is marked <c>Slow</c> so that a developer can leave it out of a
/// local run (<c>--filter-not-trait Category=Slow</c>); the hermetic step of the project does not filter that category, so it still runs in CI.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Slow")]
public sealed class RawPatternTimeoutTests
{
	private const string SLOW_PATTERN = "(?=a)(a+)+$";

	private static readonly string _slowText = new string('a', 40) + "!";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Token => TestSessions.Token;

	private static void AssertTimedOutRead(Exception? failure, bool retriable)
	{
		DeviceReadException read = Assert.IsType<DeviceReadException>(failure);
		Assert.Equal("Regular expression evaluation timed out.", read.Message);
		Assert.IsType<RegexMatchTimeoutException>(read.InnerException);
		Assert.Equal(retriable, read.IsRetriable);
		Assert.Equal(DeviceStateImpact.Unknown, read.DeviceStateImpact);
	}

	// A platform whose context-switch pattern, which the session evaluates on the command or line itself, is the slow one.
	private static PlatformDescriptor SlowContextSwitch()
	{
		PlatformDescriptor stock = CandidateDescriptors.Base();
		return stock with { Prompt = stock.Prompt with { ContextSwitchPattern = SLOW_PATTERN } };
	}

	// A platform whose first mode rule, which the session evaluates on every prompt it reads, is the slow one.
	private static PlatformDescriptor SlowModeRule()
	{
		PlatformDescriptor stock = CandidateDescriptors.Base();
		return stock with { Prompt = stock.Prompt with { Modes = [new ModeRule { Mode = PlatformMode.User, Pattern = SLOW_PATTERN }, .. stock.Prompt.Modes] } };
	}

	/// <summary>
	/// Verifies that an expression that the session evaluates after a configuration line was written is a read failure that is not retriable.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WhenAnExpressionEvaluatedAfterALineRunsOutOfMatchTime_IsAReadFailureThatIsNotRetriable()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(SlowContextSwitch(), device, _time);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.SendConfigAsync([_slowText], new ConfigOptions { CommitAfter = true }, Token));

		// Assert
		AssertTimedOutRead(failure, retriable: false);
		Assert.Equal(1, session.ConfigLinesSent);
		Assert.Empty(device.Commits);
		Assert.False(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that the same expression evaluated before the command is written is the same read failure and stays retriable: the command never reached the device.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WhenAnExpressionEvaluatedBeforeTheCommandRunsOutOfMatchTime_IsARetriableReadFailure()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(SlowContextSwitch(), device, _time);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.SendCommandAsync(_slowText, null, Token));

		// Assert
		AssertTimedOutRead(failure, retriable: true);
		Assert.DoesNotContain(_slowText + "\n", device.Transport.Writes);
	}

	/// <summary>
	/// Verifies that a mode rule that runs out of match time on the prompt that ends the reply of a commit leaves the outcome unknown.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task CommitAsync_WhenAModeRuleRunsOutOfMatchTimeOnThePromptAfterTheCommit_IsAnUnknownOutcome()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(SlowModeRule(), device, _time);
		_ = device.Transport.On("commit\n", "commit\r\n" + _slowText + "(cfg)#");

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.CommitAsync(cancellationToken: Token));

		// Assert
		DeviceCommitOutcomeUnknownException unknown = Assert.IsType<DeviceCommitOutcomeUnknownException>(failure);
		Assert.False(unknown.CommitConfirmed);
		Assert.StartsWith("The commit was sent, but a regular expression took too long to evaluate on its reply", unknown.Message, StringComparison.Ordinal);
		DeviceReadException read = Assert.IsType<DeviceReadException>(unknown.InnerException);
		Assert.IsType<RegexMatchTimeoutException>(read.InnerException);
		Assert.False(read.IsRetriable);
	}

	/// <summary>
	/// Verifies that an expression that runs out of match time while the output of a send that committed is prepared is reported as every later failure after a confirmed commit: the change is on the device.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WhenPreparingTheOutputRunsOutOfMatchTimeAfterACommit_SaysTheCommitWasConfirmed()
	{
		// Arrange
		CandidateDevice device = new(_time) { CommitReply = "commit complete\r\n" + _slowText };
		PlatformDescriptor stock = CandidateDescriptors.Base();
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(stock with { Prompt = stock.Prompt with { ContextLinePattern = SLOW_PATTERN } }, device, _time);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.SendConfigAsync(["set x"], new ConfigOptions { CommitAfter = true, ExitConfigMode = false, StripPrompt = true }, Token));

		// Assert
		DeviceCommitOutcomeUnknownException unknown = Assert.IsType<DeviceCommitOutcomeUnknownException>(failure);
		Assert.True(unknown.CommitConfirmed);
		DeviceReadException read = Assert.IsType<DeviceReadException>(unknown.InnerException);
		Assert.IsType<RegexMatchTimeoutException>(read.InnerException);
		Assert.Equal(["set x"], device.Running);
	}

	/// <summary>
	/// Verifies that an expression of the platform that runs out of match time while the session is opened is a retriable read failure: nothing of a caller was sent.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task CreateAsync_WhenAModeRuleRunsOutOfMatchTimeDuringTheOpen_IsARetriableReadFailure()
	{
		// Arrange
		CandidateDevice device = new(_time, _slowText);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => CandidateDescriptors.OpenAsync(SlowModeRule(), device, _time));

		// Assert
		AssertTimedOutRead(failure, retriable: true);
	}

	/// <summary>
	/// Verifies that the public prompt stripping reports a pattern that runs out of match time as a read failure that is not retriable: it writes nothing, and the same text would run out of time again.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task StripPrompt_WhenAPatternRunsOutOfMatchTime_RaisesAReadFailure()
	{
		// Arrange
		CandidateDevice device = new(_time);
		PlatformDescriptor stock = CandidateDescriptors.Base();
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(stock with { Prompt = stock.Prompt with { ContextLinePattern = SLOW_PATTERN } }, device, _time);
		int writes = device.Transport.Writes.Count;

		// Act
		Exception? failure = Record.Exception(() => session.StripPrompt(_slowText));

		// Assert
		DeviceReadException read = Assert.IsType<DeviceReadException>(failure);
		Assert.IsType<RegexMatchTimeoutException>(read.InnerException);
		Assert.False(read.IsRetriable);
		Assert.Equal(DeviceStateImpact.None, read.DeviceStateImpact);
		Assert.Equal(writes, device.Transport.Writes.Count);
	}

	/// <summary>
	/// Verifies that a line-end expression of the platform that runs out of match time in a raw read is a read failure too.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ReadAsync_WhenTheLinefeedPatternRunsOutOfMatchTime_IsAReadFailure()
	{
		// Arrange
		CandidateDevice device = new(_time);
		PlatformDescriptor stock = CandidateDescriptors.Base();
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(stock with { Terminal = stock.Terminal with { LinefeedPattern = "(?:\r\n)|" + SLOW_PATTERN } }, device, _time);
		_ = device.Transport.Emit(_slowText);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.ReadAsync(Token));

		// Assert
		AssertTimedOutRead(failure, retriable: true);
	}
}
