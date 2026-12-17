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
public sealed partial class CommitFlowTests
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
}
