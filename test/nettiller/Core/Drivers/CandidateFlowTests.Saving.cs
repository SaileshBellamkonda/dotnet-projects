// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;

namespace GoldBull.NetTiller.Core;

public sealed partial class CandidateFlowTests
{
	#region A save that the platform cannot do

	/// <summary>
	/// Verifies that on a platform that needs a commit to persist and has no save command, <see cref="ConfigOptions.SaveAfter"/> without <see cref="ConfigOptions.CommitAfter"/> is refused before anything is written: the device
	/// receives nothing, nothing is staged, and the session stays usable. A dry run is checked as a send is.
	/// </summary>
	/// <param name="dryRun">Whether the send is only planned.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SendConfigAsync_WithSaveAfterAndNoCommitWhereThereIsNoSaveCommand_RefusesBeforeAnyWrite(bool dryRun)
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(CandidateDescriptors.Base() with { Save = null }, device, _time);
		int writesAfterOpen = device.Transport.Writes.Count;

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendConfigAsync(["set a"], new ConfigOptions { SaveAfter = true, DryRun = dryRun }, Ct));

		// Assert
		Assert.Equal("Device type 'candidate_test' has no save command: a commit is what persists configuration on this platform. Remove SaveAfter and commit the change (CommitAfter).", refusal.Message);
		Assert.Equal(DeviceStateImpact.None, refusal.DeviceStateImpact);
		Assert.Equal(writesAfterOpen, device.Transport.Writes.Count);
		Assert.Empty(device.Candidate);
		Assert.Equal(0, session.ConfigLinesSent);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that a save-only send on such a platform is refused with the message that says there is nothing to save, before anything is written.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithASaveOnlyWhereThereIsNoSaveCommand_SaysThereIsNothingToSave()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(CandidateDescriptors.Base() with { Save = null }, device, _time);
		int writesAfterOpen = device.Transport.Writes.Count;

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendConfigAsync([], new ConfigOptions { EnterConfigMode = false, ExitConfigMode = false, SaveAfter = true }, Ct));

		// Assert
		Assert.Equal("Device type 'candidate_test' has no save command: a commit is what persists configuration on this platform, so there is nothing to save.", refusal.Message);
		Assert.Equal(writesAfterOpen, device.Transport.Writes.Count);
	}

	/// <summary>
	/// Verifies that a send that also commits is refused before anything is written as well: nothing is staged and nothing is committed, where the save could only have failed after the commit. A dry run is checked as a send is.
	/// </summary>
	/// <param name="dryRun">Whether the send is only planned.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SendConfigAsync_WithSaveAfterAndACommitWhereThereIsNoSaveCommand_RefusesBeforeAnyWrite(bool dryRun)
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(CandidateDescriptors.Base() with { Save = null }, device, _time);
		int writesAfterOpen = device.Transport.Writes.Count;

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(
			() => session.SendConfigAsync(["set a"], new ConfigOptions { CommitAfter = true, SaveAfter = true, DryRun = dryRun }, Ct));

		// Assert
		Assert.Equal("Device type 'candidate_test' has no save command: a commit is what persists configuration on this platform. Remove SaveAfter and commit the change (CommitAfter).", refusal.Message);
		Assert.Equal(DeviceStateImpact.None, refusal.DeviceStateImpact);
		Assert.Equal(writesAfterOpen, device.Transport.Writes.Count);
		Assert.Empty(device.Commits);
		Assert.Empty(device.Running);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that a driver of the host's own that saves through its own <see cref="DeviceDriver.SaveAsync"/> and describes no save is refused as well, with a commit or without: what a platform can save is what its description says.
	/// </summary>
	/// <param name="commit">Whether the send also commits.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SendConfigAsync_WithSaveAfterOnADriverThatSavesWithoutADescription_RefusesBeforeAnyWrite(bool commit)
	{
		// Arrange
		CandidateDevice device = new(_time);
		DeviceDriverRegistry registry = DeviceDriverRegistry.CreateBuilder().Add("candidate_test", static () => new OwnSaveDriver(CandidateDescriptors.Base() with { Save = null })).Build();
		await using DeviceSession session = await TestSessions.OpenAsync(device.Transport, TestSessions.Options("candidate_test", _time, driverRegistry: registry));
		int writesAfterOpen = device.Transport.Writes.Count;

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendConfigAsync(["set a"], new ConfigOptions { SaveAfter = true, CommitAfter = commit }, Ct));

		// Assert
		Assert.Equal(writesAfterOpen, device.Transport.Writes.Count);
	}

	/// <summary>
	/// Verifies that on a platform that applies lines only at a commit and has a save command, a send of lines that asks to save and does not commit is refused before anything is written: the save would hold a configuration without those
	/// lines and report them saved. A dry run is checked as a send is.
	/// </summary>
	/// <param name="dryRun">Whether the send is only planned.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SendConfigAsync_WithSaveAfterAndNoCommitWhereTheSaveWouldNotHoldTheLines_RefusesBeforeAnyWrite(bool dryRun)
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(CandidateDescriptors.Base(), device, _time);
		int writesAfterOpen = device.Transport.Writes.Count;

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendConfigAsync(["set a"], new ConfigOptions { SaveAfter = true, DryRun = dryRun }, Ct));

		// Assert
		Assert.Equal("Device type 'candidate_test' applies configuration only when it is committed, so a save in a send that does not commit would not hold the lines of this send. Commit them in the same call (CommitAfter), or remove SaveAfter.", refusal.Message);
		Assert.Equal(DeviceStateImpact.None, refusal.DeviceStateImpact);
		Assert.Equal(writesAfterOpen, device.Transport.Writes.Count);
		Assert.Empty(device.Saves);
		Assert.Equal(0, session.ConfigLinesSent);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that a commit command among the lines does not stand for <see cref="ConfigOptions.CommitAfter"/>: nothing of the send judges whether it committed, so the send is refused before anything is written.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithSaveAfterAndACommitLineButNoCommitAfter_RefusesBeforeAnyWrite()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(CandidateDescriptors.Base(), device, _time);
		int writesAfterOpen = device.Transport.Writes.Count;

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendConfigAsync(["set a", "commit"], new ConfigOptions { SaveAfter = true }, Ct));

		// Assert
		Assert.Equal(writesAfterOpen, device.Transport.Writes.Count);
		Assert.Empty(device.Commits);
	}

	/// <summary>
	/// Verifies that a save-only send, which has no line that the save could miss, is not refused on such a platform.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithASaveOnlyWhereThePlatformCommits_Saves()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(CandidateDescriptors.Base(), device, _time);

		// Act
		ConfigResult result = await session.SendConfigAsync([], new ConfigOptions { EnterConfigMode = false, ExitConfigMode = false, SaveAfter = true }, Ct);

		// Assert
		Assert.True(result.Saved);
		Assert.Equal(["save"], device.Saves);
	}

	private sealed class OwnSaveDriver(PlatformDescriptor descriptor) : DeviceDriver(descriptor)
	{
		protected internal override ValueTask<string> SaveAsync(DriverContext context, string? command, CancellationToken cancellationToken) => ValueTask.FromResult("saved");
	}

	#endregion

	#region A confirmed commit and what comes after

	/// <summary>
	/// Verifies that a step that fails after the commit completed is reported as a confirmed commit whose later step failed: the change is on the device and must not be retried or rolled back blindly.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheSaveIsRefusedAfterTheCommit_ThrowsTheCommitWasConfirmed()
	{
		// Arrange
		CandidateDevice device = new(_time) { SaveReply = "refused" };
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(CandidateDescriptors.Base(), device, _time);

		// Act
		DeviceCommitOutcomeUnknownException failure = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(
			() => session.SendConfigAsync(["set a"], new ConfigOptions { CommitAfter = true, SaveAfter = true }, Ct));

		// Assert
		Assert.True(failure.CommitConfirmed);
		Assert.IsType<DeviceConfigException>(failure.InnerException);
		Assert.Contains("saving the configuration", failure.Message, StringComparison.Ordinal);
		Assert.Equal(["set a"], device.Running);
	}

	/// <summary>
	/// Verifies that a save the device refused after the commit leaves the shell at a prompt, so the report of the failure leaves the session usable and the cleanup still logs out.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheSaveIsRefusedAfterTheCommit_LeavesTheSessionUsable()
	{
		// Arrange
		CandidateDevice device = new(_time) { SaveReply = "refused" };
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(CandidateDescriptors.Base(), device, _time);
		_ = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(() => session.SendConfigAsync(["set a"], new ConfigOptions { CommitAfter = true, SaveAfter = true }, Ct));

		// Act
		CommandResult result = await session.SendCommandAsync("show", null, Ct);

		// Assert
		Assert.True(session.IsShellStateKnown);
		Assert.NotNull(result);
	}

	/// <summary>
	/// Verifies that a step the channel failed in after the commit does not leave the session usable: the device never answered, so the shell is not known to be at a prompt.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheChannelFailsAfterTheCommit_DoesNotLeaveTheSessionUsable()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(CandidateDescriptors.Base(), device, _time);
		_ = device.Transport.On("exit\n", []);

		// Act
		DeviceCommitOutcomeUnknownException failure = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(
			() => session.SendConfigAsync(["set a"], new ConfigOptions { CommitAfter = true }, Ct));

		// Assert
		Assert.True(failure.CommitConfirmed);
		Assert.False(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that a failure to leave the mode after the commit is a confirmed commit whose later step failed, with the mode failure as the inner exception.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheModeCannotBeLeftAfterTheCommit_ThrowsTheCommitWasConfirmed()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(CandidateDescriptors.Base(), device, _time);
		_ = device.Transport.On("exit\n", "exit\r\ndev(cfg)#");

		// Act
		DeviceCommitOutcomeUnknownException failure = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(
			() => session.SendConfigAsync(["set a"], new ConfigOptions { CommitAfter = true }, Ct));

		// Assert
		Assert.True(failure.CommitConfirmed);
		Assert.IsType<DeviceModeException>(failure.InnerException);
		Assert.Contains("leaving configuration mode", failure.Message, StringComparison.Ordinal);
		Assert.Equal(NetTillerFailureKind.CommitOutcomeUnknown, failure.FailureKind);
	}

	/// <summary>
	/// Verifies that a send that commits and saves reports both steps and leaves the mode between them.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithCommitAndSave_ReportsBothAndLeavesTheModeBetween()
	{
		// Arrange
		CandidateDevice device = new(_time);
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(CandidateDescriptors.Base(), device, _time);
		int before = device.Transport.Writes.Count;

		// Act
		ConfigResult result = await session.SendConfigAsync(["set a"], new ConfigOptions { CommitAfter = true, SaveAfter = true }, Ct);

		// Assert
		Assert.True(result.Committed);
		Assert.True(result.Saved);
		string[] written = [.. device.Transport.Writes.Skip(before).Where(static write => write != "\n")];
		Assert.Equal(["configure\n", "set a\n", "commit\n", "exit\n", "configure\n", "save\n"], written);
	}

	#endregion
}
