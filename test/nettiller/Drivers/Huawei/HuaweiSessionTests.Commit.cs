// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Huawei;

public partial class HuaweiSessionTests
{
	#region VRPv8 commit

	/// <summary>
	/// Verifies that the VRPv8 driver does not leave system view after a configuration set without commit (the candidate
	/// would be lost), even though the configuration options ask to exit.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_OnVrpv8WithoutCommit_StaysInSystemViewWithTheCandidate()
	{
		// Arrange
		HuaweiScript device = new(vrpv8: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("huawei_vrpv8", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		ConfigResult result = await session.SendConfigAsync(["interface GigabitEthernet0/0/1", "description uplink"], null, Ct);

		// Assert
		Assert.Equal(
			["\n", "system-view\n", "\n", "interface GigabitEthernet0/0/1\n", "description uplink\n"],
			transport.Writes.Skip(writesAfterOpen));
		Assert.True(device.InSystemView);
		Assert.Equal(["interface GigabitEthernet0/0/1", "description uplink"], device.Candidate);
		Assert.Empty(device.Running);
		Assert.False(result.Committed);
	}

	/// <summary>
	/// Verifies the exact writes of a VRPv8 configuration set with commit: enter, lines, commit, leave system view.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_OnVrpv8WithCommitAfter_CommitsThenReturns()
	{
		// Arrange
		HuaweiScript device = new(vrpv8: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("huawei_vrpv8", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		ConfigResult result = await session.SendConfigAsync(["interface GigabitEthernet0/0/1", "description uplink"], new ConfigOptions { CommitAfter = true }, Ct);

		// Assert
		Assert.Equal(
			["\n", "system-view\n", "\n", "interface GigabitEthernet0/0/1\n", "description uplink\n", "\n", "commit\n", "\n", "return\n", "\n", "\n"],
			transport.Writes.Skip(writesAfterOpen));
		Assert.True(result.Committed);
		Assert.Equal(["commit"], device.Commits);
		Assert.Equal(["interface GigabitEthernet0/0/1", "description uplink"], device.Running);
		Assert.Empty(device.Candidate);
		Assert.False(device.InSystemView);
	}

	/// <summary>
	/// Verifies that the commit comment is quoted.
	/// </summary>
	[Fact]
	public async Task CommitAsync_OnVrpv8WithComment_SendsQuotedComment()
	{
		// Arrange
		HuaweiScript device = new(vrpv8: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("huawei_vrpv8", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		await session.CommitAsync("Nightly change", Ct);

		// Assert
		Assert.Equal(["\n", "system-view\n", "\n", "commit description \"Nightly change\"\n", "\n", "return\n", "\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.Equal(["commit description \"Nightly change\""], device.Commits);
	}

	/// <summary>
	/// Verifies that a <c>]</c> inside the comment (a ticket reference) does not end the read at the command echo.
	/// </summary>
	[Fact]
	public async Task CommitAsync_OnVrpv8WithBracketInComment_ReadsThroughToThePrompt()
	{
		// Arrange
		HuaweiScript device = new(vrpv8: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("huawei_vrpv8", transport, _time);
		await session.SendConfigAsync(["description uplink"], null, Ct);

		// Act
		await session.CommitAsync("[JIRA-1] upgrade", Ct);

		// Assert
		Assert.Equal(["commit description \"[JIRA-1] upgrade\""], device.Commits);
		Assert.Equal(["description uplink"], device.Running);
		Assert.False(device.InSystemView);
	}

	/// <summary>
	/// Verifies that a failed commit raises a configuration exception that carries the device output but not in its
	/// message.
	/// </summary>
	[Fact]
	public async Task CommitAsync_OnVrpv8WhenTheDeviceReportsFailure_ThrowsDeviceConfigException()
	{
		// Arrange
		HuaweiScript device = new(vrpv8: true) { FailCommits = true };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("huawei_vrpv8", transport, _time);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(() => session.CommitAsync(null, Ct));

		// Assert
		Assert.Equal("commit", exception.Command);
		Assert.Equal(NetTillerFailureKind.ConfigRejected, exception.FailureKind);
		Assert.False(exception.IsRetriable);
		Assert.Equal(DeviceStateImpact.Unknown, exception.DeviceStateImpact);
		Assert.False(string.IsNullOrEmpty(exception.MatchedError));
		Assert.Contains(exception.MatchedError, exception.Output, StringComparison.Ordinal);
		Assert.DoesNotContain(exception.MatchedError, exception.Message, StringComparison.Ordinal);
		Assert.Empty(device.Commits);
	}

	/// <summary>
	/// Verifies that leaving the system view with uncommitted lines, here after a rejected line, answers the question of <c>return</c> with <c>N</c> in either wording: the user view comes back and nothing is committed.
	/// </summary>
	/// <param name="shortQuestion">Whether the device asks in the wording of the NE series.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SendConfigAsync_OnVrpv8WhenALineIsRejected_DeclinesTheExitQuestion(bool shortQuestion)
	{
		// Arrange
		HuaweiScript device = new(vrpv8: true) { ShortExitQuestion = shortQuestion };
		_ = device.RejectedConfig.Add("bogus");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("huawei_vrpv8", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		_ = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync(["description uplink", "bogus"], new ConfigOptions { CommitAfter = true }, Ct));

		// Assert
		Assert.Equal(["return\n", "N\n"], transport.Writes.Skip(writesAfterOpen).SkipWhile(static write => write != "return\n").Take(2));
		Assert.False(device.InSystemView);
		Assert.Empty(device.Candidate);
		Assert.Empty(device.Running);
	}

	/// <summary>
	/// Verifies that closing a session with uncommitted lines answers the question of <c>return</c> with <c>N</c> and then logs out.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_OnVrpv8WithUncommittedLines_DeclinesTheExitQuestionAndLogsOut()
	{
		// Arrange
		HuaweiScript device = new(vrpv8: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("huawei_vrpv8", transport, _time);
		_ = await session.SendConfigAsync(["description uplink"], null, Ct);

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Contains("N\n", transport.Writes);
		Assert.True(device.LoggedOut);
		Assert.Empty(device.Running);
	}

	/// <summary>
	/// Verifies that a commit line the device takes without committing fails the commit, because <c>return</c> still asks about the lines, and that they are dropped.
	/// </summary>
	[Fact]
	public async Task CommitAsync_OnVrpv8WhenTheLinesStayUncommitted_ThrowsDeviceConfigException()
	{
		// Arrange
		HuaweiScript device = new(vrpv8: true) { IgnoreCommits = true };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("huawei_vrpv8", transport, _time);
		_ = await session.SendConfigAsync(["description uplink"], null, Ct);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(() => session.CommitAsync(null, Ct));

		// Assert
		Assert.Equal("Uncommitted configurations found", exception.MatchedError);
		Assert.False(device.InSystemView);
		Assert.Empty(device.Running);
	}

	/// <summary>
	/// Verifies that a comment with a forbidden character is rejected before anything is sent.
	/// </summary>
	[Theory]
	[InlineData("say \"hi\"")]
	[InlineData("trailing backslash\\")]
	[InlineData("line one\nline two")]
	[InlineData("bad\rcomment")]
	public async Task CommitAsync_OnVrpv8WithInvalidComment_ThrowsArgumentExceptionWithoutWriting(string comment)
	{
		// Arrange
		HuaweiScript device = new(vrpv8: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("huawei_vrpv8", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(() => session.CommitAsync(comment, Ct));

		// Assert
		Assert.Equal("comment", exception.ParamName);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
		Assert.Empty(device.Commits);
	}

	/// <summary>
	/// Verifies that the VRPv8 commit model is advertised and the plain driver has none.
	/// </summary>
	[Theory]
	[InlineData("huawei_vrpv8", true)]
	[InlineData("huawei", false)]
	[InlineData("huawei_vrp", false)]
	public void Driver_CommitModel_MatchesTheVrpGeneration(string deviceType, bool commitModel)
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve(deviceType);

		// Act & Assert
		Assert.Equal(commitModel, driver.RequiresCommitToPersist);
		Assert.Equal(commitModel, driver.SupportsCommit);
		Assert.False(driver.SupportsEnableMode);
	}

	#endregion
}
