// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;

namespace GoldBull.NetTiller.Core;

public sealed partial class CommitFlowTests
{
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
