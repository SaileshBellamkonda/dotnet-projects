// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps;

/// <summary>
/// Unit tests for <see cref="NetTillerConfigSteps"/> over a <see cref="FakeNetTillerClient"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class NetTillerConfigStepsTests
{
	private static readonly ConfigNormalizer _normalizer = TestNormalizers.Default;

	private static readonly string[] _lines = ["interface Gi0/1", "description uplink"];

	// A platform with a commit model and a save command, for the tests that ask for a commit and a save (a platform without a commit model refuses a commit before connecting).
	private const string COMMIT_MODEL_WITH_SAVE = "vyos";

	// The message of a mode failure that a test raises itself: the tests assert how the failure is mapped, not a sentence.
	private const string MODE_PROBLEM = "mode problem";

	private static async Task<StepFailureException> ThrowsFailureAsync(Func<Task> action)
		=> await Assert.ThrowsAsync<StepFailureException>(action).ConfigureAwait(true);

	private static Task<ConfigResult> Accept(string output = "ok", bool saved = false, bool committed = false)
		=> Task.FromResult(new ConfigResult { Output = output, Saved = saved, Committed = committed, Duration = TimeSpan.FromSeconds(2) });

	#region SendConfigV2Async

	/// <summary>
	/// Verifies that the request maps to Core options and the result maps back.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_Success_MapsOptionsAndResult()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnSendConfig = (_, _, _) => Accept("applied", saved: true, committed: true) };
		NetTillerConfigSteps steps = TestHarness.Configs(client, coreOptions: TestHarness.CoreOptions(o => o.DeviceType = COMMIT_MODEL_WITH_SAVE));
		DeviceConfigRequestV2 request = new(_lines)
		{
			Options = DeviceConfigOptions.SaveAfter | DeviceConfigOptions.CommitAfter,
			ReadTimeout = TimeSpan.FromSeconds(40),
			CommitComment = "change 4711",
		};

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(request, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(result.Applied);
		Assert.False(result.Skipped);
		Assert.False(result.ErrorDetected);
		Assert.Equal("applied", result.Output);
		Assert.True(result.Saved);
		Assert.True(result.Committed);
		Assert.False(result.RolledBack);

		(DeviceTarget target, IReadOnlyList<string> lines, ConfigOptions? options) = Assert.Single(client.Configs);
		Assert.Equal(TestHarness.HOST, target.Host);
		Assert.Null(target.Credentials);
		Assert.Equal(_lines, lines);
		Assert.True(options!.EnterConfigMode);
		Assert.True(options.ExitConfigMode);
		Assert.True(options.SaveAfter);
		Assert.True(options.CommitAfter);
		Assert.Equal("change 4711", options.CommitComment);
		Assert.Equal(TimeSpan.FromSeconds(40), options.ReadTimeout);
		Assert.Equal(new ConfigOptions().ErrorPattern, options.ErrorPattern);
	}

	/// <summary>
	/// Verifies that a push that asks for a save (and a commit) makes one call to Core and no separate save or commit: the Core
	/// session saves and commits inside that call and reports it, so a second save would save the configuration twice.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_SaveAfter_SavesOnlyThroughTheSingleConfigurationCall()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnSendConfig = (_, _, _) => Accept(saved: true, committed: true) };
		NetTillerConfigSteps steps = TestHarness.Configs(client, coreOptions: TestHarness.CoreOptions(o => o.DeviceType = COMMIT_MODEL_WITH_SAVE));

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines) { Options = DeviceConfigOptions.SaveAfter | DeviceConfigOptions.CommitAfter }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(result.Saved);
		Assert.True(result.Committed);
		(_, IReadOnlyList<string> lines, ConfigOptions? options) = Assert.Single(client.Configs);
		Assert.Equal(_lines, lines);
		Assert.True(options!.SaveAfter);
		Assert.True(options.CommitAfter);
		Assert.Empty(client.Commands);
		Assert.Empty(client.ConfigReads);
	}

	/// <summary>
	/// Verifies that without the save flag the push does not save, and the result says so.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_WithoutSaveAfter_DoesNotSave()
	{
		// Arrange
		FakeNetTillerClient client = new();
		NetTillerConfigSteps steps = TestHarness.Configs(client);

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines), TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.False(result.Saved);
		Assert.False(Assert.Single(client.Configs).Options!.SaveAfter);
	}

	/// <summary>
	/// Verifies that StayInConfigMode keeps the session in configuration mode and an error pattern is passed through.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_StayInConfigModeAndErrorPattern_AreMapped()
	{
		// Arrange
		FakeNetTillerClient client = new();
		NetTillerConfigSteps steps = TestHarness.Configs(client);

		// Act
		await steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines) { Options = DeviceConfigOptions.StayInConfigMode, ErrorPattern = "^% " }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		ConfigOptions options = Assert.Single(client.Configs).Options!;
		Assert.False(options.ExitConfigMode);
		Assert.Equal("^% ", options.ErrorPattern);
		Assert.False(options.SaveAfter);
		Assert.False(options.CommitAfter);
	}

	/// <summary>
	/// Verifies the opt-out flag: with no request <see cref="DeviceConfigRequestV2.ErrorPattern"/> and
	/// <see cref="DeviceConfigOptions.NoDefaultErrorPattern"/> set, the mapped Core options carry an explicit empty ErrorPattern (not
	/// null, which would ask Core for the driver's own default) on both the push and its in-session rollback.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_NoDefaultErrorPattern_OptsOutOnBothPushAndRollback()
	{
		// Arrange
		string[] rollback = ["interface Gi0/1", "no description"];
		int call = 0;
		FakeNetTillerClient client = new()
		{
			OnSendConfig = (_, _, _) => ++call == 1
				? Task.FromResult(new ConfigResult { Output = "% Invalid", ErrorDetected = true, ErrorLine = "bogus" })
				: Accept("rolled back"),
		};
		NetTillerConfigSteps steps = TestHarness.Configs(client);
		DeviceConfigRequestV2 request = new(_lines) { Options = DeviceConfigOptions.NoDefaultErrorPattern, RollbackCommands = rollback };

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(request, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(result.ErrorDetected);
		Assert.Equal(2, client.Configs.Count);
		Assert.Equal(string.Empty, client.Configs[0].Options!.ErrorPattern);
		Assert.Equal(string.Empty, client.Configs[1].Options!.ErrorPattern);
	}

	/// <summary>
	/// Verifies that an explicit request <see cref="DeviceConfigRequestV2.ErrorPattern"/> always wins over
	/// <see cref="DeviceConfigOptions.NoDefaultErrorPattern"/>: the flag has no effect once the request names its own pattern.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_NoDefaultErrorPatternWithAnExplicitPattern_TheExplicitPatternWins()
	{
		// Arrange
		FakeNetTillerClient client = new();
		NetTillerConfigSteps steps = TestHarness.Configs(client);
		DeviceConfigRequestV2 request = new(_lines) { Options = DeviceConfigOptions.NoDefaultErrorPattern, ErrorPattern = "^% " };

		// Act
		await steps.SendConfigV2Async(request, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal("^% ", Assert.Single(client.Configs).Options!.ErrorPattern);
	}

	/// <summary>
	/// Verifies that a rejection Core reports in its result is returned, not raised, by default.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_ErrorDetected_IsReportedInResult()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnSendConfig = (_, _, _) => Task.FromResult(new ConfigResult { Output = "% Invalid input", ErrorDetected = true, ErrorLine = "bogus" }) };
		NetTillerConfigSteps steps = TestHarness.Configs(client);

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines), TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.False(result.Applied);
		Assert.True(result.ErrorDetected);
		Assert.Equal("bogus", result.ErrorLine);
		Assert.Equal("% Invalid input", result.Output);
	}

	/// <summary>
	/// Verifies that OnErrorRaiseException raises a non-retriable rejection naming the line, and that a rejection of the second line (the first was accepted,
	/// and there are no rollback commands) says in its reason that the device may hold part of the change.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_ErrorDetectedWithRaise_ThrowsConfigRejected()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnSendConfig = (_, _, _) => Task.FromResult(new ConfigResult { Output = "% Invalid input", ErrorDetected = true, ErrorLine = "bogus" }) };
		NetTillerConfigSteps steps = TestHarness.Configs(client);

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.SendConfigV2Async(
			new DeviceConfigRequestV2(_lines) { Options = DeviceConfigOptions.OnErrorRaiseException }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal("[NT:ConfigRejected] [NT:Rollback=Unknown] [NT:Partial=Yes] The device rejected the configuration line 'bogus'. Configuration lines had been accepted and no rollback commands were requested, so the device may hold part of the change.", failure.Message);
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
		Assert.True(NetTillerFailure.IsPartiallyApplied(failure));
	}

	/// <summary>
	/// Verifies that a rejection Core raises as an exception is returned in the result unless OnErrorRaiseException is set.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_CoreConfigException_IsConvertedToResult()
	{
		// Arrange
		FakeNetTillerClient client = new()
		{
			OnSendConfig = (_, _, _) => throw new DeviceConfigException("x") { Command = "bogus", MatchedError = "% Invalid", Output = "partial output" },
		};
		NetTillerConfigSteps steps = TestHarness.Configs(client);

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines), TestContext.Current.CancellationToken).ConfigureAwait(true);
		StepFailureException failure = await ThrowsFailureAsync(() => steps.SendConfigV2Async(
			new DeviceConfigRequestV2(_lines) { Options = DeviceConfigOptions.OnErrorRaiseException }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.True(result.ErrorDetected);
		Assert.Equal("bogus", result.ErrorLine);
		Assert.Equal("partial output", result.Output);
		Assert.StartsWith("[NT:ConfigRejected]", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a rejection that names no line index is taken for the last line only when the command it names is that line, also when a session that redacts its output names it with spans masked as the built-in rules mask them.
	/// </summary>
	/// <param name="named">The command that the exception names.</param>
	/// <param name="linesSent">The reported count of sent lines: one when the line itself was rejected, zero when a step after it was.</param>
	[Theory]
	[InlineData("username bob secret <redacted>", 1)]
	[InlineData("username <redacted> secret <redacted>", 0)]
	[InlineData("<redacted>", 0)]
	[InlineData("enable secret <redacted>", 0)]
	[InlineData("commit", 0)]
	public async Task SendConfigV2Async_RejectionNamingARedactedLine_IsTheRejectionOfThatLine(string named, int linesSent)
	{
		// Arrange
		FakeNetTillerClient client = new() { OnSendConfig = (_, _, _) => throw new DeviceConfigException("x") { Command = named } };
		NetTillerConfigSteps steps = TestHarness.Configs(client, coreOptions: TestHarness.CoreOptions(o => o.DeviceType = COMMIT_MODEL_WITH_SAVE));

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(new DeviceConfigRequestV2(["username bob secret HUNTER2VALUE"]) { Options = DeviceConfigOptions.CommitAfter }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(result.ErrorDetected);
		Assert.Equal(linesSent, result.LinesSent);
	}

	/// <summary>
	/// Verifies where a rejection that names no line index is placed, with a rollback requested: the last sent line is the rejected one only when the name is exactly that line, as it is or with the built-in redaction; a command
	/// that is no line is the step after the lines, and a rollback undoes them. A name with a mask that is not exactly the redaction of the last line and of no other leaves the position unknown: no rollback is sent, and the
	/// reported count does not claim that no earlier line is there.
	/// </summary>
	/// <param name="named">The command that the exception names.</param>
	/// <param name="sent">The sent lines, separated by a bar.</param>
	/// <param name="rollbacks">The number of rollback sends.</param>
	/// <param name="linesSent">The reported count of sent lines.</param>
	[Theory]
	[InlineData("username bob secret <redacted>", "username bob secret HUNTER2VALUE", 0, 1)]
	[InlineData("write memory", "username bob secret HUNTER2VALUE", 1, 0)]
	[InlineData("<redacted>", "username bob secret HUNTER2VALUE", 0, 0)]
	[InlineData("enable secret <redacted>", "username bob secret HUNTER2VALUE", 0, 0)]
	[InlineData("username <redacted> secret <redacted>", "username bob secret HUNTER2VALUE", 0, 0)]
	[InlineData("username bob secret <redacted>", "username bob secret HUNTER2VALUE|username bob secret OTHERVALUE9", 0, 2)]
	[InlineData("username bob secret <redacted>", "username bob secret HUNTER2VALUE|hostname r1", 0, 2)]
	public async Task SendConfigV2Async_RejectionNamingACommandWithoutALineIndex_RollsBackOnlyWhenThePositionIsKnown(string named, string sent, int rollbacks, int linesSent)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(sent);
		int call = 0;
		FakeNetTillerClient client = new() { OnSendConfig = (_, _, _) => ++call == 1 ? throw new DeviceConfigException("x") { Command = named } : Accept() };
		NetTillerConfigSteps steps = TestHarness.Configs(client);

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(new DeviceConfigRequestV2(sent.Split('|')) { Options = DeviceConfigOptions.SaveAfter, RollbackCommands = ["no username bob"] }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(result.ErrorDetected);
		Assert.Equal(rollbacks > 0, result.RolledBack);
		Assert.Equal(1 + rollbacks, client.Configs.Count);
		Assert.Equal(linesSent, result.LinesSent);
	}

	/// <summary>
	/// Verifies that a name that is nothing but a mask places nothing, also when exactly one sent line is redacted to a mask whole: the position is unknown, and a raised failure says that the device may hold the change.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_RejectionNamingOnlyTheMask_IsRaisedWithAnUnknownRollbackOutcome()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnSendConfig = (_, _, _) => throw new DeviceConfigException("x") { Command = "<redacted>" } };
		NetTillerConfigSteps steps = TestHarness.Configs(client);
		string longLine = "password " + new string('x', 4200);

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.SendConfigV2Async(
			new DeviceConfigRequestV2([longLine]) { Options = DeviceConfigOptions.SaveAfter | DeviceConfigOptions.OnErrorRaiseException, RollbackCommands = ["no password"] }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:ConfigRejected] [NT:Rollback=Unknown] ", failure.Message, StringComparison.Ordinal);
		Assert.Equal(NetTillerRollbackOutcome.Unknown, NetTillerFailure.GetRollbackOutcome(failure));
		Assert.Single(client.Configs);
	}

	/// <summary>
	/// Verifies that when it cannot be told which step the device refused, a failure on a platform that discards its candidate says so, and does not report a refused commit.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_UnknownStepOnADiscardedCandidate_IsNotReportedAsARefusedCommit()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnSendConfig = (_, _, _) => throw new DeviceConfigException("x") { Command = "<redacted>" } };
		NetTillerConfigSteps steps = TestHarness.Configs(client, coreOptions: TestHarness.CoreOptions(o => o.DeviceType = COMMIT_MODEL_WITH_SAVE));

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.SendConfigV2Async(
			new DeviceConfigRequestV2(["username bob secret HUNTER2VALUE"]) { Options = DeviceConfigOptions.CommitAfter | DeviceConfigOptions.OnErrorRaiseException, RollbackCommands = ["no username bob"] }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.DoesNotContain("refused the commit", failure.Message, StringComparison.Ordinal);
		Assert.EndsWith(" Whether the device refused a configuration line or a later step could not be told. The accepted configuration lines were held only in a candidate configuration that is discarded when the session ends, so the rollback commands were not run.", failure.Message, StringComparison.Ordinal);
		Assert.Equal(NetTillerRollbackOutcome.NotNeeded, NetTillerFailure.GetRollbackOutcome(failure));
		Assert.Single(client.Configs);
	}

	/// <summary>
	/// Verifies that SkipOutput hides the output on success and OnErrorReturnOutput brings it back for a rejection.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_OutputFlags_ControlOutput()
	{
		// Arrange
		bool reject = false;
		FakeNetTillerClient client = new() { OnSendConfig = (_, _, _) => Task.FromResult(new ConfigResult { Output = "device output", ErrorDetected = reject, ErrorLine = reject ? "bogus" : null }) };
		NetTillerConfigSteps steps = TestHarness.Configs(client);

		// Act
		DeviceConfigResultV2 quiet = await steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines) { Options = DeviceConfigOptions.SkipOutput }, TestContext.Current.CancellationToken).ConfigureAwait(true);
		reject = true;
		DeviceConfigResultV2 hidden = await steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines) { Options = DeviceConfigOptions.SkipOutput }, TestContext.Current.CancellationToken).ConfigureAwait(true);
		DeviceConfigResultV2 revealed = await steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines) { Options = DeviceConfigOptions.SkipOutput | DeviceConfigOptions.OnErrorReturnOutput }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Null(quiet.Output);
		Assert.Null(hidden.Output);
		Assert.Equal("device output", revealed.Output);
	}

	/// <summary>
	/// Verifies truncation and secret scrubbing of the returned output.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_Output_IsScrubbedAndTruncated()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnSendConfig = (_, _, _) => Accept($"password {TestHarness.PASSWORD} accepted, then a very long tail") };
		NetTillerConfigSteps steps = TestHarness.Configs(client, TestHarness.StepOptions(o => o.MaxOutputLength = 21));

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines), TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal("password *** accepted", result.Output);
		Assert.True(result.OutputTruncated);
	}

	/// <summary>
	/// Verifies that a confirmed commit is refused before any device call.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_ConfirmedCommit_FailsUnsupported()
	{
		// Arrange
		FakeNetTillerClient client = new();
		NetTillerConfigSteps steps = TestHarness.Configs(client);

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines) { ConfirmedCommitMinutes = 5 }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:Unsupported]", failure.Message, StringComparison.Ordinal);
		Assert.Empty(client.Configs);
	}

	/// <summary>
	/// Verifies the request bounds and argument guards.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_InvalidRequests_Fail()
	{
		// Arrange
		FakeNetTillerClient client = new();
		NetTillerConfigSteps steps = TestHarness.Configs(client, TestHarness.StepOptions(o => o.MaxCommandsPerRequest = 2));

		// Act and Assert
		await Assert.ThrowsAsync<ArgumentNullException>(() => steps.SendConfigV2Async(null!, TestContext.Current.CancellationToken)).ConfigureAwait(true);
		await Assert.ThrowsAsync<ArgumentNullException>(() => steps.SendConfigV2Async(new DeviceConfigRequestV2(null!), TestContext.Current.CancellationToken)).ConfigureAwait(true);
		StepFailureException noLines = await ThrowsFailureAsync(() => steps.SendConfigV2Async(new DeviceConfigRequestV2([]), TestContext.Current.CancellationToken)).ConfigureAwait(true);
		StepFailureException nullLine = await ThrowsFailureAsync(() => steps.SendConfigV2Async(new DeviceConfigRequestV2(["a", null!]), TestContext.Current.CancellationToken)).ConfigureAwait(true);
		StepFailureException blankGuard = await ThrowsFailureAsync(() => steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines) { Guard = new DeviceConfigGuardV2(" ") }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		StepFailureException tooMany = await ThrowsFailureAsync(() => steps.SendConfigV2Async(new DeviceConfigRequestV2(["a", "b", "c"]), TestContext.Current.CancellationToken)).ConfigureAwait(true);
		StepFailureException tooManyRollback = await ThrowsFailureAsync(() => steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines) { RollbackCommands = ["a", "b", "c"] }, TestContext.Current.CancellationToken)).ConfigureAwait(true);
		Assert.StartsWith("[NT:Unsupported]", tooMany.Message, StringComparison.Ordinal);
		Assert.StartsWith("[NT:Unsupported]", tooManyRollback.Message, StringComparison.Ordinal);

		// A request that no retry can fix is Unsupported, never a bare ArgumentException (which carries no code, so a retry policy that retries what it does not know would repeat it).
		Assert.Equal("[NT:Unsupported] At least one command must be supplied.", noLines.Message);
		Assert.Equal("[NT:Unsupported] A command must not be null.", nullLine.Message);
		Assert.Equal("[NT:Unsupported] The guard command must not be blank.", blankGuard.Message);
		Assert.All((StepFailureException[])[noLines, nullLine, blankGuard], static failure => Assert.True(NetTillerFailure.IsNonRetriable(failure)));
		Assert.Empty(client.Configs);
	}

	#endregion
}
