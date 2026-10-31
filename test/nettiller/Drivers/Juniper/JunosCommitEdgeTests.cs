// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Juniper;

/// <summary>
/// Tests of the edges of the Junos commit: which option combinations and comments are written or refused, which texts of the reply count as success for each kind of
/// commit, and how long the commit waits for its reply.
/// </summary>
/// <remarks>
/// The reply to the commit line is replaced by the text under test, with its echo and the configuration prompt, so a failure is a verdict on the text and never a read
/// timeout of the harness.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class JunosCommitEdgeTests
{
	private const string CONFIG_PROMPT = "[edit]\r\nnetops@junos1# ";

	private const string CLI_PROMPT = "netops@junos1> ";

	private const string COMPLETE = "commit complete";

	private const string CHECK_SUCCEEDS = "configuration check succeeds";

	private const string ROLLBACK_SENTENCE = "commit confirmed will be automatically rolled back in 5 minutes unless confirmed";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>Gets the comments that are written as given inside the quotes.</summary>
	public static TheoryData<string> AcceptedComments =>
	[
		" ",
		"it's",
		"caf\u00E9",
		"a|b",
		"$HOME",
		"a;b",
		"`x`",
		"a\u2028b",
		"a\u2029b",
		new string('b', 512),
		new string('a', 513),
		new string('x', 1000),
	];

	/// <summary>Gets the comments that are refused before anything is written.</summary>
	public static TheoryData<string> RefusedComments =>
	[
		"a\tb",
		"a\0b",
		"a\u007Fb",
		"a\u0085b",
		"a\u001Bb",
		"say \"hi\"",
		"back\\slash",
		"a\rb",
		"a\nb",
	];

	/// <summary>Gets the replies to a commit, as the kind of commit, the lines the device prints, and whether the commit counts as a success.</summary>
	public static TheoryData<string, string, bool> MarkerRows => new()
	{
		{ "plain", COMPLETE, true },
		{ "plain", CHECK_SUCCEEDS, false },
		{ "plain", "Commit Complete", false },
		{ "plain", "commit  complete", false },
		{ "plain", "error: statement not found\r\n" + COMPLETE, true },
		{ "comment", COMPLETE, true },
		{ "check", CHECK_SUCCEEDS, true },
		{ "check", COMPLETE, false },
		{ "confirmed", COMPLETE, false },
		{ "confirmed", ROLLBACK_SENTENCE, true },
		{ "confirmed", ROLLBACK_SENTENCE + "\r\n" + COMPLETE, true },
		{ "confirmed", "commit confirmed will be automatically rolled back in 12 minutes unless confirmed", true },
	};

	#region Option combinations

	/// <summary>
	/// Verifies the combinations of options that are written as one commit line: a confirmed commit with a comment and no delay, a check with <c>and-quit</c>, and the
	/// delays at and beyond the documented range, which are written as given.
	/// </summary>
	/// <param name="check">Whether the commit is a check.</param>
	/// <param name="confirm">Whether the commit is confirmed.</param>
	/// <param name="confirmDelay">The delay in minutes, or <see langword="null"/>.</param>
	/// <param name="comment">The comment, or <see langword="null"/>.</param>
	/// <param name="andQuit">Whether the commit leaves configuration mode.</param>
	/// <param name="expected">The line that is written.</param>
	[Theory]
	[InlineData(false, true, null, "c", false, "commit confirmed comment \"c\"")]
	[InlineData(true, false, null, null, true, "commit check and-quit")]
	[InlineData(false, true, 1, null, false, "commit confirmed 1")]
	[InlineData(false, true, 65535, null, false, "commit confirmed 65535")]
	[InlineData(false, true, 65536, null, false, "commit confirmed 65536")]
	[InlineData(false, true, int.MaxValue, null, false, "commit confirmed 2147483647")]
	public async Task CommitAsync_WithAnAcceptedCombination_WritesTheCommitLine(bool check, bool confirm, int? confirmDelay, string? comment, bool andQuit, string expected)
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		JuniperJunosDriver driver = new();
		JuniperJunosCommitOptions options = new() { Check = check, Confirm = confirm, ConfirmDelay = confirmDelay, Comment = comment, AndQuit = andQuit };

		// Act
		string output = await driver.CommitAsync(session, options, Ct);

		// Assert
		Assert.Contains(expected + "\n", transport.Writes);
		Assert.False(string.IsNullOrEmpty(output));
	}

	/// <summary>
	/// Verifies that a confirmed commit that leaves configuration mode is judged by the rollback sentence in the reply.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithConfirmAndAndQuit_AcceptsTheRollbackSentence()
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		JuniperJunosDriver driver = new();
		transport.On("commit confirmed 5 and-quit\n", "commit confirmed 5 and-quit\r\n" + ROLLBACK_SENTENCE + "\r\n" + COMPLETE + "\r\nExiting configuration mode\r\n\r\n" + CLI_PROMPT);

		// Act
		string output = await driver.CommitAsync(session, new JuniperJunosCommitOptions { Confirm = true, ConfirmDelay = 5, AndQuit = true }, Ct);

		// Assert
		Assert.Contains("rolled back in 5 minutes", output, StringComparison.Ordinal);
		Assert.Contains("commit confirmed 5 and-quit\n", transport.Writes);
	}

	#endregion

	#region Comments

	/// <summary>
	/// Verifies that these comments are written as given inside the quotes: white space only, an apostrophe, non-ASCII text, shell-like characters, the Unicode line and
	/// paragraph separators, and comments of 513 and 1,000 characters (the length is not capped).
	/// </summary>
	/// <param name="comment">The comment.</param>
	[Theory]
	[MemberData(nameof(AcceptedComments))]
	public async Task CommitAsync_WithAnAcceptedComment_WritesItQuoted(string comment)
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		JuniperJunosDriver driver = new();

		// Act
		await driver.CommitAsync(session, new JuniperJunosCommitOptions { Comment = comment }, Ct);

		// Assert
		Assert.Contains($"commit comment \"{comment}\"\n", transport.Writes);
	}

	/// <summary>
	/// Verifies that an empty comment is the same as none.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithAnEmptyComment_WritesThePlainCommit()
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		JuniperJunosDriver driver = new();

		// Act
		await driver.CommitAsync(session, new JuniperJunosCommitOptions { Comment = string.Empty }, Ct);

		// Assert
		Assert.Contains("commit\n", transport.Writes);
		Assert.DoesNotContain(transport.Writes, static write => write.Contains("comment", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a comment with a control character, a quote or a backslash is refused as an invalid argument before anything is written, without echoing the comment.
	/// </summary>
	/// <param name="comment">The comment.</param>
	[Theory]
	[MemberData(nameof(RefusedComments))]
	public async Task CommitAsync_WithARefusedComment_ThrowsArgumentExceptionWithoutWriting(string comment)
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		JuniperJunosDriver driver = new();
		int writesAfterOpen = transport.Writes.Count;

		// Act
		ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(() => driver.CommitAsync(session, new JuniperJunosCommitOptions { Comment = comment }, Ct));

		// Assert
		Assert.Equal("options", exception.ParamName);
		Assert.DoesNotContain(comment, exception.Message, StringComparison.Ordinal);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
		Assert.Empty(device.Commits);
	}

	#endregion

	#region Success markers

	/// <summary>
	/// Verifies which reply texts count as a successful commit for each kind: the marker of the kind has to be present as written, a marker of another kind does not count, and
	/// a marker that follows an error line still counts. A reply without the marker is a rejected configuration that carries the device text in its output.
	/// </summary>
	/// <param name="kind">The kind of commit: <c>plain</c>, <c>comment</c>, <c>check</c> or <c>confirmed</c>.</param>
	/// <param name="reply">The lines the device prints.</param>
	/// <param name="succeeds">Whether the commit counts as a success.</param>
	[Theory]
	[MemberData(nameof(MarkerRows))]
	public async Task CommitAsync_WithAReply_CountsOnlyTheMarkerOfTheKind(string kind, string reply, bool succeeds)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(reply);
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		JuniperJunosDriver driver = new();
		(JuniperJunosCommitOptions options, string line) = KindOf(kind);
		transport.On(line + "\n", line + "\r\n" + reply + "\r\n\r\n" + CONFIG_PROMPT);

		// Act
		Task<string> commit = driver.CommitAsync(session, options, Ct);

		// Assert
		if (succeeds)
		{
			string output = await commit;
			Assert.Contains(LastLineOf(reply), output, StringComparison.Ordinal);
		}
		else
		{
			DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(() => commit);
			Assert.StartsWith("commit", exception.Command, StringComparison.Ordinal);
			Assert.Equal(line, exception.Command);
			Assert.Equal(NetTillerFailureKind.ConfigRejected, exception.FailureKind);
			Assert.False(exception.IsRetriable);
			Assert.Equal(DeviceStateImpact.Unknown, exception.DeviceStateImpact);
			Assert.Contains(LastLineOf(reply), exception.Output, StringComparison.Ordinal);
			Assert.DoesNotContain(LastLineOf(reply), exception.Message, StringComparison.Ordinal);
		}
	}

	/// <summary>
	/// Verifies that a commit the device does not report as done names the line that was written as the command of the failure, not only the bare word: the check, the confirmed commit, the comment and the
	/// combinations each carry their own options.
	/// </summary>
	/// <param name="check">Whether the commit is a check.</param>
	/// <param name="confirm">Whether the commit is confirmed.</param>
	/// <param name="confirmDelay">The delay in minutes, or <see langword="null"/>.</param>
	/// <param name="comment">The comment, or <see langword="null"/>.</param>
	/// <param name="andQuit">Whether the commit leaves configuration mode.</param>
	/// <param name="expected">The line that is written.</param>
	[Theory]
	[InlineData(false, false, null, null, false, "commit")]
	[InlineData(true, false, null, null, false, "commit check")]
	[InlineData(false, true, 5, null, false, "commit confirmed 5")]
	[InlineData(false, true, null, "c", false, "commit confirmed comment \"c\"")]
	[InlineData(false, false, null, "c1", true, "commit comment \"c1\" and-quit")]
	[InlineData(true, false, null, null, true, "commit check and-quit")]
	public async Task CommitAsync_WhenTheReplyHasNoSuccessMarker_NamesTheWrittenLineAsTheCommand(bool check, bool confirm, int? confirmDelay, string? comment, bool andQuit, string expected)
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		JuniperJunosDriver driver = new();
		JuniperJunosCommitOptions options = new() { Check = check, Confirm = confirm, ConfirmDelay = confirmDelay, Comment = comment, AndQuit = andQuit };
		transport.On(expected + "\n", expected + "\r\nerror: not applied\r\n\r\n" + CONFIG_PROMPT);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(() => driver.CommitAsync(session, options, Ct));

		// Assert
		Assert.Equal(expected, exception.Command);
		Assert.Equal(NetTillerFailureKind.ConfigRejected, exception.FailureKind);
		Assert.False(exception.IsRetriable);
		Assert.Equal(DeviceStateImpact.Unknown, exception.DeviceStateImpact);
	}

	/// <summary>
	/// Verifies that a confirmed commit of a description that declares no marker of its own for it is judged by the markers of a plain commit, as a plan of the engine is.
	/// </summary>
	/// <param name="reply">The line the device prints.</param>
	/// <param name="succeeds">Whether the commit counts as a success.</param>
	[Theory]
	[InlineData(COMPLETE, true)]
	[InlineData("error: not applied", false)]
	public async Task CommitAsync_WhenTheDescriptionHasNoMarkerOfAConfirmedCommit_IsJudgedByTheMarkersOfAPlainCommit(string reply, bool succeeds)
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		PlatformDescriptor stock = JunosPlatform.Descriptor;
		JuniperJunosDriver driver = new(stock with { Commit = stock.Commit with { ConfirmedSuccessPatterns = [] } });
		transport.On("commit confirmed 5\n", "commit confirmed 5\r\n" + reply + "\r\n\r\n" + CONFIG_PROMPT);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => driver.CommitAsync(session, new JuniperJunosCommitOptions { Confirm = true, ConfirmDelay = 5 }, Ct));

		// Assert
		Assert.Contains("commit confirmed 5\n", transport.Writes);
		if (succeeds)
		{
			Assert.Null(failure);
		}
		else
		{
			Assert.Equal("commit confirmed 5", Assert.IsType<DeviceConfigException>(failure).Command);
		}
	}

	/// <summary>
	/// Verifies that an empty reply is never the success of a check built from the Junos options, also for a description that takes it for the success of a commit: a check is a success only when the device says so, as in a plan
	/// the engine builds. A commit and a trial of that description do take it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task CommitAsync_WithACheckAnsweredByNothing_FailsAlsoWhenAnEmptyReplyIsASuccessForACommit()
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		PlatformDescriptor stock = JunosPlatform.Descriptor;
		JuniperJunosDriver driver = new(stock with { Commit = stock.Commit with { EmptyReplyIsSuccess = true } });
		transport.On("commit check\n", "commit check\r\n" + CONFIG_PROMPT);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => driver.CommitAsync(session, new JuniperJunosCommitOptions { Check = true }, Ct));

		// Assert
		Assert.Equal("commit check", Assert.IsType<DeviceConfigException>(failure).Command);
		Assert.False(driver.PlanOf(new JuniperJunosCommitOptions { Check = true }).EmptyReplyIsSuccess);
		Assert.True(driver.PlanOf(new JuniperJunosCommitOptions()).EmptyReplyIsSuccess);
		Assert.True(driver.PlanOf(new JuniperJunosCommitOptions { Confirm = true }).EmptyReplyIsSuccess);
	}

	#endregion

	#region Waiting for the reply

	/// <summary>
	/// Verifies that the default wait for the reply to a commit is 120 seconds from the commit line: a reply up to that time is a success and a later one is an unknown outcome.
	/// </summary>
	/// <param name="seconds">The time after the commit line at which the reply arrives.</param>
	[Theory]
	[InlineData(118)]
	[InlineData(119)]
	[InlineData(120)]
	public async Task CommitAsync_WhenTheReplyArrivesWithinTheDefaultWait_Succeeds(int seconds)
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		JuniperJunosDriver driver = new();
		ReplyToCommitAfter(transport, "commit", COMPLETE, TimeSpan.FromSeconds(seconds));

		// Act
		string output = await driver.CommitAsync(session, new JuniperJunosCommitOptions(), Ct);

		// Assert
		Assert.Contains(COMPLETE, output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a reply that arrives after the default wait is an unknown outcome: the exception wraps the read timeout, is not retriable and says that the device state
	/// is unknown.
	/// </summary>
	/// <param name="seconds">The time after the commit line at which the reply arrives.</param>
	[Theory]
	[InlineData(121)]
	[InlineData(125)]
	public async Task CommitAsync_WhenTheReplyArrivesAfterTheDefaultWait_ThrowsDeviceCommitOutcomeUnknownException(int seconds)
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		JuniperJunosDriver driver = new();
		ReplyToCommitAfter(transport, "commit", COMPLETE, TimeSpan.FromSeconds(seconds));

		// Act
		Task<string> commit = driver.CommitAsync(session, new JuniperJunosCommitOptions(), Ct);

		// Assert
		DeviceCommitOutcomeUnknownException exception = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(() => commit);
		Assert.Equal(NetTillerFailureKind.CommitOutcomeUnknown, exception.FailureKind);
		Assert.False(exception.IsRetriable);
		Assert.Equal(DeviceStateImpact.Unknown, exception.DeviceStateImpact);
		Assert.IsType<DeviceReadTimeoutException>(exception.InnerException);
	}

	/// <summary>
	/// Verifies that the wait follows the read timeout of the options: a reply at 29 seconds is a success and one at 31 seconds is an unknown outcome with a 30 second wait.
	/// </summary>
	/// <param name="seconds">The time after the commit line at which the reply arrives.</param>
	/// <param name="succeeds">Whether the commit is a success.</param>
	[Theory]
	[InlineData(29, true)]
	[InlineData(31, false)]
	public async Task CommitAsync_WithAReadTimeoutOfThirtySeconds_WaitsThirtySeconds(int seconds, bool succeeds)
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		JuniperJunosDriver driver = new();
		ReplyToCommitAfter(transport, "commit", COMPLETE, TimeSpan.FromSeconds(seconds));

		// Act
		Task<string> commit = driver.CommitAsync(session, new JuniperJunosCommitOptions { ReadTimeout = TimeSpan.FromSeconds(30) }, Ct);

		// Assert
		if (succeeds)
		{
			Assert.Contains(COMPLETE, await commit, StringComparison.Ordinal);
		}
		else
		{
			await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(() => commit);
		}
	}

	/// <summary>
	/// Verifies that a commit through the session waits as long as the default of the options, not the shorter read timeout of configuration lines (15 seconds in these options).
	/// </summary>
	[Fact]
	public async Task CommitAsync_ThroughTheSession_WaitsLongerThanTheConfigurationReadTimeout()
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		ReplyToCommitAfter(transport, "commit", COMPLETE, TimeSpan.FromSeconds(100));

		// Act
		string output = await session.CommitAsync(null, Ct);

		// Assert
		Assert.Contains(COMPLETE, output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a plain commit that gets no reply at all is an unknown outcome, because the device may have applied it.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenAPlainCommitGetsNoReply_ThrowsDeviceCommitOutcomeUnknownException()
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		JuniperJunosDriver driver = new();
		transport.On("commit\n", "commit\r\n");

		// Act
		Task<string> commit = driver.CommitAsync(session, new JuniperJunosCommitOptions { ReadTimeout = TimeSpan.FromSeconds(20) }, Ct);

		// Assert
		DeviceCommitOutcomeUnknownException exception = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(() => commit);
		Assert.IsType<DeviceReadTimeoutException>(exception.InnerException);
	}

	#endregion

	#region Helpers

	private static string LastLineOf(string reply) => reply.Split("\r\n")[^1];

	private static (JuniperJunosCommitOptions Options, string Line) KindOf(string kind) => kind switch
	{
		"plain" => (new JuniperJunosCommitOptions(), "commit"),
		"comment" => (new JuniperJunosCommitOptions { Comment = "c1" }, "commit comment \"c1\""),
		"check" => (new JuniperJunosCommitOptions { Check = true }, "commit check"),
		"confirmed" => (new JuniperJunosCommitOptions { Confirm = true, ConfirmDelay = 5 }, "commit confirmed 5"),
		_ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown kind of commit."),
	};

	/// <summary>Makes the device echo the commit line at once and print the reply, followed by the configuration prompt, after a delay.</summary>
	/// <param name="transport">The transport of the scripted device.</param>
	/// <param name="line">The commit line without its line end.</param>
	/// <param name="reply">The text the device prints.</param>
	/// <param name="delay">The time between the commit line and the reply.</param>
	private static void ReplyToCommitAfter(ScriptedDeviceTransport transport, string line, string reply, TimeSpan delay) =>
		transport.On(line + "\n", [new ScriptChunk(line + "\r\n"), new ScriptChunk(reply + "\r\n\r\n" + CONFIG_PROMPT, delay)]);

	#endregion
}
