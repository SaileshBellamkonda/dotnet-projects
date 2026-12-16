// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

public sealed partial class NokiaSrlDriverTests
{
	#region Sending configuration lines

	/// <summary>
	/// Verifies that, like the other private-candidate drivers, a configuration set without commit does not leave configuration mode (leaving would discard the lines).
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithoutCommit_StaysInConfigModeWithTheCandidate()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		ConfigResult result = await session.SendConfigAsync([LINE_ONE, LINE_TWO], null, Ct);

		// Assert
		Assert.Equal(["\n", "enter candidate private\n", LINE_ONE + "\n", LINE_TWO + "\n"], NokiaSrlScript.WithoutCandidateNames(transport.Writes.Skip(writesAfterOpen)));
		Assert.True(device.InConfig);
		Assert.Equal([LINE_ONE, LINE_TWO], device.Candidate);
		Assert.Empty(device.Running);
		Assert.False(result.Committed);
	}

	/// <summary>
	/// Verifies the exact writes of a configuration set with commit: enter, lines, the mode check of the commit, <c>commit stay</c>, then leave configuration mode without a
	/// discard (nothing is left to discard).
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithCommitAfter_CommitsThenLeavesConfigMode()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		ConfigResult result = await session.SendConfigAsync([LINE_ONE, LINE_TWO], new ConfigOptions { CommitAfter = true }, Ct);

		// Assert
		Assert.Equal(
			["\n", "enter candidate private\n", LINE_ONE + "\n", LINE_TWO + "\n", "\n", "commit stay\n", "\n", "enter running\n"],
			NokiaSrlScript.WithoutCandidateNames(transport.Writes.Skip(writesAfterOpen)));
		Assert.True(result.Committed);
		Assert.Equal(["commit stay"], device.Commits);
		Assert.Equal([LINE_ONE, LINE_TWO], device.Running);
		Assert.Empty(device.Candidate);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that a rejected line (found with the driver's default error pattern) with commit requested leaves configuration mode, which discards the partial candidate.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheDefaultErrorPatternMatchesWithCommit_DiscardsThePartialCandidate()
	{
		// Arrange
		NokiaSrlScript device = new();
		device.RejectedConfig.Add("set / bogus-path foo");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync([LINE_ONE, "set / bogus-path foo", "set / never sent"], new ConfigOptions { CommitAfter = true }, Ct));

		// Assert
		Assert.Equal("set / bogus-path foo", exception.Command);
		Assert.Equal("Parsing error:", exception.MatchedError);
		Assert.DoesNotContain("bogus", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("set / never sent\n", transport.Writes);
		Assert.Empty(device.Commits);
		Assert.Empty(device.Candidate);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that without commit a rejected line leaves the session in configuration mode with the earlier lines pending (the session discards them when it ends).
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheDefaultErrorPatternMatchesWithoutCommit_StaysInConfigMode()
	{
		// Arrange
		NokiaSrlScript device = new();
		device.RejectedConfig.Add("set / bogus-path foo");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync([LINE_ONE, "set / bogus-path foo"], null, Ct));

		// Assert
		Assert.Equal("set / bogus-path foo", exception.Command);
		Assert.True(device.InConfig);
		Assert.Equal([LINE_ONE], device.Candidate);
	}

	#endregion

	#region Commit

	/// <summary>
	/// Verifies that committing from running mode enters configuration mode first and sends <c>commit stay</c>.
	/// </summary>
	[Fact]
	public async Task CommitAsync_FromRunningMode_EntersConfigModeThenCommitsStay()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		string output = await session.CommitAsync(null, Ct);

		// Assert
		Assert.Equal(["\n", "enter candidate private\n", "commit stay\n"], NokiaSrlScript.WithoutCandidateNames(transport.Writes.Skip(writesAfterOpen)));
		Assert.EndsWith("A:admin@n1# ", output, StringComparison.Ordinal);
		Assert.Equal(["commit stay"], device.Commits);
		Assert.True(device.InConfig);
	}

	/// <summary>
	/// Verifies that the captured success texts of <c>commit stay</c> (applied, and nothing to commit) are the markers the driver accepts.
	/// </summary>
	/// <param name="capture">The name of the capture in <see cref="NokiaSrlCaptures"/>.</param>
	[Theory]
	[InlineData(nameof(NokiaSrlCaptures.CommitOk))]
	[InlineData(nameof(NokiaSrlCaptures.CommitNothing))]
	public async Task CommitAsync_WithTheCapturedSuccessReply_Succeeds(string capture)
	{
		// Arrange
		string transcript = (string)typeof(NokiaSrlCaptures).GetProperty(capture)!.GetValue(null)!;
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		await session.EnterConfigModeAsync(null, Ct);
		transport.On("commit stay\n", transcript.Replace("--{ + candidate private private-admin }--", "--{ candidate private private-admin }--", StringComparison.Ordinal));

		// Act
		string output = await session.CommitAsync(null, Ct);

		// Assert
		Assert.Contains("Starting new transaction.", output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the failure of a commit (the device rejects a line at commit time, text from the capture) raises a configuration exception that carries the device output but
	/// not in its message, and that the candidate is discarded so the rejected lines do not stay on the device.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenTheDeviceRejectsTheCommit_ThrowsDeviceConfigExceptionAndDiscards()
	{
		// Arrange
		NokiaSrlScript device = new() { FailCommits = true };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		await session.SendConfigAsync(["set / network-instance default interface ethernet-1/1.0"], new ConfigOptions { ExitConfigMode = false }, Ct);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(() => session.CommitAsync(null, Ct));

		// Assert
		Assert.Equal("commit stay", exception.Command);
		Assert.Equal("Commit failed", exception.MatchedError);
		Assert.Contains("subinterface ethernet-1/1.0 not found", exception.Output, StringComparison.Ordinal);
		Assert.DoesNotContain("subinterface", exception.Message, StringComparison.Ordinal);
		Assert.Empty(device.Commits);
		Assert.Empty(device.Running);
		Assert.Empty(device.Candidate);
		Assert.Equal(1, device.DiscardCount);
	}

	/// <summary>
	/// Verifies that a reply that is neither of the success texts is a failure, never a silent success.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenTheReplyHasNoSuccessMarker_ThrowsDeviceConfigException()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		await session.EnterConfigModeAsync(null, Ct);
		transport.On("commit stay\n", "commit stay\r\nsomething else happened\r\n\r\n--{ * candidate private private-admin }--[  ]--\r\nA:admin@n1# ");

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(() => session.CommitAsync(null, Ct));

		// Assert
		Assert.Equal("commit stay", exception.Command);
		Assert.Null(exception.MatchedError);
		Assert.Contains("something else happened", exception.Output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a commit whose reply never arrives is an unknown outcome, not a read timeout: the commit may still complete on the device.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenTheDeviceStopsAnswering_ThrowsDeviceCommitOutcomeUnknownException()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		await session.EnterConfigModeAsync(null, Ct);
		transport.On("commit stay\n", "commit stay\r\n");

		// Act
		DeviceCommitOutcomeUnknownException exception = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(() => session.CommitAsync(null, TimeSpan.FromSeconds(5), Ct));

		// Assert
		Assert.False(exception.CommitConfirmed);
		Assert.IsAssignableFrom<DeviceReadTimeoutException>(exception.InnerException);
	}

	/// <summary>
	/// Verifies that a commit comment is refused before anything is written, whatever it says: the comment syntax of the commit is not verified against a device.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithAComment_ThrowsArgumentExceptionWithoutWriting()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(() => session.CommitAsync("Nightly change", Ct));

		// Assert
		Assert.Equal("comment", exception.ParamName);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
		Assert.Empty(device.Commits);
	}

	/// <summary>
	/// Verifies that a commit comment of the configuration options is refused before the lines are staged.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithCommitComment_ThrowsDeviceUnsupportedExceptionBeforeWriting()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		await Assert.ThrowsAsync<DeviceUnsupportedException>(
			() => session.SendConfigAsync([LINE_ONE], new ConfigOptions { CommitAfter = true, CommitComment = "Nightly change" }, Ct));

		// Assert
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
		Assert.Empty(device.Candidate);
	}

	/// <summary>
	/// Verifies the commit model the driver advertises, and why it is advertised: the candidate is the device's private one, kept across sessions, which the driver itself discards.
	/// </summary>
	[Fact]
	public void Driver_CommitModel_IsAPrivateCandidateTheDriverDiscards()
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve("nokia_srl");

		// Act & Assert
		Assert.True(driver.SupportsCommit);
		Assert.True(driver.RequiresCommitToPersist);
		Assert.True(driver.DiscardsUncommittedOnExit);
		Assert.False(driver.SupportsCandidateDiscard);
		Assert.False(driver.SupportsEnableMode);
		Assert.Equal("save startup", driver.Platform.Save!.Command);
		Assert.Equal("quit", driver.Platform.Terminal.LogoutCommand);
	}

	/// <summary>
	/// Verifies that a one-shot send without a commit, and a commit-only call, are refused by the persistence rule: both would lose the lines, or commit nothing.
	/// </summary>
	[Fact]
	public void ThrowIfConfigWouldNotPersist_WithoutCommitAndCommitOnly_AreRefused()
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve("nokia_srl");

		// Act & Assert
		DeviceConfigException lost = Assert.Throws<DeviceConfigException>(() => driver.ThrowIfConfigWouldNotPersist("nokia_srl", [LINE_ONE], new ConfigOptions()));
		Assert.Contains("CommitAfter", lost.Message, StringComparison.Ordinal);
		Assert.Throws<DeviceUnsupportedException>(() => driver.ThrowIfConfigWouldNotPersist("nokia_srl", [], new ConfigOptions { CommitAfter = true }));
		driver.ThrowIfConfigWouldNotPersist("nokia_srl", [LINE_ONE], new ConfigOptions { CommitAfter = true });
		driver.ThrowIfConfigWouldNotPersist("nokia_srl", [LINE_ONE], new ConfigOptions { CommitAfter = true, SaveAfter = true });
	}

	#endregion
}
