// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the commit flow that every descriptor shares: the commit line built from the descriptor, the reply read to a prompt or a question, a verdict that needs a positive marker, and an outcome
/// that is unknown once the line is written and the device stops answering.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CommitFlowTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	private static PlatformDescriptor WithComment(string template = "commit comment \"" + CommitSpec.COMMENT_TOKEN + "\"") =>
		CandidateDescriptors.Base() with
		{
			Commit = CandidateDescriptors.Base().Commit with { Features = CommitFeatures.Comment, CommentTemplate = template, CommentRejectedCharacters = "\"\\$`!" },
		};

	private static PlatformDescriptor WithConfirmed(ConfirmUnit unit, int minimum = 1) =>
		CandidateDescriptors.Base() with
		{
			Commit = CandidateDescriptors.Base().Commit with
			{
				Features = CommitFeatures.Confirmed,
				ConfirmedTemplate = "commit confirmed " + CommitSpec.DELAY_TOKEN,
				ConfirmUnit = unit,
				ConfirmMinimum = minimum,
			},
		};

	private static PlatformDescriptor WithCheck() =>
		CandidateDescriptors.Base() with
		{
			Commit = CandidateDescriptors.Base().Commit with { Features = CommitFeatures.Check, CheckCommand = "commit check", CheckSuccessPatterns = ["check ok"] },
		};

	private static string[] Written(CandidateDevice device, int after) => [.. device.Transport.Writes.Skip(after).Where(static write => write != "\n")];

	private Task<DeviceSession> OpenWithoutEchoVerificationAsync(PlatformDescriptor descriptor, CandidateDevice device) =>
		TestSessions.OpenAsync(device.Transport, TestSessions.Options(descriptor.Name, _time, verifyCommandEchoOverride: false, driverRegistry: DescriptorDriver.RegistryOf(descriptor)));

	#region The line and the verdict

	/// <summary>
	/// Verifies that a commit enters the configuration mode, writes the commit line, and returns the output with the echo and the prompt.
	/// </summary>
	[Fact]
	public async Task CommitAsync_FromOutsideTheMode_EntersConfigModeThenCommits()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(CandidateDescriptors.Base(), device, _time);
		int before = device.Transport.Writes.Count;

		// Act
		string output = await session.CommitAsync(cancellationToken: Ct);

		// Assert
		Assert.Equal(["configure\n", "commit\n"], Written(device, before));
		Assert.Equal(["commit"], device.Commits);
		Assert.Contains("commit", output, StringComparison.Ordinal);
		Assert.True(device.InConfig);
	}

	/// <summary>
	/// Verifies that a platform that asks for a probe sends an Enter key and reads the prompt before the commit line.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithAProbeFirst_WritesAnEnterBeforeTheCommitLine()
	{
		// Arrange
		CandidateDevice device = new(_time);
		PlatformDescriptor descriptor = CandidateDescriptors.Base() with { Commit = CandidateDescriptors.Base().Commit with { ProbePromptFirst = true } };
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(descriptor, device, _time);
		int before = device.Transport.Writes.Count;

		// Act
		_ = await session.CommitAsync(cancellationToken: Ct);

		// Assert
		Assert.Equal(["\n", "configure\n", "\n", "\n", "commit\n"], [.. device.Transport.Writes.Skip(before)]);
	}

	/// <summary>
	/// Verifies that the commit is a success when the reply matches a marker, and fails when it matches an error pattern of the commit, naming the matched text and the output but not in the message.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenTheReplyMatchesACommitErrorPattern_ThrowsWithTheMatchedError()
	{
		// Arrange
		CandidateDevice device = new(_time) { CommitRefusal = "Commit failed: interface eth9 does not exist" };
		PlatformDescriptor descriptor = CandidateDescriptors.Base() with
		{
			ErrorPatterns = [.. CandidateDescriptors.Base().ErrorPatterns, new ErrorPattern { Pattern = "Commit failed", Scope = ErrorScope.Commit, Origin = PatternOrigin.Capture, Source = "the scripted test device" }],
		};
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(descriptor, device, _time);

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => session.CommitAsync(cancellationToken: Ct));

		// Assert
		Assert.Equal("commit", failure.Command);
		Assert.Equal("Commit failed", failure.MatchedError);
		Assert.Contains("eth9", failure.Output, StringComparison.Ordinal);
		Assert.DoesNotContain("eth9", failure.Message, StringComparison.Ordinal);
		Assert.Contains("reported errors", failure.Message, StringComparison.Ordinal);
		Assert.Empty(device.Commits);
	}

	/// <summary>
	/// Verifies that the absence of an error is not the presence of success: a reply that holds neither a marker nor an error pattern is a failure.
	/// </summary>
	[Theory]
	[InlineData("")]
	[InlineData("something nobody listed")]
	public async Task CommitAsync_WhenTheReplyHoldsNoSuccessMarker_ThrowsThatTheDeviceDidNotReportSuccess(string reply)
	{
		// Arrange
		CandidateDevice device = new(_time) { CommitReply = reply };
		PlatformDescriptor descriptor = CandidateDescriptors.Base() with { Commit = CandidateDescriptors.Base().Commit with { EmptyReplyIsSuccess = false } };
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(descriptor, device, _time);

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => session.CommitAsync(cancellationToken: Ct));

		// Assert
		Assert.Null(failure.MatchedError);
		Assert.Contains("did not report success", failure.Message, StringComparison.Ordinal);
		Assert.Equal("commit", failure.Command);
	}

	/// <summary>
	/// Verifies that a marker in the reply makes the commit a success, whether it stands alone or follows other lines.
	/// </summary>
	/// <param name="reply">The reply of the device.</param>
	[Theory]
	[InlineData("commit complete")]
	[InlineData("applying...\r\ncommit complete")]
	public async Task CommitAsync_WhenTheReplyHoldsASuccessMarker_Succeeds(string reply)
	{
		// Arrange
		CandidateDevice device = new(_time) { CommitReply = reply };
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(CandidateDescriptors.Base(), device, _time);

		// Act
		string output = await session.CommitAsync(cancellationToken: Ct);

		// Assert
		Assert.Contains("commit complete", output, StringComparison.Ordinal);
		Assert.Equal(["commit"], device.Commits);
	}

	/// <summary>
	/// Verifies that a refused commit leaves the session usable: the verdict was drawn from a complete reply.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenRefused_LeavesTheSessionUsable()
	{
		// Arrange
		CandidateDevice device = new(_time) { CommitRefusal = "nothing doing" };
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(CandidateDescriptors.Base(), device, _time);

		// Act
		_ = await Assert.ThrowsAsync<DeviceConfigException>(() => session.CommitAsync(cancellationToken: Ct));

		// Assert
		Assert.True(session.IsShellStateKnown);
		Assert.True(await session.IsInConfigModeAsync(Ct));
	}

	/// <summary>
	/// Verifies that a platform without a commit model refuses a commit as unsupported before anything is written.
	/// </summary>
	[Fact]
	public async Task CommitAsync_OnAPlatformWithoutACommitModel_ThrowsUnsupportedWithoutWriting()
	{
		// Arrange
		ModalDevice device = new(_time, PlatformMode.Enable);
		await using DeviceSession session = await DescriptorDriver.OpenAsync(VendorDescriptors.CiscoIos(), device.Transport, _time);
		int before = device.Transport.Writes.Count;

		// Act
		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.CommitAsync(cancellationToken: Ct));

		// Assert
		Assert.Equal(before, device.Transport.Writes.Count);
		Assert.Contains("does not support commit", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a null request is refused.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithANullRequest_Throws()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(CandidateDescriptors.Base(), device, _time);

		// Act
		// Assert
		_ = Assert.Throws<ArgumentNullException>(() => { _ = session.CommitAsync((CommitRequest)null!, Ct); });
	}

	#endregion

	#region The comment

	/// <summary>
	/// Verifies that the comment is placed in the template of the descriptor.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithAComment_WritesTheTemplateWithTheComment()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(WithComment(), device, _time);

		// Act
		_ = await session.CommitAsync("Nightly change", Ct);

		// Assert
		Assert.Equal(["commit comment \"Nightly change\""], device.Commits);
	}

	/// <summary>
	/// Verifies that a comment the commit line cannot carry is refused before anything is written, with the rule and without the comment in the message.
	/// </summary>
	/// <param name="comment">The comment.</param>
	[Theory]
	[InlineData("say \"hi\"")]
	[InlineData("trailing backslash\\")]
	[InlineData("line one\nline two")]
	[InlineData("run $(reboot)")]
	[InlineData("hello!")]
	public async Task CommitAsync_WithACommentThePlatformRefuses_ThrowsArgumentExceptionWithoutWriting(string comment)
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(WithComment(), device, _time);
		int before = device.Transport.Writes.Count;

		// Act
		ArgumentException failure = await Assert.ThrowsAsync<ArgumentException>(() => session.CommitAsync(comment, Ct));

		// Assert
		Assert.Equal("comment", failure.ParamName);
		Assert.Equal(before, device.Transport.Writes.Count);
		Assert.DoesNotContain(comment, failure.Message, StringComparison.Ordinal);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that a comment is refused on a platform that has no commit comment.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithACommentOnAPlatformWithoutComments_ThrowsArgumentExceptionWithoutWriting()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(CandidateDescriptors.Base(), device, _time);
		int before = device.Transport.Writes.Count;

		// Act
		ArgumentException failure = await Assert.ThrowsAsync<ArgumentException>(() => session.CommitAsync("anything", Ct));

		// Assert
		Assert.Equal("comment", failure.ParamName);
		Assert.Equal(before, device.Transport.Writes.Count);
	}

	/// <summary>
	/// Verifies that text in the comment that reads like a prompt or like the marker of a success neither ends the read of the reply nor makes a refused commit read as done, whether the connection
	/// verifies the echo or not.
	/// </summary>
	/// <param name="verifyEcho">Whether the connection verifies the echo.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task CommitAsync_WithACommentThatReadsLikeAPromptAndAMarker_IsJudgedFromTheReplyAlone(bool verifyEcho)
	{
		// Arrange
		CandidateDevice device = new(_time) { CommitRefusal = "refused", CommitDelay = TimeSpan.FromSeconds(3) };
		PlatformDescriptor descriptor = WithComment("commit comment " + CommitSpec.COMMENT_TOKEN);
		await using DeviceSession session = verifyEcho
			? await CandidateDescriptors.OpenAsync(descriptor, device, _time)
			: await OpenWithoutEchoVerificationAsync(descriptor, device);

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => session.CommitAsync("CHG #", Ct));

		// Assert
		Assert.Contains("did not report success", failure.Message, StringComparison.Ordinal);
		Assert.Contains("refused", failure.Output, StringComparison.Ordinal);
		Assert.Empty(device.Commits);
	}

	/// <summary>
	/// Verifies that a comment that reads like the success marker does not make a refused commit read as done.
	/// </summary>
	/// <param name="verifyEcho">Whether the connection verifies the echo.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task CommitAsync_WithACommentThatReadsLikeTheSuccessMarker_DoesNotMakeARefusedCommitSucceed(bool verifyEcho)
	{
		// Arrange
		CandidateDevice device = new(_time) { CommitRefusal = "refused" };
		PlatformDescriptor descriptor = WithComment("commit comment " + CommitSpec.COMMENT_TOKEN) with
		{
			Commit = WithComment().Commit with { CommentTemplate = "commit comment " + CommitSpec.COMMENT_TOKEN, EmptyReplyIsSuccess = false },
		};
		await using DeviceSession session = verifyEcho
			? await CandidateDescriptors.OpenAsync(descriptor, device, _time)
			: await OpenWithoutEchoVerificationAsync(descriptor, device);

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => session.CommitAsync("commit complete", Ct));

		// Assert
		Assert.Contains("did not report success", failure.Message, StringComparison.Ordinal);
		Assert.Empty(device.Commits);
	}

	#endregion

	#region Confirmed commits and checks

	/// <summary>
	/// Verifies that the delay of a confirmed commit is converted to the unit of the platform and rounded up, so a trial never ends sooner than asked.
	/// </summary>
	/// <param name="unit">The unit of the platform.</param>
	/// <param name="seconds">The delay in seconds.</param>
	/// <param name="expected">The commit line.</param>
	[Theory]
	[InlineData(ConfirmUnit.Minutes, 90, "commit confirmed 2")]
	[InlineData(ConfirmUnit.Minutes, 1, "commit confirmed 1")]
	[InlineData(ConfirmUnit.Minutes, 600, "commit confirmed 10")]
	[InlineData(ConfirmUnit.Seconds, 45, "commit confirmed 45")]
	public async Task CommitAsync_WithAConfirmDelay_WritesTheDelayInWholeUnitsRoundedUp(ConfirmUnit unit, int seconds, string expected)
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(WithConfirmed(unit), device, _time);

		// Act
		_ = await session.CommitAsync(new CommitRequest { ConfirmDelay = TimeSpan.FromSeconds(seconds) }, Ct);

		// Assert
		Assert.Equal([expected], device.Commits);
	}

	/// <summary>
	/// Verifies that a delay below the smallest one of the platform is refused before anything is written.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithAConfirmDelayBelowTheMinimum_ThrowsUnsupportedWithoutWriting()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(WithConfirmed(ConfirmUnit.Seconds, minimum: 60), device, _time);
		int before = device.Transport.Writes.Count;

		// Act
		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.CommitAsync(new CommitRequest { ConfirmDelay = TimeSpan.FromSeconds(30) }, Ct));

		// Assert
		Assert.Equal(before, device.Transport.Writes.Count);
		Assert.Contains("range", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a confirmed commit is refused on a platform that has none, and that a comment cannot ride on a confirmed commit whose template has no place for it.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithAConfirmDelayThePlatformCannotCarry_IsRefusedWithoutWriting()
	{
		// Arrange
		CandidateDevice plain = new(_time);
		await using DeviceSession withoutFeature = await CandidateDescriptors.OpenAsync(CandidateDescriptors.Base(), plain, _time);
		CandidateDevice confirmed = new(_time);
		PlatformDescriptor both = WithConfirmed(ConfirmUnit.Minutes) with { Commit = WithConfirmed(ConfirmUnit.Minutes).Commit with { Features = CommitFeatures.Confirmed | CommitFeatures.Comment, CommentTemplate = "commit comment \"" + CommitSpec.COMMENT_TOKEN + "\"" } };
		await using DeviceSession withBoth = await CandidateDescriptors.OpenAsync(both, confirmed, _time);
		int plainBefore = plain.Transport.Writes.Count;
		int confirmedBefore = confirmed.Transport.Writes.Count;

		// Act
		DeviceUnsupportedException unsupported = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => withoutFeature.CommitAsync(new CommitRequest { ConfirmDelay = TimeSpan.FromMinutes(1) }, Ct));
		ArgumentException combined = await Assert.ThrowsAsync<ArgumentException>(() => withBoth.CommitAsync(new CommitRequest { ConfirmDelay = TimeSpan.FromMinutes(1), Comment = "x" }, Ct));

		// Assert
		Assert.Contains("confirmed commit", unsupported.Message, StringComparison.Ordinal);
		Assert.Contains("comment", combined.Message, StringComparison.Ordinal);
		Assert.Equal(plainBefore, plain.Transport.Writes.Count);
		Assert.Equal(confirmedBefore, confirmed.Transport.Writes.Count);
	}

	/// <summary>
	/// Verifies that a confirmed commit is judged by the markers of its own when the platform has them, so the marker of a plain commit is not enough.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithAConfirmDelay_NeedsTheMarkerOfAConfirmedCommit()
	{
		// Arrange
		CandidateDevice device = new(_time) { CommitReply = "commit complete" };
		PlatformDescriptor descriptor = WithConfirmed(ConfirmUnit.Minutes) with
		{
			Commit = WithConfirmed(ConfirmUnit.Minutes).Commit with { ConfirmedSuccessPatterns = ["will be rolled back in"] },
		};
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(descriptor, device, _time);

		// Act
		string plain = await session.CommitAsync(cancellationToken: Ct);
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => session.CommitAsync(new CommitRequest { ConfirmDelay = TimeSpan.FromMinutes(1) }, Ct));

		// Assert
		Assert.Contains("commit complete", plain, StringComparison.Ordinal);
		Assert.Contains("did not report success", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a check writes the check command, applies nothing, and is judged by the markers of a check.
	/// </summary>
	/// <param name="reply">The reply of the device to the check.</param>
	/// <param name="succeeds">Whether the check is a success.</param>
	[Theory]
	[InlineData("check ok", true)]
	[InlineData("check failed", false)]
	public async Task CommitAsync_WithACheck_IsJudgedByTheCheckMarkers(string reply, bool succeeds)
	{
		// Arrange
		CandidateDevice device = new(_time) { CheckReply = reply };
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(WithCheck(), device, _time);
		_ = device.Candidate.Count;

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.CommitAsync(new CommitRequest { Check = true }, Ct));

		// Assert
		Assert.Equal(succeeds, failure is null);
		Assert.Empty(device.Commits);
		if (!succeeds)
		{
			Assert.IsType<DeviceConfigException>(failure);
		}
	}

	/// <summary>
	/// Verifies that a check that cannot be combined with a comment or a delay, or that the platform does not have, is refused before anything is written.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithACheckThePlatformCannotDo_IsRefusedWithoutWriting()
	{
		// Arrange
		CandidateDevice plain = new(_time);
		await using DeviceSession withoutCheck = await CandidateDescriptors.OpenAsync(CandidateDescriptors.Base(), plain, _time);
		CandidateDevice checking = new(_time);
		await using DeviceSession withCheck = await CandidateDescriptors.OpenAsync(WithCheck(), checking, _time);
		int plainBefore = plain.Transport.Writes.Count;
		int checkingBefore = checking.Transport.Writes.Count;

		// Act
		DeviceUnsupportedException unsupported = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => withoutCheck.CommitAsync(new CommitRequest { Check = true }, Ct));
		ArgumentException combined = await Assert.ThrowsAsync<ArgumentException>(() => withCheck.CommitAsync(new CommitRequest { Check = true, ConfirmDelay = TimeSpan.FromMinutes(1) }, Ct));

		// Assert
		Assert.Contains("check", unsupported.Message, StringComparison.Ordinal);
		Assert.Contains("check", combined.Message, StringComparison.Ordinal);
		Assert.Equal(plainBefore, plain.Transport.Writes.Count);
		Assert.Equal(checkingBefore, checking.Transport.Writes.Count);
	}

	/// <summary>
	/// Verifies that a check changes nothing, so a read that fails stays a plain read failure and is not an unknown commit outcome.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenACheckHangs_ThrowsAPlainReadTimeout()
	{
		// Arrange
		CandidateDevice device = new(_time) { HangsOnCommit = true };
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(WithCheck(), device, _time);

		// Act
		// Assert
		_ = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => session.CommitAsync(new CommitRequest { Check = true, Timeout = TimeSpan.FromSeconds(5) }, Ct));
	}

	#endregion

	#region Questions

	/// <summary>
	/// Verifies that a question of the device is answered once with the answer of the descriptor and that the reply after the answer is the one judged.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenTheDeviceAsksAQuestion_AnswersItOnce()
	{
		// Arrange
		CandidateDevice device = new(_time) { CommitQuestion = "This could take a while. Proceed? [y/n]", CommitReply = "commit complete" };
		PlatformDescriptor descriptor = CandidateDescriptors.Base() with
		{
			Commit = CandidateDescriptors.Base().Commit with { Questions = [new CommitQuestion { Pattern = @"Proceed\? \[y/n\]", Answer = "y" }] },
		};
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(descriptor, device, _time);

		// Act
		string output = await session.CommitAsync(cancellationToken: Ct);

		// Assert
		Assert.Equal(["y"], device.Answers);
		Assert.Equal(["commit"], device.Commits);
		Assert.Contains("commit complete", output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a question that declines the commit is answered, the prompt is read, and the commit fails; the device then holds no commit.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenTheQuestionDeclinesTheCommit_AnswersThenThrows()
	{
		// Arrange
		CandidateDevice device = new(_time) { CommitQuestion = "Others committed meanwhile. Proceed anyway? [y/n]" };
		PlatformDescriptor descriptor = CandidateDescriptors.Base() with
		{
			Commit = CandidateDescriptors.Base().Commit with { Questions = [new CommitQuestion { Pattern = @"anyway\? \[y/n\]", Answer = "n", Aborts = true }] },
		};
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(descriptor, device, _time);

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => session.CommitAsync(cancellationToken: Ct));

		// Assert
		Assert.Equal(["n"], device.Answers);
		Assert.Empty(device.Commits);
		Assert.Contains("declines the commit", failure.Message, StringComparison.Ordinal);
		Assert.Contains("Commit aborted", failure.Output, StringComparison.Ordinal);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that text of a question in the comment is not taken for a question the device asked.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenTheCommentReadsLikeAQuestion_AnswersNothing()
	{
		// Arrange
		CandidateDevice device = new(_time);
		PlatformDescriptor descriptor = WithComment("commit comment " + CommitSpec.COMMENT_TOKEN) with
		{
			Commit = WithComment().Commit with
			{
				CommentTemplate = "commit comment " + CommitSpec.COMMENT_TOKEN,
				Questions = [new CommitQuestion { Pattern = @"Proceed\? \[y/n\]", Answer = "y" }],
			},
		};
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(descriptor, device, _time);

		// Act
		_ = await session.CommitAsync("Proceed? [y/n]", Ct);

		// Assert
		Assert.Empty(device.Answers);
		Assert.Equal(["commit comment Proceed? [y/n]"], device.Commits);
	}

	#endregion

	#region The outcome is unknown

	/// <summary>
	/// Verifies that a commit that never completes throws the unknown-outcome exception after the wait of the platform, with the read timeout as the inner exception and nothing of the commit in the message.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenTheCommitNeverCompletes_ThrowsCommitOutcomeUnknownAfterTheDefaultWait()
	{
		// Arrange
		CandidateDevice device = new(_time) { HangsOnCommit = true };
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(WithComment(), device, _time);
		TimeSpan before = _time.Elapsed;

		// Act
		DeviceCommitOutcomeUnknownException failure = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(() => session.CommitAsync("chg-4711", Ct));
		TimeSpan waited = _time.Elapsed - before;

		// Assert
		Assert.True(waited >= TimeSpan.FromSeconds(120) && waited < TimeSpan.FromSeconds(135), $"Waited {waited}.");
		Assert.IsType<DeviceReadTimeoutException>(failure.InnerException);
		Assert.False(failure.CommitConfirmed);
		Assert.DoesNotContain("chg-4711", failure.Message, StringComparison.Ordinal);
		Assert.Contains("may or may not have been applied", failure.Message, StringComparison.Ordinal);
		Assert.False(typeof(DeviceReadException).IsAssignableFrom(failure.GetType()));
	}

	/// <summary>
	/// Verifies that the commit timeout of the call bounds the wait, and that a negative one is refused before the task is returned.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithACommitTimeout_WaitsExactlyThatLong()
	{
		// Arrange
		CandidateDevice device = new(_time) { HangsOnCommit = true };
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(CandidateDescriptors.Base(), device, _time);
		TimeSpan before = _time.Elapsed;

		// Act
		_ = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(() => session.CommitAsync(null, TimeSpan.FromSeconds(45), Ct));
		TimeSpan waited = _time.Elapsed - before;

		// Assert
		Assert.True(waited >= TimeSpan.FromSeconds(45) && waited < TimeSpan.FromSeconds(60), $"Waited {waited}.");
		ArgumentOutOfRangeException negative = Assert.Throws<ArgumentOutOfRangeException>(() => { _ = session.CommitAsync(null, TimeSpan.FromSeconds(-1), Ct); });
		Assert.Equal("commitTimeout", negative.ParamName);
	}

	/// <summary>
	/// Verifies that a zero commit timeout waits without a limit, so a commit that takes minutes still succeeds.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithAZeroCommitTimeout_WaitsWithoutALimit()
	{
		// Arrange
		CandidateDevice device = new(_time) { CommitDelay = TimeSpan.FromMinutes(10) };
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(CandidateDescriptors.Base(), device, _time);

		// Act
		_ = await session.CommitAsync(null, TimeSpan.Zero, Ct);

		// Assert
		Assert.Equal(["commit"], device.Commits);
	}

	/// <summary>
	/// Verifies that a channel that closes while the commit is in flight is an unknown outcome too, not a plain read failure.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenTheChannelClosesAfterTheCommitLine_ThrowsCommitOutcomeUnknown()
	{
		// Arrange
		CandidateDevice device = new(_time) { DropsOnCommit = true };
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(CandidateDescriptors.Base(), device, _time);

		// Act
		DeviceCommitOutcomeUnknownException failure = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(() => session.CommitAsync(cancellationToken: Ct));

		// Assert
		DeviceReadException inner = Assert.IsType<DeviceReadException>(failure.InnerException);
		Assert.Contains("closed", inner.Message, StringComparison.Ordinal);
		Assert.Contains("channel failed", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a connection that is gone before the commit line is written is an ordinary failure: the device never saw the commit.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenTheConnectionIsGoneBeforeTheCommitLine_IsNotAnUnknownOutcome()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(CandidateDescriptors.Base(), device, _time);
		device.Transport.Close();

		// Act
		Exception failure = await Assert.ThrowsAnyAsync<Exception>(() => session.CommitAsync(cancellationToken: Ct));

		// Assert
		Assert.IsNotType<DeviceCommitOutcomeUnknownException>(failure);
		Assert.DoesNotContain("commit\n", device.Transport.Writes);
	}

	/// <summary>
	/// Verifies that a device that floods the channel after the commit line leaves the outcome unknown, with the limit of the session in the inner exception and none of the flood in the message.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenTheDeviceFloodsAfterTheCommitLine_ThrowsCommitOutcomeUnknownNamingTheLimit()
	{
		// Arrange
		CandidateDevice device = new(_time);
		_ = device.Transport.OnRegex("^commit.*", static match => [new ScriptChunk(match.Value + "\r\nflood-marker" + new string('x', 3000))]);
		DeviceConnectionOptions options = new()
		{
			Host = "device.example.com",
			Port = 22,
			DeviceType = "candidate_test",
			Transport = TransportDescriptor.ForSshLike(),
			Username = "netops",
			Password = TestSessions.PASSWORD,
			TimeProvider = _time,
			MaxBufferedOutputLength = 1000,
			DriverRegistry = DescriptorDriver.RegistryOf(CandidateDescriptors.Base()),
		};
		await using DeviceSession session = await TestSessions.OpenAsync(device.Transport, options);

		// Act
		DeviceCommitOutcomeUnknownException failure = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(() => session.CommitAsync(cancellationToken: Ct));

		// Assert
		Assert.False(failure.CommitConfirmed);
		DeviceOutputLimitExceededException inner = Assert.IsType<DeviceOutputLimitExceededException>(failure.InnerException);
		Assert.Equal(1000, inner.Limit);
		Assert.Contains("more output than the session may buffer", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("flood-marker", failure.Message, StringComparison.Ordinal);
		Assert.Null(failure.PartialOutput);
	}

	#endregion

	#region Leaving the mode after the commit

	/// <summary>
	/// Verifies that a platform that leaves the configuration mode as part of the commit does so before the verdict, and judges what leaving printed with the reply.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenThePlatformLeavesTheModeAfterTheCommit_LeavesItBeforeJudging()
	{
		// Arrange
		CandidateDevice device = new(_time) { CommitReply = "commit complete" };
		PlatformDescriptor descriptor = CandidateDescriptors.Base() with { Commit = CandidateDescriptors.Base().Commit with { LeavesModeAfterCommit = true } };
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(descriptor, device, _time);
		int before = device.Transport.Writes.Count;

		// Act
		_ = await session.CommitAsync(cancellationToken: Ct);

		// Assert
		Assert.Equal(["configure\n", "commit\n", "exit\n"], Written(device, before));
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that an error printed when the mode is left counts against the commit.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenLeavingTheModePrintsAnError_JudgesItWithTheReply()
	{
		// Arrange
		CandidateDevice device = new(_time) { CommitReply = "commit complete", LeaveWarning = "% Error: something went wrong" };
		PlatformDescriptor descriptor = CandidateDescriptors.Base() with
		{
			Commit = CandidateDescriptors.Base().Commit with { LeavesModeAfterCommit = true },
			ErrorPatterns = [.. CandidateDescriptors.Base().ErrorPatterns, new ErrorPattern { Pattern = "^% Error", Options = RegexOptions.Multiline, Scope = ErrorScope.Commit, Origin = PatternOrigin.Capture, Source = "the scripted test device" }],
		};
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(descriptor, device, _time);

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => session.CommitAsync(cancellationToken: Ct));

		// Assert
		Assert.Equal("% Error", failure.MatchedError);
	}

	/// <summary>
	/// Verifies that a session that cannot leave the mode after the commit line was written has an unknown outcome, not a rejected configuration.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenTheModeCannotBeLeftAfterTheCommit_ThrowsCommitOutcomeUnknown()
	{
		// Arrange
		CandidateDevice device = new(_time) { CommitReply = "commit complete", RefusesExitWhenDirty = true };
		PlatformDescriptor descriptor = CandidateDescriptors.Base() with
		{
			Commit = CandidateDescriptors.Base().Commit with { LeavesModeAfterCommit = true },
			Config = new ConfigSpec { EnterCommand = "configure", ExitCommand = "exit" },
		};
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(descriptor, device, _time);
		device.Candidate.Add("stays-pending");
		_ = device.Transport.On("exit\n", "exit\r\nUncommitted changes; use exit discard\r\ndev(cfg)#");

		// Act
		DeviceCommitOutcomeUnknownException failure = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(() => session.CommitAsync(cancellationToken: Ct));

		// Assert
		Assert.IsType<DeviceModeException>(failure.InnerException);
		Assert.Contains("leaving configuration mode afterwards failed", failure.Message, StringComparison.Ordinal);
		Assert.Equal(NetTillerFailureKind.CommitOutcomeUnknown, failure.FailureKind);
	}

	#endregion
}
