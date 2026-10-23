// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Acme;

/// <summary>
/// The Acme driver at work on a scripted device: a driver that a package outside NetTiller wrote from the public surface runs the dialog login, prepares the session, enters the privileged mode, commits from a plan of its own and
/// through the gate-admitting wrapper, says what the device holds after a rejected line, and saves with an answer. The session, the registry and the driver are the real ones; only the device is scripted.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "CA2007:Consider calling ConfigureAwait on the awaited task", Justification = "Test code: xUnit1030 forbids ConfigureAwait(false) in test methods and the implicit disposal of an 'await using' declaration cannot be configured.")]
public sealed partial class AcmeDriverTests
{
	private const int DEFAULT_OUTPUT_LIMIT = 16_777_216;

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static ConfigOptions StaysInConfigMode => new() { ExitConfigMode = false };

	private Task<DeviceSession> OpenAsync(AcmeDriverDevice device, string password = AcmeDriverDevice.PASSWORD, string secret = AcmeDriverDevice.SECRET, ISessionWriteGate? gate = null, bool dialog = false, int? maxBufferedOutput = null, bool? verifyEcho = null) =>
		DeviceSession.CreateAsync(
			device,
			new DeviceConnectionOptions
			{
				Host = "acme.example.com",
				Port = 22,
				DeviceType = AcmePlatform.NAME,
				Username = "netops",
				Password = password,
				PrivilegedModeSecret = secret,
				TimeProvider = _time,
				ReadTimeout = TimeSpan.FromSeconds(10),
				ConfigReadTimeout = TimeSpan.FromSeconds(15),
				DriverRegistry = AcmeDriverRegistry.Build(),
				WriteGate = gate,
				VerifyCommandEchoOverride = verifyEcho,
				MaxBufferedOutputLength = maxBufferedOutput ?? DEFAULT_OUTPUT_LIMIT,
				Transport = dialog ? TransportDescriptor.ForTelnetLike() : TransportDescriptor.ForSshLike(),
			},
			Ct);

	#region Login and preparation

	/// <summary>
	/// Verifies that the login dialog of the driver answers the tenant, the user name and the password, each once and in the order the device asks, and that the session is ready afterwards.
	/// </summary>
	[Fact]
	public async Task DialogLoginAsync_WithATenantQuestionBeforeTheCredentials_AnswersEachQuestionOnce()
	{
		// Arrange
		await using AcmeDriverDevice device = new(_time, loginDialog: true, privileged: false);

		// Act
		await using DeviceSession session = await OpenAsync(device, dialog: true);

		// Assert
		Assert.Equal(["lab"], device.Tenants);
		Assert.Equal(["netops"], device.UserNames);
		Assert.Equal(1, device.Writes.Count(static write => write.StartsWith("lab", StringComparison.Ordinal)));
		Assert.Equal(AcmePlatform.USER_PROMPT, device.Prompt);
		Assert.False(await session.IsEnabledAsync(Ct));
	}

	/// <summary>
	/// Verifies that a device that refuses the password ends the login with an authentication failure whose message is the driver's fixed text, after the password was typed once.
	/// </summary>
	[Fact]
	public async Task DialogLoginAsync_WhenTheDeviceRefusesThePassword_ThrowsAnAuthenticationFailureAfterTypingItOnce()
	{
		// Arrange
		await using AcmeDriverDevice device = new(_time, loginDialog: true);

		// Act
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => OpenAsync(device, password: "wrong-password", dialog: true));

