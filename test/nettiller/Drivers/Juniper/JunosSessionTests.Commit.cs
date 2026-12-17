// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Juniper;

public sealed partial class JunosSessionTests
{
	#region Commit

	/// <summary>
	/// Verifies that committing from the CLI enters configuration mode first and sends a plain <c>commit</c>.
	/// </summary>
	[Fact]
	public async Task CommitAsync_FromCli_EntersConfigModeThenCommits()
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		string output = await session.CommitAsync(null, Ct);

		// Assert
		Assert.Equal(["\n", "configure\n", "\n", "commit\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.Contains("commit complete", output, StringComparison.Ordinal);
		Assert.EndsWith("netops@junos1# ", output, StringComparison.Ordinal);
		Assert.Equal(["commit"], device.Commits);
		Assert.True(device.InConfig);
	}

	/// <summary>
	/// Verifies that the comment of <see cref="DeviceSession.CommitAsync"/> is quoted.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithComment_SendsQuotedComment()
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);

		// Act
		await session.CommitAsync("Nightly change", Ct);

		// Assert
		Assert.Equal(["commit comment \"Nightly change\""], device.Commits);
	}

	/// <summary>
	/// Verifies the commit line for every combination of options: the delay follows the confirmed word, then the comment, then the and-quit word.
	/// </summary>
	[Theory]
	[InlineData(false, false, null, null, false, "commit")]
	[InlineData(false, false, null, "c1", false, "commit comment \"c1\"")]
	[InlineData(false, true, null, null, false, "commit confirmed")]
	[InlineData(false, true, 5, null, false, "commit confirmed 5")]
	[InlineData(false, true, 5, "c1", false, "commit confirmed 5 comment \"c1\"")]
	[InlineData(true, false, null, null, false, "commit check")]
	[InlineData(false, false, null, null, true, "commit and-quit")]
	[InlineData(false, false, null, "c1", true, "commit comment \"c1\" and-quit")]
	public async Task CommitAsync_WithOptions_BuildsTheCommitLine(bool check, bool confirm, int? confirmDelay, string? comment, bool andQuit, string expected)
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		JuniperJunosDriver driver = new();
		JuniperJunosCommitOptions options = new() { Check = check, Confirm = confirm, ConfirmDelay = confirmDelay, Comment = comment, AndQuit = andQuit };

		// Act
		string output = await driver.CommitAsync(session, options, Ct);

		// Assert
		Assert.Contains(expected + "\n", transport.Writes);
		Assert.Equal(!andQuit, device.InConfig);
		Assert.Equal(!check, device.Commits.Contains(expected));
		Assert.Contains(check ? "configuration check succeeds" : "commit complete", output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a confirmed commit is recognized by its own success marker, and that the <c>#</c> of the rollback
	/// message line is not mistaken for the configuration prompt.
	/// </summary>
	[Fact]
	public async Task CommitAsync_Confirmed_ReadsToThePromptPastTheRollbackMessage()
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		JuniperJunosDriver driver = new();

		// Act
		string output = await driver.CommitAsync(session, new JuniperJunosCommitOptions { Confirm = true, ConfirmDelay = 3 }, Ct);

		// Assert
		Assert.Contains("commit confirmed will be automatically rolled back in 3 minutes", output, StringComparison.Ordinal);
		Assert.EndsWith("netops@junos1# ", output, StringComparison.Ordinal);
		Assert.True(device.InConfig);
	}

	/// <summary>
	/// Verifies that a commit that changes the host name still ends at the new prompt (the read ends at a trailing
	/// <c>#</c> as well as at the old base prompt).
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenTheHostNameChanges_EndsAtTheNewPrompt()
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		await session.SendConfigAsync(["set system host-name renamed"], new ConfigOptions { ExitConfigMode = false }, Ct);
		TimeSpan before = _time.Elapsed;

		// Act
		string output = await session.CommitAsync(null, Ct);

		// Assert
		Assert.EndsWith("netops@renamed# ", output, StringComparison.Ordinal);
		Assert.Equal("renamed", device.Hostname);
		Assert.True(_time.Elapsed - before < TimeSpan.FromSeconds(5));
	}

	/// <summary>
	/// Verifies that a <c>#</c>, a <c>&gt;</c>, and the base prompt inside the comment do not end the read at the echo.
	/// </summary>
	[Theory]
	[InlineData("CHG #123")]
	[InlineData("moved a > b")]
	[InlineData("upgrade netops@junos1")]
	public async Task CommitAsync_WithPromptLikeTextInComment_ReadsThroughToThePrompt(string comment)
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);

		// Act
		string output = await session.CommitAsync(comment, Ct);

		// Assert
		Assert.Equal([$"commit comment \"{comment}\""], device.Commits);
		Assert.EndsWith("netops@junos1# ", output, StringComparison.Ordinal);
		Assert.True(device.InConfig);
	}

	/// <summary>
	/// Verifies that a failed commit raises a configuration exception that carries the device output but not in its message.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenTheDeviceReportsFailure_ThrowsDeviceConfigException()
	{
		// Arrange
		JunosScript device = new() { FailCommits = true };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(() => session.CommitAsync(null, Ct));

		// Assert
		Assert.Equal("commit", exception.Command);
		Assert.Contains("configuration check-out failed", exception.Output, StringComparison.Ordinal);
		Assert.DoesNotContain("check-out", exception.Message, StringComparison.Ordinal);
		Assert.Empty(device.Commits);
	}

	/// <summary>
	/// Verifies that unsupported argument combinations, comments with a forbidden character, and control characters are
	/// rejected before anything is sent.
	/// </summary>
	[Theory]
	[InlineData(true, true, null, null)]
	[InlineData(true, false, null, "comment")]
	[InlineData(true, false, 5, null)]
	[InlineData(false, false, 5, null)]
	[InlineData(false, true, 0, null)]
	[InlineData(false, true, -3, null)]
	[InlineData(false, false, null, "say \"hi\"")]
	[InlineData(false, false, null, "trailing backslash\\")]
	[InlineData(false, false, null, "line one\nline two")]
	[InlineData(false, false, null, "bad\rcomment")]
	public async Task CommitAsync_WithInvalidOptions_ThrowsArgumentExceptionWithoutWriting(bool check, bool confirm, int? confirmDelay, string? comment)
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		JuniperJunosDriver driver = new();
		JuniperJunosCommitOptions options = new() { Check = check, Confirm = confirm, ConfirmDelay = confirmDelay, Comment = comment };
		int writesAfterOpen = transport.Writes.Count;

		// Act
		ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(() => driver.CommitAsync(session, options, Ct));

		// Assert
		Assert.Equal("options", exception.ParamName);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
		Assert.Empty(device.Commits);
	}

	/// <summary>
	/// Verifies that a comment with a line break cannot inject a second command through the standard commit API.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithLineBreakInComment_ThrowsArgumentException()
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);

		// Act
		Task<string> commit = session.CommitAsync("ok\nrollback 1", Ct);

		// Assert
		await Assert.ThrowsAsync<ArgumentException>(() => commit);
		Assert.DoesNotContain(transport.Writes, write => write.Contains("rollback", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the commit model is advertised, so the engine and callers can guard against uncommitted candidates.
	/// </summary>
	[Fact]
	public void Driver_CommitModel_RequiresCommitToPersist()
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve("juniper_junos");

		// Act & Assert
		Assert.True(driver.RequiresCommitToPersist);
		Assert.True(driver.SupportsCommit);
		Assert.False(driver.SupportsEnableMode);
	}

	#endregion
}
