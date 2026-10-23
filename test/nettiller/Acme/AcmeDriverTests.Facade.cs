// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Acme;

/// <content>
/// The wrappers and the flows that the driver base class gives a driver, one argument at a time: which of them ask the write gate and which do not, that each one hands the cancellation token to the session, and that each flow of
/// the facade passes every argument it is given to the flow of the engine.
/// </content>
public sealed partial class AcmeDriverTests
{
	private static CancellationToken Cancelled => new(canceled: true);

	#region The write gate

	/// <summary>
	/// Verifies that, under one gate that refuses commits, the wrapper that runs a driver operation sends and never asks the gate, while the wrapper that admits a commit asks it once and the commit is refused.
	/// </summary>
	[Fact]
	public async Task GateOfTheSession_UnderOneGate_IsAskedForTheCommitWrapperAndNeverForTheRunWrapper()
	{
		// Arrange
		RecordingGate gate = new(denyCommits: true);
		await using AcmeDriverDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device, gate: gate);
		gate.Asked.Clear();

		// Act
		string text = await AcmeDriver.SendAsync(session, "show version", Ct);
		GatedWrite[] askedForTheRun = [.. gate.Asked];
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => new AcmeDriver().CommitLabelledAsync(session, "blue", null, Ct));

		// Assert
		Assert.Equal("show version\nAcme CLI 1.0\nacme#", text);
		Assert.Empty(askedForTheRun);
		GatedWrite asked = Assert.Single(gate.Asked);
		Assert.Equal(WriteKind.Commit, asked.Kind);
		Assert.Empty(device.Commits);
	}

	/// <summary>
	/// Verifies that entering the privileged mode through the run wrapper succeeds under a gate that refuses commits and that the gate is not asked: the wrapper is for reads and for the steps that lead to a mode.
	/// </summary>
	[Fact]
	public async Task EnableAsync_UnderAGateThatRefusesCommits_EntersTheModeWithoutAskingTheGate()
	{
		// Arrange
		RecordingGate gate = new(denyCommits: true);
		await using AcmeDriverDevice device = new(_time, privileged: false);
		await using DeviceSession session = await OpenAsync(device, gate: gate);
		gate.Asked.Clear();

		// Act
		_ = await new AcmeDriver().EnableAsync(session, Ct);

		// Assert
		Assert.Empty(gate.Asked);
		Assert.Equal(AcmePlatform.ENABLE_PROMPT, device.Prompt);
	}

	/// <summary>
	/// Verifies that the privileged query of the session sends only the Enter key of the engine and never asks the write gate: the gate sees the text of a caller, and the query writes none.
	/// </summary>
	[Fact]
	public async Task IsEnabledAsync_UnderAGate_WritesTheEnterKeyAndNeverAsksTheGate()
	{
		// Arrange
		RecordingGate gate = new(denyCommits: true);
		await using AcmeDriverDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device, gate: gate);
		gate.Asked.Clear();
		int writtenBefore = device.Writes.Count;

		// Act
		bool enabled = await session.IsEnabledAsync(Ct);

		// Assert
		Assert.True(enabled);
		Assert.Empty(gate.Asked);
		Assert.Equal(["\n"], device.Writes.Skip(writtenBefore));
	}

	#endregion

	#region The cancellation token

	/// <summary>
	/// Verifies that the run wrapper hands a cancelled token to the operation it runs: the operation sees the cancellation and the call throws instead of completing.
	/// </summary>
	[Fact]
	public async Task RunDriverAsync_WithACancelledToken_ThrowsInsteadOfCompleting()
	{
		// Arrange
		await using AcmeDriverDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device);

		// Act
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => AcmeDriver.ObserveTokenAsync(session, Cancelled));
	}

	/// <summary>
	/// Verifies that the commit wrapper hands a cancelled token to the session: the commit does not run and the call throws instead of completing.
	/// </summary>
	[Fact]
	public async Task CommitWithAsync_WithACancelledToken_ThrowsInsteadOfCommitting()
	{
		// Arrange
		await using AcmeDriverDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device);

		// Act
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new AcmeDriver().CommitLabelledAsync(session, "blue", null, Cancelled));

		// Assert
		Assert.Empty(device.Commits);
	}

	/// <summary>
	/// Verifies that the flow that runs the setup steps observes the token of the session it runs in: with a cancelled one it throws and writes nothing more.
	/// </summary>
	[Fact]
	public async Task RunSetupAsync_WithACancelledToken_ThrowsInsteadOfCompleting()
	{
		// Arrange
		await using AcmeDriverDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device);
		int writtenBefore = device.Writes.Count;

		// Act
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => AcmeDriver.RunDescriptionStepsAsync(session, Cancelled));

		// Assert
		Assert.Equal(writtenBefore, device.Writes.Count);
	}

	/// <summary>
	/// Verifies that the flow that runs the steps of the platform observes the token of the session it runs in: with a cancelled one it throws and writes nothing more.
	/// </summary>
	[Fact]
	public async Task RunStepsAsync_WithACancelledToken_ThrowsInsteadOfCompleting()
	{
		// Arrange
		await using AcmeDriverDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device);
		int writtenBefore = device.Writes.Count;

		// Act
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => AcmeDriver.RunPlatformStepsAsync(session, Cancelled));

		// Assert
		Assert.Equal(writtenBefore, device.Writes.Count);
	}

	/// <summary>
	/// Verifies that the flow that enters the privileged mode observes the token of the session it runs in: with a cancelled one it throws and the device stays in the user mode.
	/// </summary>
	[Fact]
	public async Task EnterEnableAsync_WithACancelledToken_ThrowsInsteadOfCompleting()
	{
		// Arrange
		await using AcmeDriverDevice device = new(_time, privileged: false);
		await using DeviceSession session = await OpenAsync(device);

		// Act
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => AcmeDriver.EnableWithAsync(session, command: null, probeAfter: true, Cancelled));

		// Assert
		Assert.Equal(AcmePlatform.USER_PROMPT, device.Prompt);
	}

	/// <summary>
	/// Verifies that the flow that sends a line observes the token of the session it runs in: with a cancelled one it throws and the line is never written.
	/// </summary>
	[Fact]
	public async Task SendLineAsync_WithACancelledToken_ThrowsInsteadOfCompleting()
	{
		// Arrange
		await using AcmeDriverDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device);

		// Act
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => AcmeDriver.SendAsync(session, "show version", Cancelled));

		// Assert
		Assert.DoesNotContain(device.Writes, static write => write.StartsWith("show version", StringComparison.Ordinal));
	}

	#endregion

	#region The arguments of the line flow

	/// <summary>
	/// Verifies that a stop pattern that the caller gives ends the read at the question of the device: the text ends with the question, which the prompt of the platform never follows.
	/// </summary>
	[Fact]
	public async Task SendLineAsync_WithAStopPattern_EndsTheReadAtTheQuestion()
	{
		// Arrange
		await using AcmeDriverDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device);
		_ = await session.EnterConfigModeAsync(null, Ct);
		ReadPattern[] stops = [new ReadPattern { Pattern = @"\[y/n\][ \t]*\z" }];

		// Act
		string text = await AcmeDriver.SendAsync(session, "save", stops, timeout: null, forceEcho: false, Ct);

		// Assert
		Assert.Equal("save\nOverwrite the startup configuration? [y/n] ", text);
	}

	/// <summary>
	/// Verifies that the wait the caller gives is the wait for the reply: a device that echoes the line and then says nothing is given up on after that time, not after the read timeout of the session.
	/// </summary>
	[Fact]
	public async Task SendLineAsync_WithATimeout_GivesUpAfterThatTime()
	{
		// Arrange
		await using AcmeDriverDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device);
		_ = await session.EnterConfigModeAsync(null, Ct);
		device.HangsOnCommit = true;
		TimeSpan before = _time.Elapsed;

		// Act
		await Assert.ThrowsAnyAsync<NetTillerException>(() => AcmeDriver.SendAsync(session, "commit", [], TimeSpan.FromSeconds(3), forceEcho: false, Ct));
		TimeSpan waited = _time.Elapsed - before;

		// Assert
		Assert.InRange(waited, TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(5));
	}

	/// <summary>
	/// Verifies that a line whose echo is forced waits for the echo on a connection that does not verify it: a device that never echoes the line fails the send.
	/// </summary>
	[Fact]
	public async Task SendLineAsync_WithForcedEchoOnAConnectionThatDoesNotVerifyIt_WaitsForTheEchoOfTheLine()
	{
		// Arrange
		await using AcmeDriverDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device, verifyEcho: false);

		// Act
		await Assert.ThrowsAnyAsync<NetTillerException>(() => AcmeDriver.SendAsync(session, "mute", [], timeout: null, forceEcho: true, Ct));

		// Assert
		Assert.Contains("mute\n", device.Writes);
	}

	/// <summary>
	/// Verifies that a line whose echo is not forced does not wait for the echo on a connection that does not verify it: the text is what the device printed, the prompt alone for a device that does not echo the line.
	/// </summary>
	[Fact]
	public async Task SendLineAsync_WithoutForcedEchoOnAConnectionThatDoesNotVerifyIt_ReadsUpToThePrompt()
	{
		// Arrange
		await using AcmeDriverDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device, verifyEcho: false);

		// Act
		string text = await AcmeDriver.SendAsync(session, "mute", [], timeout: null, forceEcho: false, Ct);

		// Assert
		Assert.Equal("acme#", text);
	}

	#endregion

	#region The arguments of the other flows

	/// <summary>
	/// Verifies that the read of an echo carries the wait the caller gives, or none, and that it expects the text of the line and does not settle.
	/// </summary>
	/// <param name="seconds">The wait in seconds, or <see langword="null"/> for the read timeout of the session.</param>
	[Theory]
	[InlineData(3)]
	[InlineData(null)]
	public void EchoOf_WithATimeout_CarriesItToTheRead(int? seconds)
	{
		// Arrange
		TimeSpan? timeout = seconds is { } value ? TimeSpan.FromSeconds(value) : null;

		// Act
		DriverRead read = AcmeDriver.EchoReadOf("show version", timeout);

		// Assert
		Assert.Equal(timeout, read.Timeout);
		Assert.Equal(TimeSpan.Zero, read.Settle);
		ReadPattern pattern = Assert.Single(read.Patterns);
		Assert.Equal(@"show\ version", pattern.Pattern);
		Assert.Equal(ReadPatternRole.Expect, pattern.Role);
	}

	/// <summary>
	/// Verifies that the quiet period the caller gives after a match is the settle time of every pattern of the map, and that the map keeps the questions in the order given.
	/// </summary>
	/// <param name="milliseconds">The quiet period in milliseconds, or <see langword="null"/> for the settle time of the read.</param>
	[Theory]
	[InlineData(250)]
	[InlineData(null)]
	public void QuestionMap_WithASettleTime_CarriesItToEveryPattern(int? milliseconds)
	{
		// Arrange
		TimeSpan? settle = milliseconds is { } value ? TimeSpan.FromMilliseconds(value) : null;

		// Act
		Dictionary<ReadPattern, string> map = AcmeDriver.QuestionsOf(["first\\?", "second\\?"], settle);

		// Assert
		Assert.Equal(["first\\?", "second\\?"], map.Keys.Select(static pattern => pattern.Pattern));
		Assert.Equal(["first\\?", "second\\?"], map.Values);
		Assert.All(map.Keys, pattern => Assert.Equal(settle, pattern.Settle));
	}

	/// <summary>
	/// Verifies that a command the caller names is the command that enters the privileged mode, in place of the one of the description, and that the device is privileged afterwards.
	/// </summary>
	[Fact]
	public async Task EnterEnableAsync_WithACommand_WritesThatCommand()
	{
		// Arrange
		await using AcmeDriverDevice device = new(_time, privileged: false);
		await using DeviceSession session = await OpenAsync(device);

		// Act
		_ = await AcmeDriver.EnableWithAsync(session, "elevate", probeAfter: true, Ct);

		// Assert
		Assert.Contains("elevate\n", device.Writes);
		Assert.DoesNotContain("enable\n", device.Writes);
		Assert.Equal(AcmePlatform.ENABLE_PROMPT, device.Prompt);
	}

	/// <summary>
	/// Verifies that the probe at the end of the flow is made when the caller asks for it and not made when the caller does not: the Enter key goes to the device once more only for the flow that probes.
	/// </summary>
	/// <param name="probeAfter">Whether the flow looks at the prompt once more at its end.</param>
	/// <param name="enterKeys">The number of Enter keys the whole flow is expected to write.</param>
	[Theory]
	[InlineData(true, 2)]
	[InlineData(false, 1)]
	public async Task EnterEnableAsync_WithTheProbeSetting_ProbesThePromptAtTheEndOnlyWhenAsked(bool probeAfter, int enterKeys)
	{
		// Arrange
		await using AcmeDriverDevice device = new(_time, privileged: false);
		await using DeviceSession session = await OpenAsync(device);
		int writtenBefore = device.Writes.Count;

		// Act
		_ = await AcmeDriver.EnableWithAsync(session, command: null, probeAfter, Ct);

		// Assert
		Assert.Equal(enterKeys, device.Writes.Skip(writtenBefore).Count(static write => write == "\n"));
		Assert.Equal(AcmePlatform.ENABLE_PROMPT, device.Prompt);
	}

	/// <summary>
	/// Verifies, for each combination of the settings that the description and the caller make, that the plan carries every one of them: the line, the form, the wait, the markers of success, the rule for an empty reply, the questions, the probe before the line, and whether the mode is left.
	/// </summary>
	/// <param name="probesFirst">Whether the description says the prompt is probed first.</param>
	/// <param name="leavesMode">Whether the description says the mode is left after the commit.</param>
	/// <param name="variant">The form of the commit the caller names.</param>
	/// <param name="emptyReplyIsSuccess">Whether the caller says an empty reply is a success.</param>
	[Theory]
	[InlineData(true, false, CommitVariant.Plain, false)]
	[InlineData(false, true, CommitVariant.Confirmed, true)]
	[InlineData(true, true, CommitVariant.Check, false)]
	[InlineData(false, false, CommitVariant.Plain, true)]
	public void PlanOf_WithEachSetting_CarriesItToThePlan(bool probesFirst, bool leavesMode, CommitVariant variant, bool emptyReplyIsSuccess)
	{
		// Arrange
		CommitSpec spec = new() { Model = CommitModel.Candidate, ProbePromptFirst = probesFirst, LeavesModeAfterCommit = leavesMode };
		CommitQuestion[] questions = [new CommitQuestion { Pattern = @"continue\?", Answer = "y" }];

		// Act
		CommitPlan plan = AcmeDriver.PlanFrom(spec, "commit label green", variant, TimeSpan.FromSeconds(7), ["done"], emptyReplyIsSuccess, questions);

		// Assert
		Assert.Equal("commit label green", plan.Line);
		Assert.Equal(variant, plan.Variant);
		Assert.Equal(TimeSpan.FromSeconds(7), plan.Timeout);
		Assert.Equal(["done"], plan.SuccessPatterns);
		Assert.Equal(emptyReplyIsSuccess, plan.EmptyReplyIsSuccess);
		Assert.Equal(questions, plan.Questions);
		Assert.Equal(probesFirst, plan.ProbePromptFirst);
		Assert.Equal(leavesMode, plan.LeavesMode);
	}

	#endregion
}
