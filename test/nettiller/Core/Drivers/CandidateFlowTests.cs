// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of what the engine does about the candidate configuration while it sends configuration: it is read and discarded on request (a shared candidate), discarded when a session enters and leaves it (a
/// persistent candidate), dropped with the mode (a private one), and the number of lines the device still holds is derived from that model.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class CandidateFlowTests
{
	private const string ERROR_PATTERN = "^% Error";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	private static PlatformDescriptor Shared() =>
		CandidateDescriptors.Base() with
		{
			Commit = CandidateDescriptors.Base().Commit with
			{
				Lifetime = CandidateLifetime.Shared,
				Reject = RejectModel.KeepsAccepted,
				DiscardOnExit = false,
				DiscardCommand = "discard",
				CandidateDiffCommand = "diff",
			},
		};

	private static PlatformDescriptor Persistent() =>
		CandidateDescriptors.Base() with
		{
			Commit = CandidateDescriptors.Base().Commit with
			{
				Lifetime = CandidateLifetime.Persistent,
				Reject = RejectModel.DiscardsAll,
				DiscardOnEntry = true,
				DiscardOnExit = true,
				DiscardCommand = "discard",
				DirtyPattern = @"\*#[ \t]*\z",
			},
		};

	private static ConfigOptions Discarding() => new() { CommitAfter = true, DiscardCandidateOnError = true, ErrorPattern = ERROR_PATTERN };

	#region A shared candidate

	/// <summary>
	/// Verifies that a send that asks to discard on error refuses a candidate that already holds lines, before it writes a line, without discarding or quoting them.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheSharedCandidateIsDirty_RefusesBeforeWritingAnyLine()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(Shared(), device, _time);
		device.Candidate.Add("someone-elses-secret-line");

		// Act
		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendConfigAsync(["set a", "set b"], Discarding(), Ct));

		// Assert
		Assert.Equal(0, session.ConfigLinesSent);
		Assert.Equal(["someone-elses-secret-line"], device.Candidate);
		Assert.Equal(0, device.Discards);
		Assert.Contains("already holds uncommitted changes", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("someone-elses-secret-line", failure.Message, StringComparison.Ordinal);
		Assert.False(device.InConfig);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that a clean candidate lets the send go on, and that a rejected line then discards what the send staged, confirms it, and reports that the device holds none of the lines.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenALineIsRejectedAndTheCandidateWasClean_DiscardsAndRetainsNone()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(Shared(), device, _time);

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync(["set a", "bad line", "set never"], Discarding(), Ct));

		// Assert
		Assert.Equal(1, failure.LineIndex);
		Assert.Equal(0, failure.RetainedLineCount);
		Assert.Contains("device holds none of the lines", failure.Message, StringComparison.Ordinal);
		Assert.Empty(device.Candidate);
		Assert.Equal(1, device.Discards);
		Assert.DoesNotContain("set never\n", device.Transport.Writes);
		Assert.False(device.InConfig);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that a discard the device ignores is not taken for a success: the count stays at the lines before the rejected one and the message says the discard was not confirmed.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheDeviceIgnoresTheDiscard_RetainsTheLinesBeforeTheRejectedOne()
	{
		// Arrange
		CandidateDevice device = new(_time) { IgnoresDiscard = true };
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(Shared(), device, _time);

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync(["set a", "bad line"], Discarding(), Ct));

		// Assert
		Assert.Equal(1, failure.RetainedLineCount);
		Assert.Contains("could not be confirmed as discarded", failure.Message, StringComparison.Ordinal);
		Assert.Equal(NetTillerFailureKind.ConfigRejected, failure.FailureKind);
		Assert.Equal(["set a"], device.Candidate);
	}

	/// <summary>
	/// Verifies that a discard that is cut off leaves the count unknown, the state of the shell unknown, and says so.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheDiscardIsCutOff_LeavesTheCountUnknown()
	{
		// Arrange
		CandidateDevice device = new(_time) { HangsOnDiscard = true };
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(Shared(), device, _time);

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync(["set a", "bad line"], Discarding(), Ct));

		// Assert
		Assert.Null(failure.RetainedLineCount);
		Assert.Contains("attempt to discard the candidate configuration failed", failure.Message, StringComparison.Ordinal);
		Assert.Equal(NetTillerFailureKind.ConfigRejected, failure.FailureKind);
		Assert.False(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that without the option a shared candidate keeps the lines before a rejected one, and the count says so.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithoutTheDiscardOption_RetainsTheLinesBeforeTheRejectedOne()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(Shared(), device, _time);

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["set a", "set b", "bad line"], new ConfigOptions { ErrorPattern = ERROR_PATTERN }, Ct));

		// Assert
		Assert.Equal(2, failure.RetainedLineCount);
		Assert.Equal(["set a", "set b"], device.Candidate);
		Assert.Equal(0, device.Discards);
	}

	/// <summary>
	/// Verifies that the hooks that read and discard the candidate refuse a platform that gives them nothing to work with.
	/// </summary>
	[Fact]
	public async Task CandidateHooks_OnAPlatformWithoutADiffOrADiscard_AreUnsupported()
	{
		// Arrange
		DescriptorDriver driver = new(CandidateDescriptors.Base());
		FakeDriverContext context = new(driver.Platform);

		// Act
		DeviceUnsupportedException clean = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await driver.IsCandidateCleanAsync(context, Ct));
		DeviceUnsupportedException discard = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await driver.DiscardAsync(context, Ct));

		// Assert
		Assert.Contains("cannot tell whether its candidate", clean.Message, StringComparison.Ordinal);
		Assert.Contains("cannot discard its candidate", discard.Message, StringComparison.Ordinal);
		Assert.Equal(NetTillerFailureKind.Unsupported, clean.FailureKind);
		Assert.Equal(NetTillerFailureKind.Unsupported, discard.FailureKind);
		Assert.Empty(context.Actions);
	}

	/// <summary>
	/// Verifies which platforms the engine discards a candidate for on request: only a shared candidate with a way to read it and a command to discard it.
	/// </summary>
	[Fact]
	public void SupportsCandidateDiscard_IsTrueOnlyForASharedCandidateThatCanBeReadAndDiscarded()
	{
		// Arrange
		DescriptorDriver shared = new(Shared());
		DescriptorDriver sharedWithoutDiff = new(Shared() with { Commit = Shared().Commit with { CandidateDiffCommand = null } });
		DescriptorDriver sharedWithDirtyMarker = new(Shared() with { Commit = Shared().Commit with { CandidateDiffCommand = null, DirtyPattern = @"\*#" } });
		DescriptorDriver sharedWithoutDiscard = new(Shared() with { Commit = Shared().Commit with { DiscardCommand = null } });
		DescriptorDriver persistent = new(Persistent());
		DescriptorDriver session = new(CandidateDescriptors.Base());

		// Act
		// Assert
		Assert.True(shared.SupportsCandidateDiscard);
		Assert.True(sharedWithDirtyMarker.SupportsCandidateDiscard);
		Assert.False(sharedWithoutDiff.SupportsCandidateDiscard);
		Assert.False(sharedWithoutDiscard.SupportsCandidateDiscard);
		Assert.False(persistent.SupportsCandidateDiscard);
		Assert.False(session.SupportsCandidateDiscard);
	}

	#endregion

	#region What the device still holds

	/// <summary>
	/// Verifies the count of retained lines for every outcome of the cleanup after a rejected line.
	/// </summary>
	/// <param name="reject">The reject model.</param>
	/// <param name="confirmed">Whether a discard was confirmed.</param>
	/// <param name="failed">Whether a discard was cut off.</param>
	/// <param name="cleanup">What became of the configuration mode: the name of a <see cref="RejectionCleanup"/>.</param>
	/// <param name="commitLine">Whether a line of the send is a commit line.</param>
	/// <param name="expected">The count, or <see langword="null"/> for unknown.</param>
	[Theory]
	[InlineData(RejectModel.KeepsAccepted, false, false, "Left", false, 2)]
	[InlineData(RejectModel.KeepsAccepted, false, false, "NotAttempted", false, 2)]
	[InlineData(RejectModel.KeepsAccepted, true, false, "Left", false, 0)]
	[InlineData(RejectModel.KeepsAccepted, true, false, "Left", true, null)]
	[InlineData(RejectModel.KeepsAccepted, false, true, "NotAttempted", false, null)]
	[InlineData(RejectModel.DiscardsAll, false, false, "Left", false, 0)]
	[InlineData(RejectModel.DiscardsAll, false, false, "Left", true, null)]
	[InlineData(RejectModel.DiscardsAll, false, false, "NotAttempted", false, 2)]
	[InlineData(RejectModel.DiscardsAll, false, false, "Failed", false, null)]
	[InlineData(RejectModel.KeepsAccepted, false, false, "Failed", false, 2)]
	public void RetainedLineCountAfterRejection_FollowsTheCandidateModelAndTheCleanup(RejectModel reject, bool confirmed, bool failed, string cleanup, bool commitLine, int? expected)
	{
		// Arrange
		PlatformDescriptor descriptor = reject == RejectModel.DiscardsAll ? CandidateDescriptors.Base() : Shared();
		DescriptorDriver driver = new(descriptor);
		string[] lines = commitLine ? ["set a", "commit", "bad line"] : ["set a", "set b", "bad line"];
		RejectedSend rejected = new(lines, 2, confirmed, failed, Enum.Parse<RejectionCleanup>(cleanup));

		// Act
		int? retained = driver.RetainedLineCountAfterRejection(rejected);

		// Assert
		Assert.Equal(expected, retained);
	}

	/// <summary>
	/// Verifies that a candidate private to the session is dropped when the send leaves the configuration mode after a rejected line: the device holds none of the lines.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenALineIsRejectedOnAPrivateCandidateWithCommit_RetainsNone()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(CandidateDescriptors.Base(), device, _time);

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["set a", "bad line"], new ConfigOptions { CommitAfter = true, ErrorPattern = ERROR_PATTERN }, Ct));

		// Assert
		Assert.Equal(0, failure.RetainedLineCount);
		Assert.Equal(1, failure.LineIndex);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that a send that stays in the configuration mode on purpose keeps the lines before a rejected one in the candidate, and the count says so.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenALineIsRejectedAndTheSessionStaysInTheMode_RetainsTheLinesBeforeIt()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(CandidateDescriptors.Base(), device, _time);

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["set a", "bad line"], new ConfigOptions { ErrorPattern = ERROR_PATTERN }, Ct));

		// Assert
		Assert.Equal(1, failure.RetainedLineCount);
		Assert.True(device.InConfig);
		Assert.Equal(["set a"], device.Candidate);
	}

	/// <summary>
	/// Verifies that a send without a commit stays in the configuration mode on a platform that would drop the candidate on leaving, and that a send with a commit leaves it.
	/// </summary>
	/// <param name="commit">Whether the send commits.</param>
	/// <param name="inConfigAfterwards">Whether the session is still in the configuration mode.</param>
	[Theory]
	[InlineData(false, true)]
	[InlineData(true, false)]
	public async Task SendConfigAsync_OnAPlatformThatDropsTheCandidateOnExit_LeavesTheModeOnlyAfterACommit(bool commit, bool inConfigAfterwards)
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(CandidateDescriptors.Base(), device, _time);

		// Act
		ConfigResult result = await session.SendConfigAsync(["set a"], new ConfigOptions { CommitAfter = commit }, Ct);

		// Assert
		Assert.Equal(inConfigAfterwards, device.InConfig);
		Assert.Equal(commit, result.Committed);
	}

	/// <summary>
	/// Verifies that a session that cannot enter the configuration mode has written no line, and that the count of an earlier send does not stay behind.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheConfigurationModeCannotBeEntered_CountsNoLine()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(CandidateDescriptors.Base(), device, _time);
		_ = await session.SendConfigAsync(["set a", "set b"], new ConfigOptions { CommitAfter = true }, Ct);
		Assert.Equal(2, session.ConfigLinesSent);
		device.RefusesConfigure = true;

		// Act
		_ = await Assert.ThrowsAsync<DeviceModeException>(() => session.SendConfigAsync(["set c"], new ConfigOptions { CommitAfter = true }, Ct));

		// Assert
		Assert.Equal(0, session.ConfigLinesSent);
		Assert.DoesNotContain("set c\n", device.Transport.Writes);
	}

	/// <summary>
	/// Verifies that a line counts as sent only once it was written: when the channel is gone before the second line, the count is the one line that went out.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheChannelIsGoneBeforeALine_CountsOnlyTheLinesThatWereWritten()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(CandidateDescriptors.Base(), device, _time);
		_ = device.Transport.OnRegex(
			"^set a\n$",
			match =>
			{
				device.Transport.Close();
				return [new ScriptChunk("set a\r\ndev(cfg)#")];
			});

		// Act
		_ = await Assert.ThrowsAnyAsync<Exception>(() => session.SendConfigAsync(["set a", "set b"], null, Ct));

		// Assert
		Assert.Equal(1, session.ConfigLinesSent);
		Assert.DoesNotContain("set b\n", device.Transport.Writes);
	}

	#endregion

	#region A persistent candidate

	/// <summary>
	/// Verifies that lines an earlier session left in a persistent candidate are discarded when the next session enters the mode, before any line is written.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_OnAPersistentCandidateThatHoldsEarlierLines_DiscardsThemOnEntry()
	{
		// Arrange
		CandidateDevice device = new(_time) { ShowsDirtyMarker = true };
		device.Candidate.Add("left-by-an-earlier-session");
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(Persistent(), device, _time);
		int before = device.Transport.Writes.Count;

		// Act
		_ = await session.SendConfigAsync(["set a"], new ConfigOptions { CommitAfter = true }, Ct);

		// Assert
		string[] written = [.. device.Transport.Writes.Skip(before).Where(static write => write != "\n")];
		Assert.Equal(["configure\n", "discard\n", "set a\n", "commit\n"], written.Take(4));
		Assert.Equal(["set a"], device.Running);
		Assert.Empty(device.Candidate);
	}

	/// <summary>
	/// Verifies that nothing is discarded on entry when the prompt shows a clean candidate.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_OnAPersistentCandidateThatIsClean_DiscardsNothing()
	{
		// Arrange
		CandidateDevice device = new(_time) { ShowsDirtyMarker = true };
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(Persistent(), device, _time);

		// Act
		_ = await session.SendConfigAsync(["set a"], new ConfigOptions { CommitAfter = true }, Ct);

		// Assert
		Assert.Equal(0, device.Discards);
	}

	/// <summary>
	/// Verifies that the engine never discards while the session is already in the mode, so a commit that follows staged lines of the same session commits them.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheSessionIsAlreadyInTheMode_DoesNotDiscardWhatItStaged()
	{
		// Arrange
		CandidateDevice device = new(_time) { ShowsDirtyMarker = true };
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(Persistent(), device, _time);
		_ = await session.SendConfigAsync(["set a"], new ConfigOptions { ExitConfigMode = false }, Ct);

		// Act
		_ = await session.SendConfigAsync(["set b"], new ConfigOptions { CommitAfter = true }, Ct);

		// Assert
		Assert.Equal(0, device.Discards);
		Assert.Equal(["set a", "set b"], device.Running);
	}

	/// <summary>
	/// Verifies that lines the session staged and did not commit are discarded when the session leaves the mode, so a persistent candidate never outlives the session.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_OnAPersistentCandidateThatHoldsStagedLines_DiscardsThemBeforeLeaving()
	{
		// Arrange
		CandidateDevice device = new(_time) { ShowsDirtyMarker = true };
		DeviceSession session = await CandidateDescriptors.OpenAsync(Persistent(), device, _time);
		_ = await session.SendConfigAsync(["set a"], new ConfigOptions { ExitConfigMode = false }, Ct);
		Assert.Equal(["set a"], device.Candidate);

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Empty(device.Candidate);
		Assert.Equal(1, device.Discards);
		Assert.False(device.InConfig);
		string[] tail = [.. device.Transport.Writes.Where(static write => write != "\n").TakeLast(3)];
		Assert.Equal(["discard\n", "exit\n", "exit\n"], tail);
	}

	/// <summary>
	/// Verifies that lines left in the candidate that cannot be discarded stop the entry before a line is written.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheLeftoverLinesCannotBeDiscarded_ThrowsBeforeWritingAnyLine()
	{
		// Arrange
		CandidateDevice device = new(_time) { ShowsDirtyMarker = true, IgnoresDiscard = true };
		device.Candidate.Add("left-by-an-earlier-session");
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(Persistent(), device, _time);

		// Act
		DeviceModeException failure = await Assert.ThrowsAsync<DeviceModeException>(() => session.SendConfigAsync(["set a"], new ConfigOptions { CommitAfter = true }, Ct));

		// Assert
		Assert.Equal(DeviceModeKind.Config, failure.Kind);
		Assert.Equal(NetTillerFailureKind.ModeChangeFailed, failure.FailureKind);
		Assert.False(failure.IsRetriable);
		Assert.Equal(0, session.ConfigLinesSent);
		Assert.DoesNotContain("set a\n", device.Transport.Writes);
	}

	/// <summary>
	/// Verifies that the lines of a commit the device refused are discarded from a persistent candidate before the refusal is reported.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenRefusedOnAPersistentCandidate_DiscardsTheLinesBeforeThrowing()
	{
		// Arrange
		CandidateDevice device = new(_time) { ShowsDirtyMarker = true, CommitRefusal = "nothing doing" };
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(Persistent(), device, _time);
		_ = await session.SendConfigAsync(["set a"], new ConfigOptions { ExitConfigMode = false }, Ct);

		// Act
		_ = await Assert.ThrowsAsync<DeviceConfigException>(() => session.CommitAsync(cancellationToken: Ct));

		// Assert
		Assert.Empty(device.Candidate);
		Assert.Equal(1, device.Discards);
		Assert.True(session.IsShellStateKnown);
	}

	#endregion
}
