// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of a save that follows configuration lines which an earlier call of the same session wrote and did not commit, on a platform that applies lines only at a commit and has a save command: the save would not hold them, so it
/// is refused before anything is written, until the lines are committed or dropped.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class StagedLinesSaveTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Token => TestSessions.Token;

	private Task<DeviceSession> OpenAsync(CandidateDevice device, PlatformDescriptor? descriptor = null) => CandidateDescriptors.OpenAsync(descriptor ?? CandidateDescriptors.Base(), device, _time);

	// A candidate that others share keeps its lines when a session leaves the configuration mode.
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

	private static async Task AssertSaveRefusedAsync(DeviceSession session, CandidateDevice device, Func<Task> save)
	{
		int writes = device.Transport.Writes.Count;

		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(save);

		Assert.Contains("not committed", refusal.Message, StringComparison.Ordinal);
		Assert.Equal(DeviceStateImpact.None, refusal.DeviceStateImpact);
		Assert.Equal(writes, device.Transport.Writes.Count);
		Assert.Empty(device.Saves);
	}

	/// <summary>
	/// Verifies that a send without lines that only asks to save is refused when the session holds lines that are not committed, in a dry run too.
	/// </summary>
	/// <param name="dryRun">Whether the send is a dry run.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SendConfigAsync_SaveOnlyAfterStagedLines_IsRefusedBeforeWriting(bool dryRun)
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device);
		_ = await session.SendConfigAsync(["set x"], null, Token);

		// Act and assert
		await AssertSaveRefusedAsync(session, device, () => session.SendConfigAsync([], new ConfigOptions { SaveAfter = true, DryRun = dryRun }, Token));
	}

	/// <summary>
	/// Verifies that a save of the session is refused when the session holds lines that are not committed.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SaveConfigAsync_AfterStagedLines_IsRefusedBeforeWriting()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device);
		_ = await session.SendConfigAsync(["set x"], null, Token);

		// Act and assert
		await AssertSaveRefusedAsync(session, device, () => session.SaveConfigAsync(cancellationToken: Token));
	}

	/// <summary>
	/// Verifies that a commit of the staged lines allows the save again.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SaveConfigAsync_AfterTheStagedLinesWereCommitted_Saves()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device);
		_ = await session.SendConfigAsync(["set x"], null, Token);
		_ = await session.CommitAsync(cancellationToken: Token);

		// Act
		_ = await session.SaveConfigAsync(cancellationToken: Token);

		// Assert
		Assert.Single(device.Saves);
	}

	/// <summary>
	/// Verifies that a commit check leaves the staged lines where they are, so the save stays refused.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SaveConfigAsync_AfterOnlyACommitCheck_IsStillRefused()
	{
		// Arrange
		CandidateDevice device = new(_time) { CheckReply = "commit complete" };
		PlatformDescriptor stock = CandidateDescriptors.Base();
		await using DeviceSession session = await OpenAsync(device, stock with { Commit = stock.Commit with { Features = CommitFeatures.Check, CheckCommand = "commit check", CheckSuccessPatterns = ["commit complete"] } });
		_ = await session.SendConfigAsync(["set x"], null, Token);
		_ = await session.CommitAsync(new CommitRequest { Check = true }, Token);

		// Act and assert
		await AssertSaveRefusedAsync(session, device, () => session.SaveConfigAsync(cancellationToken: Token));
	}

	/// <summary>
	/// Verifies that leaving the configuration mode, which drops uncommitted lines on this platform, allows the save again.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SaveConfigAsync_AfterLeavingConfigurationModeDroppedTheStagedLines_Saves()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device);
		_ = await session.SendConfigAsync(["set x"], null, Token);
		_ = await session.ExitConfigModeAsync(Token);

		// Act
		_ = await session.SaveConfigAsync(cancellationToken: Token);

		// Assert
		Assert.Single(device.Saves);
	}

	/// <summary>
	/// Verifies that leaving the configuration mode does not allow the save where the lines stay in the candidate.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SaveConfigAsync_AfterLeavingAModeThatKeepsTheStagedLines_IsStillRefused()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device, Shared());
		_ = await session.SendConfigAsync(["set x"], null, Token);
		_ = await session.ExitConfigModeAsync(Token);

		// Act and assert
		await AssertSaveRefusedAsync(session, device, () => session.SaveConfigAsync(cancellationToken: Token));
	}

	/// <summary>
	/// Verifies that a rejected send whose cleanup left the configuration mode, which drops the lines on this platform, does not keep the save refused.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SaveConfigAsync_AfterARejectedSendWhoseCleanupDroppedTheLines_Saves()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device);
		_ = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync(["set x", "bad y"], new ConfigOptions { CommitAfter = true }, Token));

		// Act
		_ = await session.SaveConfigAsync(cancellationToken: Token);

		// Assert
		Assert.Single(device.Saves);
	}

	/// <summary>
	/// Verifies that a confirmed discard of the candidate allows the save again.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SaveConfigAsync_AfterAConfirmedDiscard_Saves()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device, Shared());
		_ = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync(["set x", "bad y"], new ConfigOptions { CommitAfter = true, DiscardCandidateOnError = true, ErrorPattern = "^% Error" }, Token));
		Assert.Equal(1, device.Discards);

		// Act
		_ = await session.SaveConfigAsync(cancellationToken: Token);

		// Assert
		Assert.Single(device.Saves);
	}

	/// <summary>
	/// Verifies that a send that commits and saves, after staged lines, is accepted: its commit holds them.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_CommitAndSaveAfterStagedLines_IsAccepted()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await OpenAsync(device);
		_ = await session.SendConfigAsync(["set x"], null, Token);

		// Act
		ConfigResult result = await session.SendConfigAsync(["set y"], new ConfigOptions { CommitAfter = true, SaveAfter = true }, Token);

		// Assert
		Assert.True(result.Saved);
		Assert.Single(device.Saves);
	}
}
