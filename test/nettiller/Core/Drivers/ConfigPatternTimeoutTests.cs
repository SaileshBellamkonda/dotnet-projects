// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of a configuration line or a save whose reply is judged by a pattern that runs out of match time.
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
public sealed class ConfigPatternTimeoutTests
{
	private const string SLOW_PATTERN = "(?=a)(a+)+$";

	private const string LINE_MESSAGE = "Regular expression evaluation timed out on the reply to a configuration line, so it is not known whether the device accepted the line. The lines written up to then are on the device: read its configuration before retrying or rolling back.";

	private const string SAVE_MESSAGE = "Regular expression evaluation timed out on the reply to the save command, so it is not known whether the configuration was saved. Verify the device before retrying.";

	private static readonly string _slowReply = new string('a', 40) + "!";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Token => TestSessions.Token;

	// A candidate platform whose save is judged by the slow pattern, either as the marker of success or as an error of a save.
	private static PlatformDescriptor SlowSave(bool asErrorPattern)
	{
		PlatformDescriptor stock = CandidateDescriptors.Base();
		return asErrorPattern
			? stock with { ErrorPatterns = [new ErrorPattern { Pattern = SLOW_PATTERN, Scope = ErrorScope.Save, Origin = PatternOrigin.Capture, Source = "the scripted test device" }] }
			: stock with { Save = new SaveSpec { Command = "save", RunsIn = PlatformMode.Config, SuccessPatterns = [SLOW_PATTERN] } };
	}

	// The same save on a platform whose lines take effect as they are entered: a send that saves and does not commit is only accepted there.
	private static PlatformDescriptor SlowSaveWithoutACommitModel(bool asErrorPattern) =>
		SlowSave(asErrorPattern) with { Commit = new CommitSpec { Model = CommitModel.Immediate } };

	private static void AssertTimedOutRead(Exception? failure, string message, string pattern = SLOW_PATTERN)
	{
		DeviceReadException read = Assert.IsType<DeviceReadException>(failure);
		Assert.Equal(message, read.Message);

		// The pattern that ran out of time is named by the inner exception, which is how a caller tells its own pattern from one of the driver.
		Assert.Equal(pattern, Assert.IsType<RegexMatchTimeoutException>(read.InnerException).Pattern);
		Assert.False(read.IsRetriable);
		Assert.Equal(DeviceStateImpact.Unknown, read.DeviceStateImpact);
	}

	/// <summary>
	/// Verifies that an error pattern that runs out of match time on the reply of a line is a read failure that is not retriable: the line is on the device and nothing says whether it was accepted, so no further line
	/// and no commit are written.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WhenTheErrorPatternRunsOutOfMatchTimeOnALine_IsAReadFailureThatIsNotRetriable()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(CandidateDescriptors.Base(), device, _time);
		_ = device.Transport.On("set x\n", "set x\r\n" + _slowReply + "\r\ndev(cfg)#");

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.SendConfigAsync(["set x", "set y"], new ConfigOptions { ErrorPattern = SLOW_PATTERN, CommitAfter = true }, Token));

		// Assert
		AssertTimedOutRead(failure, LINE_MESSAGE);
		Assert.Equal(1, session.ConfigLinesSent);
		Assert.DoesNotContain("set y\n", device.Transport.Writes);
		Assert.DoesNotContain("commit\n", device.Transport.Writes);
		Assert.False(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that a pattern that judges a save and runs out of match time is a read failure that is not retriable: the save command is on the device and nothing says whether the configuration was saved.
	/// </summary>
	/// <param name="asErrorPattern">Whether the slow pattern is an error pattern of a save, or its marker of success.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SendConfigAsync_WhenAPatternOfTheSaveRunsOutOfMatchTime_IsAReadFailureThatIsNotRetriable(bool asErrorPattern)
	{
		// Arrange
		CandidateDevice device = new(_time) { SaveReply = _slowReply };
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(SlowSaveWithoutACommitModel(asErrorPattern), device, _time);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.SendConfigAsync(["set x"], new ConfigOptions { SaveAfter = true, ErrorPattern = string.Empty }, Token));

		// Assert
		// The error patterns of a description are evaluated as one expression, which is what the timeout names.
		AssertTimedOutRead(failure, SAVE_MESSAGE, asErrorPattern ? "(?:(?=a)(a+)+$)" : SLOW_PATTERN);
		Assert.Equal(["save"], device.Saves);
		Assert.Equal(1, session.ConfigLinesSent);
		Assert.False(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that a pattern of the save that runs out of match time after a commit is reported as every later step that fails after a confirmed commit is, around the read failure.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WhenAPatternOfTheSaveRunsOutOfMatchTimeAfterACommit_SaysTheCommitWasConfirmed()
	{
		// Arrange
		CandidateDevice device = new(_time) { SaveReply = _slowReply };
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(SlowSave(asErrorPattern: false), device, _time);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.SendConfigAsync(["set x"], new ConfigOptions { CommitAfter = true, SaveAfter = true }, Token));

		// Assert
		DeviceCommitOutcomeUnknownException unknown = Assert.IsType<DeviceCommitOutcomeUnknownException>(failure);
		Assert.True(unknown.CommitConfirmed);
		AssertTimedOutRead(unknown.InnerException, SAVE_MESSAGE);
		Assert.Equal(["commit"], device.Commits);
	}
}
