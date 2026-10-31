// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Juniper;

/// <summary>
/// Tests of the options of a Junos commit (<see cref="JuniperJunosCommitOptions"/>): their defaults and the wait they carry, the combinations that are refused and the order in which they are judged, the plan the driver builds from them and how it agrees with the
/// plan of the request of the session, a hung check, and what the write gate is told about a trial commit.
/// </summary>
/// <remarks>
/// The options and the driver that takes them are internal to the package, so these tests belong to the test project of the package. Every expected text, wait and marker is written out here as a literal, and none is read from the package, so a change of one of
/// them is a deliberate change of a test.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class JuniperJunosCommitOptionsTests
{
	private const string DENIED_CODE = "gate.readonly";

	private const string PLAIN_SUCCESS = "commit complete";

	private const string CONFIRMED_SUCCESS = @"commit confirmed will be automatically rolled back in \d+ minutes";

	private const string CHECK_SUCCESS = "configuration check succeeds";

	private const string DELAY_WITHOUT_CONFIRM = "A confirm delay belongs to a confirmed commit, so the commit must be confirmed.";

	private const string DELAY_NOT_POSITIVE = "The confirm delay of a confirmed commit must be a positive number of minutes.";

	private const string CHECK_COMBINATION = "A commit check only validates the candidate, so it cannot be combined with a confirmed commit or a comment.";

	private static readonly TimeSpan _wait = TimeSpan.FromSeconds(45);

	private static readonly TimeSpan _negative = TimeSpan.FromSeconds(-1);

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	#region Properties

	/// <summary>
	/// Verifies the defaults of the options: no flag is set, no comment and no delay are given, and the wait for each reply of the commit is two minutes.
	/// </summary>
	[Fact]
	public void Options_ByDefault_AskForAPlainCommitThatWaitsTwoMinutes()
	{
		// Act
		JuniperJunosCommitOptions options = new();

		// Assert
		Assert.False(options.AndQuit);
		Assert.False(options.Check);
		Assert.False(options.Confirm);
		Assert.Null(options.Comment);
		Assert.Null(options.ConfirmDelay);
		Assert.Equal(TimeSpan.FromSeconds(120), options.ReadTimeout);
	}

	/// <summary>
	/// Verifies that the options refuse a negative read timeout when it is set (also through a <c>with</c> expression), name the property, and keep zero (no limit).
	/// </summary>
	[Fact]
	public void ReadTimeout_WhenNegative_ThrowsNamingTheProperty()
	{
		// Act
		ArgumentOutOfRangeException direct = Assert.Throws<ArgumentOutOfRangeException>(() => new JuniperJunosCommitOptions { ReadTimeout = _negative });
		ArgumentOutOfRangeException copied = Assert.Throws<ArgumentOutOfRangeException>(() => new JuniperJunosCommitOptions() with { ReadTimeout = _negative });

		// Assert
		Assert.All([direct, copied], static exception => Assert.Equal("ReadTimeout", exception.ParamName));
		Assert.Equal(TimeSpan.Zero, new JuniperJunosCommitOptions { ReadTimeout = TimeSpan.Zero }.ReadTimeout);
		Assert.Equal(TimeSpan.FromSeconds(1), new JuniperJunosCommitOptions { ReadTimeout = TimeSpan.FromSeconds(1) }.ReadTimeout);
	}

	#endregion

	#region Refused combinations

	/// <summary>
	/// Verifies that the options judge a delay before they judge the combination of a check with other options, so the reason that is reported is the delay whatever else the options hold: a delay without a trial, a delay that is not positive, and a check
	/// with a trial or a comment, each with the text of its own reason and the name of the argument.
	/// </summary>
	/// <param name="check">Whether the commit is a check.</param>
	/// <param name="confirm">Whether the commit is a trial.</param>
	/// <param name="confirmDelay">The delay in minutes, or <see langword="null"/>.</param>
	/// <param name="comment">The comment, or <see langword="null"/>.</param>
	/// <param name="expected">The text of the reason that is reported.</param>
	[Theory]
	[InlineData(false, false, 5, null, DELAY_WITHOUT_CONFIRM)]
	[InlineData(true, false, 5, "c", DELAY_WITHOUT_CONFIRM)]
	[InlineData(false, true, 0, null, DELAY_NOT_POSITIVE)]
	[InlineData(false, true, -3, null, DELAY_NOT_POSITIVE)]
	[InlineData(true, true, 0, "c", DELAY_NOT_POSITIVE)]
	[InlineData(true, true, null, null, CHECK_COMBINATION)]
	[InlineData(true, false, null, "c", CHECK_COMBINATION)]
	public void PlanOf_WithARefusedCombination_ThrowsTheReasonOfTheFirstRuleThatIsBroken(bool check, bool confirm, int? confirmDelay, string? comment, string expected)
	{
		// Arrange
		JuniperJunosDriver driver = new();
		JuniperJunosCommitOptions options = new() { Check = check, Confirm = confirm, ConfirmDelay = confirmDelay, Comment = comment };

		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => driver.PlanOf(options));

		// Assert
		Assert.Equal("options", exception.ParamName);
		Assert.StartsWith(expected, exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the plan and the commit refuse a missing argument first and name it: the options of the plan, and the session and the options of the commit.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task PlanOfAndCommitAsync_WithAMissingArgument_ThrowAndNameIt()
	{
		// Arrange
		JuniperJunosDriver driver = new();
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);

		// Act
		ArgumentNullException plan = Assert.Throws<ArgumentNullException>(() => driver.PlanOf(null!));
		ArgumentNullException noSession = await Assert.ThrowsAsync<ArgumentNullException>(() => driver.CommitAsync(null!, new JuniperJunosCommitOptions(), Ct));
		ArgumentNullException noOptions = await Assert.ThrowsAsync<ArgumentNullException>(() => driver.CommitAsync(session, null!, Ct));

		// Assert
		Assert.Equal("options", plan.ParamName);
		Assert.Equal("session", noSession.ParamName);
		Assert.Equal("options", noOptions.ParamName);
	}

	#endregion

	#region Plan

	/// <summary>
	/// Verifies, for each kind of Junos commit, every field of the plan: the plain commit and the check take the markers of the description and the wait of the options, and the trial takes the markers of the trial and the default wait of two minutes.
	/// </summary>
	[Fact]
	public void PlanOf_ForEveryVariant_HasEveryFieldOfTheDescription()
	{
		// Arrange
		JuniperJunosDriver driver = new();

		// Act
		CommitPlan plain = driver.PlanOf(new JuniperJunosCommitOptions { Comment = "nightly", ReadTimeout = _wait });
		CommitPlan check = driver.PlanOf(new JuniperJunosCommitOptions { Check = true, ReadTimeout = _wait });
		CommitPlan trial = driver.PlanOf(new JuniperJunosCommitOptions { Confirm = true, ConfirmDelay = 3, AndQuit = true });

		// Assert
		AssertFields(plain, "commit comment \"nightly\"", CommitVariant.Plain, _wait, PLAIN_SUCCESS);
		AssertFields(check, "commit check", CommitVariant.Check, _wait, CHECK_SUCCESS);
		AssertFields(trial, "commit confirmed 3 and-quit", CommitVariant.Confirmed, TimeSpan.FromMinutes(2), CONFIRMED_SUCCESS);
	}

	/// <summary>
	/// Pins the current plan of a commit that quits: its <c>LeavesMode</c> is false although the device leaves the configuration mode by itself. That is the intended value: the engine sends one more <c>exit configuration-mode</c> after
	/// the commit line only for a plan that leaves the mode, and <c>and-quit</c> has left it already, so a plan that said true would send a line that the operational mode rejects and could fail a commit that went through. The mode
	/// of the session comes from the prompt that the device shows, not from this flag.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithAndQuit_PlansNoLeaveOfTheModeAndSendsNoExitAfterTheCommit()
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;
		JuniperJunosDriver driver = new();

		// Act
		CommitPlan quitting = driver.PlanOf(new JuniperJunosCommitOptions { AndQuit = true });
		CommitPlan trialQuitting = driver.PlanOf(new JuniperJunosCommitOptions { Confirm = true, AndQuit = true });
		_ = await driver.CommitAsync(session, new JuniperJunosCommitOptions { AndQuit = true }, Ct);

		// Assert
		Assert.Equal("commit and-quit", quitting.Line);
		Assert.False(quitting.LeavesMode);
		Assert.False(trialQuitting.LeavesMode);
		Assert.DoesNotContain("exit configuration-mode\n", transport.Writes.Skip(writesAfterOpen));
		Assert.Contains("commit and-quit\n", transport.Writes);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that a wait of zero, which means no limit, is planned as a wait without a limit and not as zero: the plan of a commit whose options carry zero holds a wait that is longer than any wait of a commit that is given one.
	/// </summary>
	[Fact]
	public void PlanOf_WithAZeroReadTimeout_PlansAWaitWithoutALimit()
	{
		// Arrange
		JuniperJunosDriver driver = new();

		// Act
		CommitPlan unlimited = driver.PlanOf(new JuniperJunosCommitOptions { ReadTimeout = TimeSpan.Zero });
		CommitPlan limited = driver.PlanOf(new JuniperJunosCommitOptions { ReadTimeout = TimeSpan.FromSeconds(1) });

		// Assert
		Assert.Equal(TimeSpan.FromSeconds(1), limited.Timeout);
		Assert.True(unlimited.Timeout > TimeSpan.FromDays(1));
	}

	/// <summary>
	/// Verifies that the plan the driver builds from its options is the plan of the request of the session for the commits both can express: the line that reaches the device is the same, whichever way the commit is asked for, and the plan of the options has the
	/// variant, the wait, the marker of success and the flags of the commit of the description.
	/// </summary>
	/// <param name="comment">The comment, or <see langword="null"/>.</param>
	/// <param name="confirmMinutes">The delay of a trial commit in minutes, or <see langword="null"/> for none.</param>
	/// <param name="check">Whether the commit is a check.</param>
	/// <param name="line">The commit line that both ways write.</param>
	/// <param name="variant">The variant of the commit.</param>
	/// <param name="success">The marker of success of the variant.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData(null, null, false, "commit", CommitVariant.Plain, PLAIN_SUCCESS)]
	[InlineData("nightly", null, false, "commit comment \"nightly\"", CommitVariant.Plain, PLAIN_SUCCESS)]
	[InlineData(null, 5, false, "commit confirmed 5", CommitVariant.Confirmed, CONFIRMED_SUCCESS)]
	[InlineData(null, 1, false, "commit confirmed 1", CommitVariant.Confirmed, CONFIRMED_SUCCESS)]
	[InlineData(null, null, true, "commit check", CommitVariant.Check, CHECK_SUCCESS)]
	public async Task CommitAsync_ForACommitARequestCanExpress_WritesTheLineOfTheRequestAndPlansItsFields(string? comment, int? confirmMinutes, bool check, string line, CommitVariant variant, string success)
	{
		// Arrange
		JuniperJunosDriver driver = new();
		TimeSpan wait = TimeSpan.FromSeconds(90);
		CommitRequest request = new() { Comment = comment, ConfirmDelay = confirmMinutes is { } minutes ? TimeSpan.FromMinutes(minutes) : null, Check = check, Timeout = wait };
		JuniperJunosCommitOptions options = new() { Comment = comment, Confirm = confirmMinutes is not null, ConfirmDelay = confirmMinutes, Check = check, ReadTimeout = wait };
		JunosScript viaRequest = new();
		JunosScript viaOptions = new();
		ScriptedDeviceTransport requestTransport = viaRequest.Attach(_time);
		ScriptedDeviceTransport optionsTransport = viaOptions.Attach(_time);
		await using DeviceSession requestSession = await TestSessions.OpenAsync("juniper_junos", requestTransport, _time);
		await using DeviceSession optionsSession = await TestSessions.OpenAsync("juniper_junos", optionsTransport, _time);
		int requestWrites = requestTransport.Writes.Count;
		int optionsWrites = optionsTransport.Writes.Count;

		// Act
		_ = await requestSession.CommitAsync(request, Ct);
		_ = await driver.CommitAsync(optionsSession, options, Ct);
		CommitPlan plan = driver.PlanOf(options);

		// Assert
		Assert.Equal(line, Assert.Single(requestTransport.Writes.Skip(requestWrites), static write => write.StartsWith("commit", StringComparison.Ordinal)).TrimEnd('\n'));
		Assert.Equal(line, Assert.Single(optionsTransport.Writes.Skip(optionsWrites), static write => write.StartsWith("commit", StringComparison.Ordinal)).TrimEnd('\n'));
		Assert.Equal(line, plan.Line);
		AssertFields(plan, line, variant, wait, success);
	}

	/// <summary>
	/// Verifies that a commit only the options can express is planned with the markers of the description: a trial commit with a comment that leaves the configuration mode waits for the marker of the trial, and the words of its line stand in the fixed order.
	/// </summary>
	[Fact]
	public void PlanOf_ForACommitOnlyTheOptionsCanExpress_KeepsTheMarkersOfTheDescription()
	{
		// Arrange
		JuniperJunosDriver driver = new();

		// Act
		CommitPlan trial = driver.PlanOf(new JuniperJunosCommitOptions { Comment = "nightly", Confirm = true, ConfirmDelay = 3, AndQuit = true });

		// Assert
		Assert.Equal("commit confirmed 3 comment \"nightly\" and-quit", trial.Line);
		Assert.Equal([CONFIRMED_SUCCESS], trial.SuccessPatterns);
		Assert.Equal(CommitVariant.Confirmed, trial.Variant);
	}

	#endregion

	#region Hung check

	/// <summary>
	/// Verifies that a hung <c>commit check</c> (a dry run that changes nothing) stays a plain read timeout that can be repeated.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task CommitAsync_WhenACommitCheckHangs_IsAPlainReadTimeout()
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		transport.OnRegex("^commit.*", static match => [new ScriptChunk(match.Value + "\r\n")]);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		JuniperJunosDriver driver = new();

		// Act
		Exception failure = await Assert.ThrowsAnyAsync<DeviceReadTimeoutException>(() => driver.CommitAsync(session, new JuniperJunosCommitOptions { Check = true, ReadTimeout = TimeSpan.FromSeconds(20) }, Ct));

		// Assert
		Assert.IsType<DeviceReadTimeoutException>(failure);
		Assert.Empty(device.Commits);
	}

	#endregion

	#region Write gate

	/// <summary>
	/// Verifies that a trial commit that the driver builds from the options of its platform is shown to the gate as a trial whether or not the caller chose the time: the delay in minutes becomes a time span, and a trial that leaves the time to the device has no
	/// confirm time but is still a trial. A commit without a trial, and a check, show no detail.
	/// </summary>
	/// <param name="confirm">Whether the commit is a trial.</param>
	/// <param name="confirmMinutes">The delay in minutes, or <see langword="null"/> for the delay of the device.</param>
	/// <param name="check">Whether the commit is a check.</param>
	/// <param name="comment">The comment, or <see langword="null"/>.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData(true, null, false, null)]
	[InlineData(true, 5, false, null)]
	[InlineData(true, 15, false, "c1")]
	[InlineData(false, null, false, "c1")]
	[InlineData(false, null, true, null)]
	public async Task CommitAsync_WithTheOptions_TellsTheGateTheTrial(bool confirm, int? confirmMinutes, bool check, string? comment)
	{
		// Arrange
		RecordingGate gate = RecordingGate.Denying();
		JunosScript device = new(startInShell: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("juniper_junos", _time, writeGate: gate));
		JuniperJunosDriver driver = new();
		int writesAfterOpen = transport.Writes.Count;

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => driver.CommitAsync(session, new JuniperJunosCommitOptions { Confirm = confirm, ConfirmDelay = confirmMinutes, Check = check, Comment = comment }, Ct));

		// Assert
		GatedWrite write = Assert.Single(Assert.Single(gate.Requests).Writes);
		Assert.Equal(WriteKind.Commit, write.Kind);
		Assert.Equal(comment ?? string.Empty, write.Text);
		if (!confirm)
		{
			Assert.Null(write.Commit);
		}
		else
		{
			CommitDetail detail = Assert.IsType<CommitDetail>(write.Commit);
			Assert.True(detail.Confirmed);
			Assert.Equal(confirmMinutes is { } minutes ? TimeSpan.FromMinutes(minutes) : null, detail.ConfirmDelay);
			Assert.Null(detail.Label);
			Assert.False(detail.Replace);
			Assert.Empty(detail.PartialScope);
		}

		Assert.Empty(device.Commits);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
	}

	/// <summary>
	/// Verifies that a gate that refuses a trial commit stops the commit before it is written, also when the trial leaves the time to the device: the device is sent nothing, no commit is made, the refusal carries the reason code, and the shell state is still known.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task CommitAsync_WhenTheGateRefusesATrial_WritesNothing()
	{
		// Arrange
		RecordingGate gate = RecordingGate.DenyingTrial();
		JunosScript device = new(startInShell: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("juniper_junos", _time, writeGate: gate));
		JuniperJunosDriver driver = new();
		int writesAfterOpen = transport.Writes.Count;

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => driver.CommitAsync(session, new JuniperJunosCommitOptions { Confirm = true }, Ct));

		// Assert
		Assert.Contains(DENIED_CODE, refusal.Message, StringComparison.Ordinal);
		Assert.Empty(device.Commits);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that the gate that refuses a trial lets a commit that is not a trial run: the gate is told no detail for it, so the decision is made on the trial and not on the word <c>commit</c>.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task CommitAsync_WhenTheGateRefusesATrial_StillRunsACommitThatIsNotATrial()
	{
		// Arrange
		RecordingGate gate = RecordingGate.DenyingTrial();
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("juniper_junos", _time, writeGate: gate));
		JuniperJunosDriver driver = new();

		// Act
		_ = await driver.CommitAsync(session, new JuniperJunosCommitOptions { Comment = "c1" }, Ct);

		// Assert
		Assert.Equal(["commit comment \"c1\""], device.Commits);
		Assert.Single(gate.Requests);
	}

	#endregion

	private static void AssertFields(CommitPlan plan, string line, CommitVariant variant, TimeSpan timeout, string success)
	{
		Assert.Equal(line, plan.Line);
		Assert.Equal(variant, plan.Variant);
		Assert.Equal(timeout, plan.Timeout);
		Assert.Equal([success], plan.SuccessPatterns);
		Assert.False(plan.EmptyReplyIsSuccess);
		Assert.Empty(plan.Questions);
		Assert.False(plan.ProbePromptFirst);
		Assert.False(plan.LeavesMode);
	}

	/// <summary>A gate that records every request and answers with the function it was given; without one it allows everything.</summary>
	/// <param name="decide">Decides each request, or <see langword="null"/> to allow it.</param>
	private sealed class RecordingGate(Func<WriteGateRequest, CommandPolicyDecision>? decide = null) : ISessionWriteGate
	{
		private readonly List<WriteGateRequest> _requests = [];

		/// <summary>Gets the requests the gate got, in order.</summary>
		public List<WriteGateRequest> Requests => _requests;

		/// <inheritdoc/>
		public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken)
		{
			_requests.Add(request);
			return ValueTask.FromResult(decide is null ? CommandPolicyDecision.Allow() : decide(request));
		}

		/// <summary>Creates a gate that denies every request.</summary>
		/// <returns>The gate.</returns>
		public static RecordingGate Denying() => new(static _ => CommandPolicyDecision.Deny(DENIED_CODE));

		/// <summary>Creates a gate that denies a request when one of its writes is a trial commit, and allows the rest.</summary>
		/// <returns>The gate.</returns>
		public static RecordingGate DenyingTrial() =>
			new(static request => request.Writes.Any(static write => write.Commit is { } detail && detail.Confirmed) ? CommandPolicyDecision.Deny(DENIED_CODE) : CommandPolicyDecision.Allow());
	}
}
