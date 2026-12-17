// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

public sealed partial class CandidateDiscardTests
{
	#region Junos: the discard

	/// <summary>
	/// Verifies the whole flow on Junos: the candidate is read before the first line, a rejected line discards it, and the exception says that the device holds none of
	/// the lines. The steps come in that order, the shell state stays known, and nothing is committed.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_OnJunosWithDiscardAndARejectedLine_DiscardsTheCandidateAndRetainsNothing()
	{
		// Arrange
		JunosScript device = new();
		device.RejectedConfig.Add("set bogus statement");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(_junosLines, JunosOptions(), Ct));

		// Assert
		Assert.Equal("set bogus statement", exception.Command);
		Assert.Equal(1, exception.LineIndex);
		Assert.Equal(0, exception.RetainedLineCount);
		Assert.Contains("discarded", exception.Message, StringComparison.Ordinal);
		Assert.Equal(NetTillerFailureKind.ConfigRejected, exception.FailureKind);
		Assert.DoesNotContain("bogus", exception.Message, StringComparison.Ordinal);
		Assert.Equal(2, session.ConfigLinesSent);
		Assert.Empty(device.Candidate);
		Assert.Empty(device.Pending);
		Assert.Empty(device.Running);
		Assert.Empty(device.Commits);
		Assert.Equal(["rollback 0"], device.Rollbacks);
		Assert.Equal(2, device.CompareCount);
		Assert.False(device.InConfig);
		Assert.DoesNotContain("set never sent\n", transport.Writes);
		Assert.DoesNotContain("commit\n", transport.Writes);

		int probe = IndexOfWrite(transport, "show | compare\n");
		int firstLine = IndexOfWrite(transport, "set system ntp server 10.0.0.1\n");
		int rollback = IndexOfWrite(transport, "rollback 0\n");
		int exit = IndexOfWrite(transport, "exit configuration-mode\n");
		Assert.InRange(probe, 0, firstLine - 1);
		Assert.InRange(rollback, firstLine + 1, exit - 1);

		// The rejection was raised after the device answered everything, so the shell state stays known.
		session.NoteOperationFailure(exception);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that the discard works on the other read path of the engine too: with command echo verification off the replies are read by quiet period, and a rejected
	/// line is still followed by the discard before the session leaves configuration mode.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_OnJunosWithoutEchoVerification_DiscardsTheCandidateAfterARejectedLine()
	{
		// Arrange
		JunosScript device = new();
		device.RejectedConfig.Add("set bogus statement");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(_junosLines, JunosOptions() with { VerifyCommandEcho = false }, Ct));

