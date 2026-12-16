// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

public sealed partial class NokiaSrlDriverTests
{
	#region Configuration mode

	/// <summary>
	/// Verifies the configuration-mode round trip and the exact commands sent: <c>enter candidate private</c>, then <c>enter running</c> (nothing is uncommitted).
	/// </summary>
	[Fact]
	public async Task EnterAndExitConfigModeAsync_RoundTrip_UsesEnterCandidatePrivateAndEnterRunning()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		string enterOutput = await session.EnterConfigModeAsync(null, Ct);
		bool inConfig = await session.IsInConfigModeAsync(Ct);
		await session.ExitConfigModeAsync(Ct);
		bool stillInConfig = await session.IsInConfigModeAsync(Ct);

		// Assert
		Assert.True(inConfig);
		Assert.False(stillInConfig);
		Assert.Matches(@"--\{ candidate private nettiller-[0-9a-f]{12} \}--\[  \]--", enterOutput);
		Assert.Equal(["\n", "enter candidate private\n", "\n", "\n", "enter running\n", "\n"], NokiaSrlScript.WithoutCandidateNames(transport.Writes.Skip(writesAfterOpen)));
		Assert.Equal(0, device.DiscardCount);
	}

	/// <summary>
	/// Verifies, for every form of the context line, whether the session counts as being in configuration mode: only a candidate does, with or without flags.
	/// </summary>
	/// <param name="context">The context line.</param>
	/// <param name="expected">Whether it is configuration mode.</param>
	[Theory]
	[InlineData("--{ running }--[  ]--", false)]
	[InlineData("--{ + running }--[  ]--", false)]
	[InlineData("--{ * running }--[  ]--", false)]
	[InlineData("--{ candidate private private-admin }--[  ]--", true)]
	[InlineData("--{ + candidate private private-admin }--[  ]--", true)]
	[InlineData("--{ * candidate private private-admin }--[  ]--", true)]
	[InlineData("--{ +* candidate private private-admin }--[  ]--", true)]
	[InlineData("--{ !+* candidate shared default }--[ interface ethernet-1/1 ]--", true)]
	[InlineData("--{ candidate private nettiller-0123456789ab }--[  ]--", true)]
	[InlineData("--{ [FACTORY] + running }--[  ]--", false)]
	[InlineData("--{ [FACTORY] + candidate private nettiller-0123456789ab }--[  ]--", true)]
	[InlineData("--{ [FACTORY] +* candidate private nettiller-0123456789ab }--[  ]--", true)]
	public async Task IsInConfigModeAsync_WithTheContextLine_ReadsTheDatastore(string context, bool expected)
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		transport.On("\n", "\r\n\r\n" + context + "\r\nA:admin@n1# ");

		// Act
		bool inConfig = await session.IsInConfigModeAsync(Ct);

		// Assert
		Assert.Equal(expected, inConfig);
	}

	/// <summary>
	/// Verifies which context lines make the driver discard before it leaves the candidate: the <c>*</c> flag of uncommitted changes does, the <c>+</c> of an unsaved running
	/// configuration does not.
	/// </summary>
	/// <param name="context">The context line of the candidate.</param>
	/// <param name="discards">Whether <c>discard stay</c> is sent before <c>enter running</c>.</param>
	[Theory]
	[InlineData("--{ candidate private private-admin }--[  ]--", false)]
	[InlineData("--{ + candidate private private-admin }--[  ]--", false)]
	[InlineData("--{ * candidate private private-admin }--[  ]--", true)]
	[InlineData("--{ +* candidate private private-admin }--[  ]--", true)]
	public async Task ExitConfigModeAsync_WithTheContextLine_DiscardsOnlyForTheUncommittedFlag(string context, bool discards)
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		transport.On("\n", "\r\n\r\n" + context + "\r\nA:admin@n1# ");
		transport.On("discard stay\n", "discard stay\r\nAll changes have been discarded. Starting new transaction.\r\n\r\n--{ + candidate private private-admin }--[  ]--\r\nA:admin@n1# ");
		transport.On("enter running\n", "enter running\r\n\r\n--{ running }--[  ]--\r\nA:admin@n1# ");
		int writesAfterOpen = transport.Writes.Count;

		// Act
		await session.ExitConfigModeAsync(Ct);

		// Assert
		string[] expectedWrites = discards ? ["\n", "discard stay\n", "enter running\n"] : ["\n", "enter running\n"];
		Assert.Equal(expectedWrites, transport.Writes.Skip(writesAfterOpen));
	}

	/// <summary>
	/// Verifies that leaving configuration mode with uncommitted lines discards them first: the device keeps a private candidate across sessions, and
	/// <c>exit</c> with changes does nothing.
	/// </summary>
	[Fact]
	public async Task ExitConfigModeAsync_WithUncommittedChanges_SendsDiscardStayThenEnterRunning()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		await session.SendConfigAsync([LINE_ONE], new ConfigOptions { ExitConfigMode = false }, Ct);
		int writesBeforeExit = transport.Writes.Count;

		// Act
		string output = await session.ExitConfigModeAsync(Ct);

		// Assert
		Assert.Equal(["\n", "discard stay\n", "enter running\n"], transport.Writes.Skip(writesBeforeExit));
		Assert.Contains("All changes have been discarded.", output, StringComparison.Ordinal);
		Assert.Empty(device.Candidate);
		Assert.Empty(device.Running);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that leaving configuration mode without changes (nothing was staged, or it was committed) does not send <c>discard stay</c>.
	/// </summary>
	[Fact]
	public async Task ExitConfigModeAsync_AfterACommit_DoesNotDiscard()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		await session.SendConfigAsync([LINE_ONE], new ConfigOptions { ExitConfigMode = false, CommitAfter = true }, Ct);

		// Act
		await session.ExitConfigModeAsync(Ct);

		// Assert
		Assert.DoesNotContain("discard stay\n", transport.Writes);
		Assert.Equal(0, device.DiscardCount);
		Assert.Equal([LINE_ONE], device.Running);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that leaving configuration mode outside it does not touch anything but the Enter key of the mode check.
	/// </summary>
	[Fact]
	public async Task ExitConfigModeAsync_FromRunningMode_OnlyChecksTheMode()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		string output = await session.ExitConfigModeAsync(Ct);

		// Assert
		Assert.Equal(string.Empty, output);
		Assert.Equal(["\n"], transport.Writes.Skip(writesAfterOpen));
	}

	/// <summary>
	/// Verifies that a discard the device does not carry out (the <c>*</c> flag stays) is an error, not a silent exit that would leave lines in the candidate.
	/// </summary>
	[Fact]
	public async Task ExitConfigModeAsync_WhenTheDiscardDoesNotClearTheFlag_ThrowsDeviceModeException()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		await session.SendConfigAsync([LINE_ONE], new ConfigOptions { ExitConfigMode = false }, Ct);
		transport.On("discard stay\n", "discard stay\r\nError: nothing was discarded\r\n\r\n--{ * candidate private private-admin }--[  ]--\r\nA:admin@n1# ");

		// Act
		DeviceModeException exception = await Assert.ThrowsAsync<DeviceModeException>(() => session.ExitConfigModeAsync(Ct));

		// Assert
		Assert.Equal(DeviceModeKind.Config, exception.Kind);
		Assert.DoesNotContain("enter running\n", transport.Writes);
	}

	/// <summary>
	/// Verifies that entering a candidate that holds lines of an earlier visit discards them before any line is written, so a push with commit
	/// commits only its own lines.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_IntoAStaleCandidate_DiscardsTheStaleLinesBeforeTheFirstLine()
	{
		// Arrange
		NokiaSrlScript device = new();
		device.SeedCandidate(STALE_LINE);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);

		// Act
		ConfigResult result = await session.SendConfigAsync([LINE_TWO], new ConfigOptions { CommitAfter = true }, Ct);

		// Assert
		List<string> writes = [.. transport.Writes];
		List<string> unnamed = [.. NokiaSrlScript.WithoutCandidateNames(writes)];
		Assert.True(writes.IndexOf("discard stay\n") > unnamed.IndexOf("enter candidate private\n"));
		Assert.True(writes.IndexOf("discard stay\n") < writes.IndexOf(LINE_TWO + "\n"));
		Assert.Equal([LINE_TWO], device.Running);
		Assert.DoesNotContain(STALE_LINE, device.Running);
		Assert.Empty(device.Candidate);
		Assert.Equal(1, device.DiscardCount);
		Assert.True(result.Committed);
		Assert.Contains("is not empty", result.Output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a stale candidate that cannot be discarded stops the push before any line is written, instead of committing someone else's lines with it.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheStaleCandidateCannotBeDiscarded_ThrowsBeforeWritingALine()
	{
		// Arrange
		NokiaSrlScript device = new();
		device.SeedCandidate(STALE_LINE);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		transport.On("discard stay\n", "discard stay\r\nError: nothing was discarded\r\n\r\n--{ +* candidate private private-admin }--[  ]--\r\nA:admin@n1# ");

		// Act
		DeviceModeException exception = await Assert.ThrowsAsync<DeviceModeException>(() => session.SendConfigAsync([LINE_TWO], new ConfigOptions { CommitAfter = true }, Ct));

		// Assert
		Assert.Equal(DeviceModeKind.Config, exception.Kind);
		Assert.DoesNotContain(LINE_TWO + "\n", transport.Writes);
		Assert.Empty(device.Running);
		Assert.Empty(device.Commits);
	}

	/// <summary>
	/// Verifies that lines staged in the session are not discarded by the commit that follows in the same session: entering the candidate discards only on the way in from running mode.
	/// </summary>
	[Fact]
	public async Task CommitAsync_AfterStagingInTheSameSession_CommitsTheStagedLinesWithoutDiscarding()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		await session.SendConfigAsync([LINE_ONE, LINE_TWO], new ConfigOptions { ExitConfigMode = false }, Ct);

		// Act
		string output = await session.CommitAsync(null, Ct);

		// Assert
		Assert.DoesNotContain("discard stay\n", transport.Writes);
		Assert.Equal([LINE_ONE, LINE_TWO], device.Running);
		Assert.Equal(["commit stay"], device.Commits);
		Assert.Empty(device.Candidate);
		Assert.Contains("All changes have been committed.", output, StringComparison.Ordinal);
		Assert.True(device.InConfig);
	}

	/// <summary>
	/// Verifies that a commit-only call in a new session commits nothing when another client left lines behind (the premise of
	/// <see cref="DeviceDriver.DiscardsUncommittedOnExit"/>), leaves those lines where they are, and that the device's <c>Nothing to commit.</c> is a success.
	/// </summary>
	[Fact]
	public async Task CommitAsync_InANewSessionAfterAnEarlierOneLeftLines_CommitsNothing()
	{
		// Arrange
		NokiaSrlScript device = new();
		device.LeaveCandidate("private-admin", STALE_LINE);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);

		// Act
		string output = await session.CommitAsync(null, Ct);

		// Assert
		Assert.Contains("Nothing to commit.", output, StringComparison.Ordinal);
		Assert.Empty(device.Running);
		Assert.Equal([STALE_LINE], device.LinesOf("private-admin"));
		Assert.Equal(["commit stay"], device.Commits);
	}

	/// <summary>
	/// Verifies that a session that ends in the candidate with uncommitted lines does not leave them for the next session.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_AfterStagingWithoutCommit_LeavesNothingForTheNextSession()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport first = device.Attach(_time);
		DeviceSession firstSession = await TestSessions.OpenAsync("nokia_srl", first, _time);
		await firstSession.SendConfigAsync([STALE_LINE], new ConfigOptions { ExitConfigMode = false }, Ct);

		// Act
		await firstSession.DisposeAsync();
		ScriptedDeviceTransport second = device.Attach(_time);
		await using DeviceSession secondSession = await TestSessions.OpenAsync("nokia_srl", second, _time);
		string entered = await secondSession.EnterConfigModeAsync(null, Ct);

		// Assert
		Assert.DoesNotContain("is not empty", entered, StringComparison.Ordinal);
		Assert.Empty(device.Candidate);
		Assert.Empty(device.Running);
		Assert.DoesNotContain("discard stay\n", second.Writes);
	}

	#endregion
}
