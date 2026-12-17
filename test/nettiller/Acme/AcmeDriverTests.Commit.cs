// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Acme;

public sealed partial class AcmeDriverTests
{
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
}