		// Assert
		Assert.Equal(1, exception.LineIndex);
		Assert.Equal(0, exception.RetainedLineCount);
		Assert.Empty(device.Candidate);
		Assert.Equal(["rollback 0"], device.Rollbacks);
		Assert.False(device.InConfig);
		Assert.DoesNotContain("set never sent\n", transport.Writes);
		Assert.DoesNotContain("commit\n", transport.Writes);
	}

	/// <summary>
	/// Verifies that the option is off by default and then changes nothing: the accepted lines stay pending in the shared candidate, the exception counts them as retained,
	/// and no probe or discard command is sent.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_OnJunosWithoutTheOption_KeepsTheAcceptedLinesPendingAndCountsThemAsRetained()
	{
		// Arrange
		JunosScript device = new();
		device.RejectedConfig.Add("set bogus statement");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(_junosLines, new ConfigOptions { ErrorPattern = JUNOS_ERROR_PATTERN }, Ct));

		// Assert
		Assert.False(new ConfigOptions().DiscardCandidateOnError);
		Assert.Equal(1, exception.LineIndex);
		Assert.Equal(1, exception.RetainedLineCount);
		Assert.Equal(["set system ntp server 10.0.0.1"], device.Pending);
		Assert.Empty(device.Rollbacks);
		Assert.Equal(0, device.CompareCount);
		Assert.DoesNotContain("show | compare\n", transport.Writes);
		Assert.DoesNotContain("rollback 0\n", transport.Writes);
	}

	/// <summary>
	/// Verifies that a candidate that already holds another administrator's lines refuses the send before anything is written, leaves those lines pending, and never quotes them.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_OnJunosWithADirtyCandidate_RefusesBeforeTheFirstLineAndDiscardsNothing()
	{
		// Arrange
		JunosScript device = new();
		device.SeedPending(OTHER_ADMIN_LINE);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);

		// Act
		DeviceUnsupportedException exception = await Assert.ThrowsAsync<DeviceUnsupportedException>(
			() => session.SendConfigAsync(_junosLines, JunosOptions(), Ct));

		// Assert
		Assert.Contains("already holds uncommitted changes", exception.Message, StringComparison.Ordinal);
		Assert.Equal(NetTillerFailureKind.Unsupported, exception.FailureKind);
		Assert.DoesNotContain("9.9.9.9", exception.Message, StringComparison.Ordinal);
		Assert.Equal(0, session.ConfigLinesSent);
		Assert.Equal([OTHER_ADMIN_LINE], device.Pending);
		Assert.Empty(device.Candidate);
		Assert.Empty(device.Running);
		Assert.Empty(device.Commits);
		Assert.Empty(device.Rollbacks);
		Assert.DoesNotContain("set system ntp server 10.0.0.1\n", transport.Writes);
		Assert.DoesNotContain("rollback 0\n", transport.Writes);
		Assert.False(device.InConfig);
		session.NoteOperationFailure(exception);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that the probe fails closed: a device that rejects the diff command is not taken for a clean candidate, so nothing is sent and nothing is discarded.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_OnJunosWhenTheDiffCommandIsRejected_RefusesTheSend()
	{
		// Arrange
		JunosScript device = new() { RejectCompare = true };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);

		// Act
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendConfigAsync(_junosLines, JunosOptions(), Ct));

		// Assert
		Assert.Equal(0, session.ConfigLinesSent);
		Assert.DoesNotContain("set system ntp server 10.0.0.1\n", transport.Writes);
		Assert.Empty(device.Rollbacks);
		Assert.Empty(device.Candidate);
	}

	/// <summary>
	/// Verifies that a discard the device rejects is not reported as one: the exception keeps counting the accepted lines as retained, says so, and the lines stay pending.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_OnJunosWhenTheDiscardIsRejected_ReportsItAsUnconfirmed()
	{
		// Arrange
		JunosScript device = new() { RejectRollback = true };
		device.RejectedConfig.Add("set bogus statement");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(_junosLines, JunosOptions(), Ct));

		// Assert
		Assert.Equal(1, exception.LineIndex);
		Assert.Equal(1, exception.RetainedLineCount);
		Assert.Contains("could not be confirmed", exception.Message, StringComparison.Ordinal);
		Assert.Equal(NetTillerFailureKind.ConfigRejected, exception.FailureKind);
		Assert.Equal(["rollback 0"], device.Rollbacks);
		Assert.Equal(["set system ntp server 10.0.0.1"], device.Pending);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that a discard that gets no answer leaves the outcome open: the count is not known, the session does not type anything more into the shell, and the shell
	/// state is unknown.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_OnJunosWhenTheDiscardGetsNoAnswer_LeavesTheRetainedCountUnknown()
	{
		// Arrange
		JunosScript device = new();
		device.RejectedConfig.Add("set bogus statement");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		transport.On("rollback 0\n", string.Empty);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(_junosLines, JunosOptions(), Ct));
		session.NoteOperationFailure(exception);

		// Assert
		Assert.Equal(1, exception.LineIndex);
		Assert.Null(exception.RetainedLineCount);
		Assert.Contains("failed", exception.Message, StringComparison.Ordinal);
		Assert.Equal(NetTillerFailureKind.ConfigRejected, exception.FailureKind);
		Assert.False(session.IsShellStateKnown);
		Assert.True(device.InConfig);
		Assert.DoesNotContain("exit configuration-mode\n", transport.Writes.Skip(IndexOfWrite(transport, "rollback 0\n")));
	}

	/// <summary>
	/// Verifies that a failure that is not a rejected line never discards: a line whose reply never arrives ends the send with a read timeout and the accepted lines
	/// stay in the candidate.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_OnJunosWhenALineGetsNoAnswer_DoesNotDiscard()
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		transport.On("set stuck\n", string.Empty);

		// Act
		await Assert.ThrowsAsync<DeviceReadTimeoutException>(
			() => session.SendConfigAsync(["set system ntp server 10.0.0.1", "set stuck"], JunosOptions(), Ct));

		// Assert
		Assert.Empty(device.Rollbacks);
		Assert.Equal(["set system ntp server 10.0.0.1"], device.Candidate);
		Assert.DoesNotContain("rollback 0\n", transport.Writes);
	}

	/// <summary>
	/// Verifies that a connection that closes between two lines never discards: the failure is not a rejected line, and no discard command is attempted.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_OnJunosWhenTheConnectionCloses_DoesNotDiscard()
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		transport.OnRegex("^set second", _ =>
		{
			transport.Close();
			return [];
		});

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.SendConfigAsync(["set first", "set second"], JunosOptions(), Ct));

		// Assert
		Assert.NotNull(failure);
		Assert.IsNotType<DeviceConfigException>(failure);
		Assert.Empty(device.Rollbacks);
		Assert.DoesNotContain("rollback 0\n", transport.Writes);
	}

	/// <summary>
	/// Verifies that a refused commit discards the candidate that was proven clean, when the lines still read as pending: it is a <see cref="DeviceConfigException"/> without a line index
	/// and says that the device holds none of the lines.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_OnJunosWhenTheCommitIsRefused_DiscardsTheCandidate()
	{
		// Arrange
		JunosScript device = new() { FailCommits = true };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["set system ntp server 10.0.0.1"], JunosOptions(), Ct));

		// Assert
		Assert.Null(exception.LineIndex);
		Assert.Equal(0, exception.RetainedLineCount);
		Assert.Equal(DeviceStateImpact.None, exception.DeviceStateImpact);
		Assert.Equal(["rollback 0"], device.Rollbacks);
		Assert.False(device.InConfig);
		Assert.Empty(device.Pending);
		Assert.Empty(device.Candidate);
	}

	/// <summary>
	/// Verifies that a send that succeeds is not touched by the option beyond the probe: the lines are committed and nothing is discarded.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_OnJunosWithDiscardAndNoError_CommitsAndDiscardsNothing()
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);

		// Act
		ConfigResult result = await session.SendConfigAsync(["set system ntp server 10.0.0.1"], JunosOptions(), Ct);

		// Assert
		Assert.True(result.Committed);
		Assert.Equal(["set system ntp server 10.0.0.1"], device.Running);
		Assert.Empty(device.Rollbacks);
		Assert.Equal(1, device.CompareCount);
		Assert.DoesNotContain("show | compare", result.Output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the reply of the probe never becomes part of the output of the send: on a shared candidate it is another administrator's configuration.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_OnJunosWithADirtyCandidateAndBothOptionsOff_NeverProbesTheCandidate()
	{
		// Arrange
		JunosScript device = new();
		device.SeedPending(OTHER_ADMIN_LINE);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);

		// Act
		ConfigResult result = await session.SendConfigAsync(["set system ntp server 10.0.0.1"], new ConfigOptions { CommitAfter = true, AutomaticRollback = false }, Ct);

		// Assert
		Assert.Equal(0, device.CompareCount);
		Assert.DoesNotContain("9.9.9.9", result.Output, StringComparison.Ordinal);
		Assert.Equal([OTHER_ADMIN_LINE, "set system ntp server 10.0.0.1"], device.Running);
	}

	#endregion
}
