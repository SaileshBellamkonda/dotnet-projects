// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Tests of the questions the IOS XR commit dialog can hold: that each one is answered in turn whatever the order, that a question which is incomplete or was not asked for is left alone, and how long the commit
/// waits before its outcome is reported as unknown.
/// </summary>
/// <remarks>
/// The texts of the questions are the ones the IOS XR script in the test kit prints; most tests ask the script for them and do not repeat them. The tests that need a form the script never prints (the replace question that
/// opens with the words Do you wish to proceed, the large-configuration question with one space) write the text themselves. A question has no vendor document for its exact words, so the script is the only evidence.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoXrCommitQuestionTests
{
	private const string PROMPT = "RP/0/RP0/CPU0:router";

	private const string TIME_LINE = "Mon Jan  1 00:00:00.000 UTC";

	private const string REPLACE_INTRO = "This commit will replace or remove the entire running configuration. This\r\noperation can be service affecting.\r\n";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>
	/// Verifies that two questions of one commit are each answered when the previous answer has been typed, in either order: the large configuration first and the replace question second, or the other way round.
	/// </summary>
	/// <param name="largeFirst">Whether the large-configuration question comes first.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task CommitAsync_WithLargeAndReplaceQuestions_AnswersEachInTurn(bool largeFirst)
	{
		// Arrange
		string large = QuestionOf("commit", static device => device.RequireLargeConfigConfirmation = true);
		string replace = QuestionOf("commit replace", static _ => { });
		(string first, string second, string firstAnswer, string secondAnswer) = largeFirst ? (large, replace, "y\n", "yes\n") : (replace, large, "yes\n", "y\n");
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On("commit replace\n", "commit replace\r\n" + first);
		transport.On(firstAnswer, firstAnswer.TrimEnd() + "\r\n" + second);
		transport.On(secondAnswer, secondAnswer.TrimEnd() + "\r\n" + TIME_LINE + "\r\n" + PROMPT + "(config)#");
		CiscoXrDriver driver = Assert.IsType<CiscoXrDriver>(AllDrivers.Registry.Resolve("cisco_xr"));

		// Act
		string output = await driver.CommitAsync(session, new CiscoXrCommitOptions { Replace = true }, Ct);

		// Assert
		Assert.Equal(["commit replace\n", firstAnswer, secondAnswer], WritesFrom(transport, "commit replace\n"));
		Assert.EndsWith("(config)#", output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the question of other commits is answered no, even after another question was answered yes, and that the commit is then declined with a rejection that carries the device output.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithLargeThenOtherCommitsQuestions_AnswersYThenNAndDeclines()
	{
		// Arrange
		string large = QuestionOf("commit", static device => device.RequireLargeConfigConfirmation = true);
		string others = QuestionOf("commit", static device => device.OtherCommitsOccurred = true);
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On("commit\n", "commit\r\n" + large);
		transport.On("y\n", "y\r\n" + others);
		transport.On("n\n", "n\r\n" + PROMPT + "(config)#");

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => session.CommitAsync(null, Ct));

		// Assert
		Assert.Equal(["commit\n", "y\n", "n\n"], WritesFrom(transport, "commit\n"));
		Assert.Equal(NetTillerFailureKind.ConfigRejected, failure.FailureKind);
		Assert.False(failure.IsRetriable);
		Assert.False(string.IsNullOrWhiteSpace(failure.Output));
	}

	/// <summary>
	/// Verifies that a commit which meets no question finishes without a single answer.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenNoQuestionIsAsked_WritesNoAnswer()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On("commit\n", "commit\r\n" + TIME_LINE + "\r\n" + PROMPT + "(config)#");

		// Act
		_ = await session.CommitAsync(null, Ct);

		// Assert
		Assert.Equal(["commit\n"], WritesFrom(transport, "commit\n"));
	}

	/// <summary>
	/// Verifies that a question which is not complete is not answered, and that the commit then ends as an unknown outcome: the replace question without its answer bracket, and the sentence that opens it alone.
	/// </summary>
	/// <param name="part">Which incomplete form of the replace question the device prints.</param>
	[Theory]
	[InlineData("WithoutTheAnswerBracket")]
	[InlineData("OnlyTheOpeningSentence")]
	public async Task CommitAsync_WithAnIncompleteReplaceQuestion_ThrowsOutcomeUnknownWithoutAnswering(string part)
	{
		// Arrange
		string replace = QuestionOf("commit replace", static _ => { });
		string incomplete = part == "WithoutTheAnswerBracket"
			? replace[..replace.LastIndexOf("[no]:", StringComparison.Ordinal)]
			: replace[..replace.IndexOf("Proceed?", StringComparison.Ordinal)];
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On("commit replace\n", "commit replace\r\n" + incomplete);
		CiscoXrDriver driver = Assert.IsType<CiscoXrDriver>(AllDrivers.Registry.Resolve("cisco_xr"));

		// Act
		DeviceCommitOutcomeUnknownException failure = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(
			() => driver.CommitAsync(session, new CiscoXrCommitOptions { Replace = true }, Ct));

		// Assert
		Assert.Equal(["commit replace\n"], WritesFrom(transport, "commit replace\n"));
		Assert.Equal(NetTillerFailureKind.CommitOutcomeUnknown, failure.FailureKind);
		Assert.False(failure.IsRetriable);
		Assert.IsType<DeviceReadTimeoutException>(failure.InnerException);
	}

	/// <summary>
	/// Verifies that the question of other commits is not answered when it is incomplete: its last line alone, and the whole text without the answer bracket.
	/// </summary>
	/// <param name="part">Which incomplete form of the question the device prints.</param>
	[Theory]
	[InlineData("OnlyTheLastLine")]
	[InlineData("WithoutTheAnswerBracket")]
	public async Task CommitAsync_WithAnIncompleteOtherCommitsQuestion_ThrowsOutcomeUnknownWithoutAnswering(string part)
	{
		// Arrange
		string others = QuestionOf("commit", static device => device.OtherCommitsOccurred = true);
		string incomplete = part == "OnlyTheLastLine"
			? others[(others.LastIndexOf('\n') + 1)..]
			: others[..others.LastIndexOf("[no]:", StringComparison.Ordinal)];
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On("commit\n", "commit\r\n" + incomplete);

		// Act
		DeviceCommitOutcomeUnknownException failure = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(() => session.CommitAsync(null, Ct));

		// Assert
		Assert.Equal(["commit\n"], WritesFrom(transport, "commit\n"));
		Assert.Equal(NetTillerFailureKind.CommitOutcomeUnknown, failure.FailureKind);
		Assert.False(failure.IsRetriable);
	}

	/// <summary>
	/// Verifies that the replace question is answered <c>yes</c> in each form its pattern accepts: the form <c>Proceed? [no]:</c> and the form <c>Do you wish to proceed? [no]:</c>, which the script of the test kit never
	/// prints, with and without blanks or a tab after the colon. The answer is the only text written after the commit line, and the commit succeeds.
	/// </summary>
	/// <param name="lastLine">The last line of the question, as the device prints it.</param>
	[Theory]
	[InlineData("Proceed? [no]:")]
	[InlineData("Do you wish to proceed? [no]:")]
	[InlineData("Do you wish to proceed? [no]: ")]
	[InlineData("Do you wish to proceed? [no]:\t")]
	public async Task CommitAsync_WithAReplaceQuestionOfEitherForm_AnswersYes(string lastLine)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On("commit replace\n", "commit replace\r\n" + REPLACE_INTRO + lastLine);
		transport.On("yes\n", "yes\r\n" + TIME_LINE + "\r\n" + PROMPT + "(config)#");
		CiscoXrDriver driver = Assert.IsType<CiscoXrDriver>(AllDrivers.Registry.Resolve("cisco_xr"));

		// Act
		string output = await driver.CommitAsync(session, new CiscoXrCommitOptions { Replace = true }, Ct);

		// Assert
		Assert.Equal(["commit replace\n", "yes\n"], WritesFrom(transport, "commit replace\n"));
		Assert.Contains(TIME_LINE, output, StringComparison.Ordinal);
		Assert.EndsWith("(config)#", output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the replace question in the form <c>Do you wish to proceed? [no]:</c> is not answered when something follows it, a line end or an answer: the commit then ends as an unknown outcome and
	/// nothing is written after the commit line.
	/// </summary>
	/// <param name="tail">What the device prints after the colon.</param>
	[Theory]
	[InlineData("\r\n")]
	[InlineData(" yes\r\n")]
	public async Task CommitAsync_WithAReplaceQuestionThatSomethingFollows_ThrowsOutcomeUnknownWithoutAnswering(string tail)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On("commit replace\n", "commit replace\r\n" + REPLACE_INTRO + "Do you wish to proceed? [no]:" + tail);
		CiscoXrDriver driver = Assert.IsType<CiscoXrDriver>(AllDrivers.Registry.Resolve("cisco_xr"));

		// Act
		DeviceCommitOutcomeUnknownException failure = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(
			() => driver.CommitAsync(session, new CiscoXrCommitOptions { Replace = true }, Ct));

		// Assert
		Assert.Equal(["commit replace\n"], WritesFrom(transport, "commit replace\n"));
		Assert.Equal(NetTillerFailureKind.CommitOutcomeUnknown, failure.FailureKind);
		Assert.IsType<DeviceReadTimeoutException>(failure.InnerException);
	}

	/// <summary>
	/// Verifies that the large-configuration question is answered <c>y</c> with one space and with two spaces after the sentence, which the script of the test kit prints with two, and with a blank after the closing
	/// bracket.
	/// </summary>
	/// <param name="question">The text of the question, as the device prints it.</param>
	[Theory]
	[InlineData("This could be a few minutes if your config is large. Confirm? [y/n][confirm]")]
	[InlineData("This could be a few minutes if your config is large.  Confirm? [y/n][confirm]")]
	[InlineData("This could be a few minutes if your config is large. Confirm? [y/n][confirm] ")]
	public async Task CommitAsync_WithALargeConfigurationQuestionOfOneOrTwoSpaces_AnswersY(string question)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On("commit\n", "commit\r\n" + question);
		transport.On("y\n", "y\r\n" + TIME_LINE + "\r\n" + PROMPT + "(config)#");

		// Act
		string output = await session.CommitAsync(null, Ct);

		// Assert
		Assert.Equal(["commit\n", "y\n"], WritesFrom(transport, "commit\n"));
		Assert.Contains(TIME_LINE, output, StringComparison.Ordinal);
		Assert.EndsWith("(config)#", output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the large-configuration question is not answered when the gap after the sentence is three spaces or none: the commit then ends as an unknown outcome and nothing is written after the commit line.
	/// </summary>
	/// <param name="question">The text of the question, as the device prints it.</param>
	[Theory]
	[InlineData("This could be a few minutes if your config is large.   Confirm? [y/n][confirm]")]
	[InlineData("This could be a few minutes if your config is large.Confirm? [y/n][confirm]")]
	public async Task CommitAsync_WithALargeConfigurationQuestionOfAnotherGap_ThrowsOutcomeUnknownWithoutAnswering(string question)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On("commit\n", "commit\r\n" + question);

		// Act
		DeviceCommitOutcomeUnknownException failure = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(() => session.CommitAsync(null, Ct));

		// Assert
		Assert.Equal(["commit\n"], WritesFrom(transport, "commit\n"));
		Assert.Equal(NetTillerFailureKind.CommitOutcomeUnknown, failure.FailureKind);
		Assert.IsType<DeviceReadTimeoutException>(failure.InnerException);
	}

	/// <summary>
	/// Verifies that a plain commit reports an unknown outcome, not retriable, with the read timeout as its cause, when the device asks a question the commit did not ask for.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithAPlainCommitAndAnUnansweredQuestion_ReportsAnUnconfirmedUnknownOutcome()
	{
		// Arrange
		string replace = QuestionOf("commit replace", static _ => { });
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On("commit\n", "commit\r\n" + replace);

		// Act
		DeviceCommitOutcomeUnknownException failure = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(() => session.CommitAsync(null, Ct));

		// Assert
		Assert.False(failure.CommitConfirmed);
		Assert.Equal(NetTillerFailureKind.CommitOutcomeUnknown, failure.FailureKind);
		Assert.False(failure.IsRetriable);
		Assert.Equal(DeviceStateImpact.Unknown, failure.DeviceStateImpact);
		Assert.IsType<DeviceReadTimeoutException>(failure.InnerException);
	}

	/// <summary>
	/// Verifies that the commit waits for the read timeout of its options before it reports an unknown outcome, and that the default is 120 seconds.
	/// </summary>
	/// <param name="seconds">The read timeout in seconds, or 120 when the option is not set.</param>
	/// <param name="isSet">Whether the option is set.</param>
	/// <param name="expectedSeconds">How many seconds after the write of the commit line the outcome is reported as unknown.</param>
	[Theory]
	[InlineData(5, true, 5)]
	[InlineData(30, true, 30)]
	[InlineData(300, true, 300)]
	[InlineData(120, false, 120)]
	public async Task CommitAsync_WhenTheDeviceGoesSilent_WaitsForTheReadTimeoutOfTheOptions(int seconds, bool isSet, int expectedSeconds)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync();
		await using DeviceSession scope = session;
		TimeSpan wroteAt = TimeSpan.Zero;
		_ = transport.OnRegex(
			"^commit\n$",
			_ =>
			{
				wroteAt = _time.Elapsed;
				return [new ScriptChunk("commit\r\n")];
			});
		CiscoXrDriver driver = Assert.IsType<CiscoXrDriver>(AllDrivers.Registry.Resolve("cisco_xr"));
		CiscoXrCommitOptions options = isSet ? new CiscoXrCommitOptions { ReadTimeout = TimeSpan.FromSeconds(seconds) } : new CiscoXrCommitOptions();

		// Act
		DeviceCommitOutcomeUnknownException failure = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(() => driver.CommitAsync(session, options, Ct));
		TimeSpan waited = _time.Elapsed - wroteAt;

		// Assert
		Assert.Equal(TimeSpan.FromSeconds(expectedSeconds), waited);
		Assert.IsType<DeviceReadTimeoutException>(failure.InnerException);
	}

	/// <summary>
	/// Verifies the outcome of a trial commit that the device never answers: it is an unknown outcome as well, not retriable, and the state of the device is unknown.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithATrialCommitThatIsNeverAnswered_ReportsAnUnknownOutcome()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On("commit confirmed 60\n", "commit confirmed 60\r\n");
		CiscoXrDriver driver = Assert.IsType<CiscoXrDriver>(AllDrivers.Registry.Resolve("cisco_xr"));

		// Act
		DeviceCommitOutcomeUnknownException failure = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(
			() => driver.CommitAsync(session, new CiscoXrCommitOptions { ConfirmDelay = 60, ReadTimeout = TimeSpan.FromSeconds(5) }, Ct));

		// Assert
		Assert.Equal(NetTillerFailureKind.CommitOutcomeUnknown, failure.FailureKind);
		Assert.False(failure.IsRetriable);
		Assert.Equal(DeviceStateImpact.Unknown, failure.DeviceStateImpact);
	}

	/// <summary>
	/// Verifies that the unknown outcome of a trial commit is not reported as a confirmed commit: that flag says the commit is known to have completed, and for a commit line the device never answered it is false,
	/// whether the device stayed silent or asked a question that the options do not answer. The failure is not retriable and leaves the state of the device unknown.
	/// </summary>
	/// <param name="asksAQuestion">Whether the device asks the replace question instead of staying silent.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task CommitAsync_WithATrialCommitWhoseOutcomeIsUnknown_IsNotReportedAsConfirmed(bool asksAQuestion)
	{
		// Arrange
		string question = QuestionOf("commit replace", static _ => { });
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On("commit confirmed 60\n", "commit confirmed 60\r\n" + (asksAQuestion ? question : string.Empty));
		CiscoXrDriver driver = Assert.IsType<CiscoXrDriver>(AllDrivers.Registry.Resolve("cisco_xr"));

		// Act
		DeviceCommitOutcomeUnknownException failure = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(
			() => driver.CommitAsync(session, new CiscoXrCommitOptions { ConfirmDelay = 60, ReadTimeout = TimeSpan.FromSeconds(5) }, Ct));

		// Assert
		Assert.False(failure.CommitConfirmed);
		Assert.Equal(NetTillerFailureKind.CommitOutcomeUnknown, failure.FailureKind);
		Assert.False(failure.IsRetriable);
		Assert.Equal(DeviceStateImpact.Unknown, failure.DeviceStateImpact);
		Assert.IsType<DeviceReadTimeoutException>(failure.InnerException);
	}

	// The text a question prints, as the IOS XR script of the test kit prints it, without the echo of the commit line.
	private string QuestionOf(string commitLine, Action<XrScript> arrange)
	{
		XrScript device = new("router");
		arrange(device);
		ScriptedDeviceTransport transport = device.Attach(_time);
		Func<string, IReadOnlyList<ScriptChunk>?> respond = transport.Responder!;
		_ = respond("configure terminal\n");
		ScriptChunk chunk = Assert.Single(respond(commitLine + "\n")!);
		return chunk.Text[(commitLine.Length + 2)..];
	}

	private static List<string> WritesFrom(ScriptedDeviceTransport transport, string first) => [.. transport.Writes.SkipWhile(write => !string.Equals(write, first, StringComparison.Ordinal))];

	private async Task<(DeviceSession Session, ScriptedDeviceTransport Transport)> OpenAsync()
	{
		XrScript device = new("router");
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);
		return (session, transport);
	}
}