		// Assert
		Assert.Equal("The Acme device refused the credentials.", failure.Message);
		Assert.Equal(1, device.Writes.Count(static write => write.StartsWith("wrong-password", StringComparison.Ordinal)));
		Assert.Single(device.UserNames);
	}

	/// <summary>
	/// Verifies that a device that asks for the user name again, without saying why, is not answered again: the user name and the password are typed once and the login fails.
	/// </summary>
	[Fact]
	public async Task DialogLoginAsync_WhenTheDeviceAsksForTheCredentialsAgain_DoesNotTypeThemAgain()
	{
		// Arrange
		await using AcmeDriverDevice device = new(_time, loginDialog: true) { ReasksSilently = true };

		// Act
		await Assert.ThrowsAnyAsync<NetTillerException>(() => OpenAsync(device, password: "wrong-password", dialog: true));

		// Assert
		Assert.Single(device.UserNames);
		Assert.Equal(1, device.Writes.Count(static write => write.StartsWith("wrong-password", StringComparison.Ordinal)));
	}

	/// <summary>
	/// Verifies that the driver prepares the session with the steps of the description first and the steps it keeps of its own second.
	/// </summary>
	[Fact]
	public async Task PrepareAsync_RunsTheStepsOfTheDescriptionBeforeTheStepsOfThePlatform()
	{
		// Arrange
		await using AcmeDriverDevice device = new(_time);

		// Act
		await using DeviceSession session = await OpenAsync(device);

		// Assert
		Assert.Equal(["terminal length 0\n", "terminal width 200\n"], device.Writes.Where(static write => write.StartsWith("terminal", StringComparison.Ordinal)));
	}

	/// <summary>
	/// Verifies that the driver fails the preparation of a session whose first read reached the output limit, with the limit exception: a flow never draws a conclusion from truncated text.
	/// </summary>
	[Fact]
	public async Task PrepareAsync_WhenTheFirstReadReachesTheOutputLimit_FailsWithTheLimitException()
	{
		// Arrange
		await using AcmeDriverDevice device = new(_time, banner: new string('x', 200));

		// Act
		_ = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => OpenAsync(device, maxBufferedOutput: 64));

		// Assert
		Assert.DoesNotContain(device.Writes, static write => write.StartsWith("terminal", StringComparison.Ordinal));
	}

	#endregion

	#region The privileged mode

	/// <summary>
	/// Verifies that the privileged query of the session reads the prompt: false in the user mode, true once the hook of the driver entered the privileged mode with the secret, and still true in the configuration mode.
	/// </summary>
	[Fact]
	public async Task IsEnabledAsync_FollowsThePromptOfTheDevice()
	{
		// Arrange
		await using AcmeDriverDevice device = new(_time, privileged: false);
		await using DeviceSession session = await OpenAsync(device);
		bool before = await session.IsEnabledAsync(Ct);

		// Act
		_ = await new AcmeDriver().EnableAsync(session, Ct);
		bool enabled = await session.IsEnabledAsync(Ct);
		_ = await session.EnterConfigModeAsync(null, Ct);
		bool inConfig = await session.IsEnabledAsync(Ct);

		// Assert
		Assert.False(before);
		Assert.True(enabled);
		Assert.True(inConfig);
		Assert.Equal(AcmePlatform.CONFIG_PROMPT, device.Prompt);
	}

	/// <summary>
	/// Verifies that the facade query that tells a privileged mode from the others answers for each mode the device shows: the user mode, the privileged mode, and the configuration mode.
	/// </summary>
	[Fact]
	public async Task HoldsPrivilegesAsync_InEachModeOfTheDevice_TellsTheUserModeFromTheOthers()
	{
		// Arrange
		await using AcmeDriverDevice device = new(_time, privileged: false);
		await using DeviceSession session = await OpenAsync(device);
		AcmeDriver driver = new();

		// Act
		bool user = await AcmeDriver.HoldsPrivilegesAsync(session, Ct);
		_ = await driver.EnableAsync(session, Ct);
		bool enabled = await AcmeDriver.HoldsPrivilegesAsync(session, Ct);
		_ = await session.EnterConfigModeAsync(null, Ct);
		bool config = await AcmeDriver.HoldsPrivilegesAsync(session, Ct);

		// Assert
		Assert.False(user);
		Assert.True(enabled);
		Assert.True(config);
	}

	/// <summary>
	/// Verifies that a refused enable secret fails with the message the driver chose for its platform, and leaves the device in the user mode.
	/// </summary>
	[Fact]
	public async Task EnableAsync_WhenTheDeviceRefusesTheSecret_FailsWithTheMessageOfThePlatform()
	{
		// Arrange
		await using AcmeDriverDevice device = new(_time, privileged: false);
		await using DeviceSession session = await OpenAsync(device, secret: "not-the-secret");

		// Act
		DeviceModeException failure = await Assert.ThrowsAsync<DeviceModeException>(() => new AcmeDriver().EnableAsync(session, Ct));

		// Assert
		Assert.Equal("The Acme device refused the enable secret.", failure.Message);
		Assert.Equal(AcmePlatform.USER_PROMPT, device.Prompt);
	}

	#endregion

	#region The commit

	/// <summary>
	/// Verifies that a commit that asks for a trial time runs the plan the driver built itself: the line carries the trial time rounded up to whole seconds, the lines waiting in the block are applied, and the mode is left.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithATrialTime_RunsThePlanOfTheDriverAndLeavesTheMode()
	{
		// Arrange
		await using AcmeDriverDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device);
		_ = await session.SendConfigAsync(["add one"], StaysInConfigMode, Ct);

		// Act
		string output = await session.CommitAsync(new CommitRequest { ConfirmDelay = TimeSpan.FromSeconds(29.2) }, Ct);

		// Assert
		Assert.Equal(["commit trial 30"], device.Commits);
		Assert.Equal(["add one"], device.Running);
		Assert.Empty(device.Block);
		Assert.Contains("trial commit started", output, StringComparison.Ordinal);
		Assert.Equal(AcmePlatform.ENABLE_PROMPT, device.Prompt);
	}

	/// <summary>
	/// Verifies that a wait of zero means without a limit for the plan of the driver, as it does for the base commit: the commit is not cut short by a read that has no time.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithAnUnlimitedWait_ReadsTheReplyOfThePlanOfTheDriver()
	{
		// Arrange
		await using AcmeDriverDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device);
		_ = await session.SendConfigAsync(["add one"], StaysInConfigMode, Ct);

		// Act
		string output = await session.CommitAsync(new CommitRequest { ConfirmDelay = TimeSpan.FromSeconds(30), Timeout = TimeSpan.Zero }, Ct);

		// Assert
		Assert.Equal(["commit trial 30"], device.Commits);
		Assert.Contains("trial commit started", output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a plain commit that carries a comment is the base commit of the library: the comment goes into the template of the description.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithAComment_WritesTheCommentTemplateOfTheDescription()
	{
		// Arrange
		await using AcmeDriverDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device);
		_ = await session.SendConfigAsync(["add one"], StaysInConfigMode, Ct);

		// Act
		_ = await session.CommitAsync("ticket 42", Ct);

		// Assert
		Assert.Equal(["commit comment \"ticket 42\""], device.Commits);
	}

	/// <summary>
	/// Verifies that the commit that goes through the gate-admitting wrapper writes the label of the driver, and that the gate was asked about it once, with the comment as the text and the label as the detail.
	/// </summary>
	[Fact]
	public async Task CommitLabelledAsync_ThroughTheWrapper_AsksTheGateOnceAndCommits()
	{
		// Arrange
		RecordingGate gate = new(denyCommits: false);
		await using AcmeDriverDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device, gate: gate);
		_ = await session.SendConfigAsync(["add one"], StaysInConfigMode, Ct);
		gate.Asked.Clear();

		// Act
		string output = await new AcmeDriver().CommitLabelledAsync(session, "blue", "ticket-42", Ct);

		// Assert
		GatedWrite asked = Assert.Single(gate.Asked);
		Assert.Equal(WriteKind.Commit, asked.Kind);
		Assert.Equal("ticket-42", asked.Text);
		Assert.Equal("blue", asked.Commit?.Label);
		Assert.Equal(["commit label blue"], device.Commits);
		Assert.Equal(["add one"], device.Running);
		Assert.Contains("commit complete", output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a gate that refuses commits stops the commit of the wrapper before anything is written: the wrapper is the one place where the session admits a commit that a driver built.
	/// </summary>
	[Fact]
	public async Task CommitLabelledAsync_WhenTheGateRefusesCommits_WritesNothing()
	{
		// Arrange
		RecordingGate gate = new(denyCommits: true);
		await using AcmeDriverDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device, gate: gate);
		int writtenBefore = device.Writes.Count;

		// Act
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => new AcmeDriver().CommitLabelledAsync(session, "blue", null, Ct));

		// Assert
		Assert.Equal(writtenBefore, device.Writes.Count);
		Assert.Empty(device.Commits);
		Assert.Contains(gate.Asked, static write => write.Kind == WriteKind.Commit);
	}

	/// <summary>
	/// Verifies that a comment the platform cannot place on a commit line is refused with the reason of the description, before anything is written.
	/// </summary>
	[Fact]
	public async Task CommitLabelledAsync_WithACommentTheCommitLineCannotCarry_IsRefusedBeforeAnythingIsWritten()
	{
		// Arrange
		await using AcmeDriverDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device);
		int writtenBefore = device.Writes.Count;

		// Act
		ArgumentException failure = await Assert.ThrowsAsync<ArgumentException>(() => new AcmeDriver().CommitLabelledAsync(session, "blue", "say \"no\"", Ct));

		// Assert
		Assert.StartsWith("The commit comment must not contain control characters or any of the characters \".", failure.Message, StringComparison.Ordinal);
		Assert.Equal("comment", failure.ParamName);
		Assert.Equal(writtenBefore, device.Writes.Count);
	}

	/// <summary>
	/// Verifies that the driver reads what the engine knows of the shell: a healthy session is vouched for, and a session whose commit the device never answered is not, for the session and for the context the driver reads.
	/// </summary>
	[Fact]
	public async Task VouchesForTheShellAsync_AfterACommitTheDeviceNeverAnswered_IsFalse()
	{
		// Arrange
		await using AcmeDriverDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device);
		bool before = await AcmeDriver.VouchesForTheShellAsync(session, Ct);
		_ = await session.SendConfigAsync(["add one"], StaysInConfigMode, Ct);
		device.HangsOnCommit = true;

		// Act
		await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(() => session.CommitAsync(cancellationToken: Ct));

		bool after = await AcmeDriver.VouchesForTheShellAsync(session, Ct);

		// Assert
		Assert.True(before);
		Assert.False(session.IsShellStateKnown);
		Assert.False(after);
	}

	#endregion

	#region The rejection of a line

	/// <summary>
	/// Verifies, for each shape of a rejected send, how many of the leading lines the driver says the device holds: the lines that take effect at once stay, the lines of the block go with the mode, and a mix that is not a leading run is not known.
	/// </summary>
	/// <param name="lines">The lines of the send, separated by a bar; the last one is the rejected line.</param>
	/// <param name="cleanup">What became of the configuration mode.</param>
	/// <param name="discardFailed">Whether the discard was cut off.</param>
	/// <param name="expected">The number of leading lines the device holds, or <see langword="null"/> when that is not known.</param>
	[Theory]
	[InlineData("set a|set b|bad c", RejectionCleanup.Left, false, 2)]
	[InlineData("set a|add b|bad c", RejectionCleanup.Left, false, 1)]
	[InlineData("add a|add b|bad c", RejectionCleanup.Left, false, 0)]
	[InlineData("add a|set b|bad c", RejectionCleanup.Left, false, null)]
	[InlineData("set a|add b|add c|bad d", RejectionCleanup.Left, false, 1)]
	[InlineData("set a|add b|bad c", RejectionCleanup.NotAttempted, false, 2)]
	[InlineData("set a|add b|bad c", RejectionCleanup.Failed, false, null)]
	[InlineData("set a|add b|bad c", RejectionCleanup.Left, true, null)]
	[InlineData("set a|commit|bad c", RejectionCleanup.Left, false, null)]
	public void RetainedLineCountAfterRejection_ForTheShapeOfTheSend_FollowsTheBlockRule(string lines, RejectionCleanup cleanup, bool discardFailed, int? expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(lines);
		string[] commands = lines.Split('|');
		RejectedSend rejected = new(commands, commands.Length - 1, DiscardConfirmed: false, discardFailed, cleanup);

		// Act
		int? retained = new AcmeDriver().RetainedAfter(rejected);

		// Assert
		Assert.Equal(expected, retained);
	}

	/// <summary>
	/// Verifies that the session asks the driver after a rejected line and reports its answer: the engine leaves the mode, the lines that took effect stay on the device, the block is gone, and the count in the exception is the one of the driver.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenALineIsRejectedAndTheModeIsLeft_ReportsTheCountOfTheDriver()
	{
		// Arrange
		await using AcmeDriverDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device);

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync(["set a", "add b", "bad c"], new ConfigOptions { CommitAfter = true }, Ct));

		// Assert
		Assert.Equal(2, failure.LineIndex);
		Assert.Equal(1, failure.RetainedLineCount);
		Assert.Equal(["set a"], device.Running);
		Assert.Empty(device.Block);
		Assert.Equal(["bad c"], device.Rejected);
	}

	/// <summary>
	/// Verifies that a send that stays in the configuration mode keeps what it wrote: the driver counts every line before the rejected one.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenALineIsRejectedAndTheModeIsNotLeft_CountsEveryLineBeforeIt()
	{
		// Arrange
		await using AcmeDriverDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device);

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync(["set a", "add b", "bad c"], StaysInConfigMode, Ct));

		// Assert
		Assert.Equal(2, failure.RetainedLineCount);
		Assert.Equal(["add b"], device.Block);
	}

	#endregion

	#region The save

	/// <summary>
	/// Verifies that a save with an answer types only the first letter of the answer, in capitals, to the question of the device, and that a device that reads a yes reports the save as done.
	/// </summary>
	[Fact]
	public async Task SaveWithAnswerAsync_WithAnAnswerOfSeveralLetters_TypesTheFirstLetterToTheQuestion()
	{
		// Arrange
		await using AcmeDriverDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device);

		// Act
		string output = await new AcmeDriver().SaveAnsweringAsync(session, "Yes please", Ct);

		// Assert
		Assert.Equal(["Y"], device.SaveAnswers);
		Assert.Contains("saved", output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the answer decides what the device does: a no is typed as a no, the device does not save, and the reply holds no marker of success, so the save fails.
	/// </summary>
	[Fact]
	public async Task SaveWithAnswerAsync_WithANo_IsTypedAsANoAndTheSaveFails()
	{
		// Arrange
		await using AcmeDriverDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device);

		// Act
		await Assert.ThrowsAsync<DeviceConfigException>(() => new AcmeDriver().SaveAnsweringAsync(session, "No", Ct));

		// Assert
		Assert.Equal(["N"], device.SaveAnswers);
	}

	/// <summary>
	/// Verifies that a save that names no answer types the response of the description.
	/// </summary>
	[Fact]
	public async Task SaveWithAnswerAsync_WithNoAnswer_TypesTheResponseOfTheDescription()
	{
		// Arrange
		await using AcmeDriverDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device);

		// Act
		_ = await new AcmeDriver().SaveAnsweringAsync(session, null, Ct);

		// Assert
		Assert.Equal(["Y"], device.SaveAnswers);
	}

	#endregion

	#region The line of the facade

	/// <summary>
	/// Verifies that a line sent through the facade returns the text that arrived: the echo, the reply and the prompt that ended the read.
	/// </summary>
	[Fact]
	public async Task SendAsync_ThroughTheFacade_ReturnsTheEchoTheReplyAndThePrompt()
	{
		// Arrange
		await using AcmeDriverDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device);

		// Act
		string text = await AcmeDriver.SendAsync(session, "show version", Ct);

		// Assert
		Assert.Equal("show version\nAcme CLI 1.0\nacme#", text);
	}

	#endregion

	/// <summary>A write gate that records what it was asked and, when told to, refuses a commit.</summary>
	private sealed class RecordingGate(bool denyCommits) : ISessionWriteGate
	{
		/// <summary>Gets the writes the gate was asked about, in order.</summary>
		internal List<GatedWrite> Asked { get; } = [];

		/// <inheritdoc/>
		public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken)
		{
			ArgumentNullException.ThrowIfNull(request);

			Asked.AddRange(request.Writes);
			return ValueTask.FromResult(denyCommits && request.Writes.Any(static write => write.Kind == WriteKind.Commit) ? CommandPolicyDecision.Deny("no_commit") : CommandPolicyDecision.Allow());
		}
	}
}
