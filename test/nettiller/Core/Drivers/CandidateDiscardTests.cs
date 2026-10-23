// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of <see cref="ConfigOptions.DiscardCandidateOnError"/> on the two platforms with a shared candidate configuration (Junos, PAN-OS): the clean probe before the
/// first line, the discard after a rejected line, and what the option deliberately does not cover.
/// </summary>
/// <remarks>
/// The commands that read and discard the candidate are unverified against real devices; these are transcripts of the scripted simulators, which follow the driver's
/// assumption. Whatever the assumption, the tests pin the fail-closed behaviour: a candidate that is not known to be clean is never discarded, and a discard that is not
/// confirmed is never reported as one.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CandidateDiscardTests
{
	private const string JUNOS_ERROR_PATTERN = "syntax error";

	private const string PANOS_ERROR_PATTERN = "Invalid syntax";

	private const string OTHER_ADMIN_LINE = "set system ntp server 9.9.9.9";

	private static readonly string[] _junosLines = ["set system ntp server 10.0.0.1", "set bogus statement", "set never sent"];

	private static readonly string[] _panosLines = ["set deviceconfig system hostname fw1", "set bogus statement", "set never sent"];

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	private static ConfigOptions JunosOptions() => new() { CommitAfter = true, DiscardCandidateOnError = true, ErrorPattern = JUNOS_ERROR_PATTERN };

	private static ConfigOptions PanosOptions() => new() { CommitAfter = true, DiscardCandidateOnError = true, ErrorPattern = PANOS_ERROR_PATTERN };

	private static int IndexOfWrite(ScriptedDeviceTransport transport, string write, int from = 0)
	{
		for (int index = from; index < transport.Writes.Count; index++)
		{
			if (transport.Writes[index] == write)
			{
				return index;
			}
		}

		return -1;
	}

	/// <summary>
	/// Verifies which lines count as commit lines: the first word decides, ignoring case and surrounding white space, and an abbreviation of at least three characters counts too.
	/// </summary>
	/// <param name="line">The line.</param>
	/// <param name="expected">Whether it is a commit line.</param>
	[Theory]
	[InlineData("commit", true)]
	[InlineData("Commit", true)]
	[InlineData("  commit  ", true)]
	[InlineData("commit and-quit", true)]
	[InlineData("commit\tforce", true)]
	[InlineData("comm", true)]
	[InlineData("com", true)]
	[InlineData("co", false)]
	[InlineData("c", false)]
	[InlineData("commits", false)]
	[InlineData("commit-check", false)]
	[InlineData("set system commit synchronize", false)]
	[InlineData("delete commit", false)]
	[InlineData("", false)]
	[InlineData("   ", false)]
	public void IsCommitLine_ByLine_DecidesOnTheFirstWord(string line, bool expected) => Assert.Equal(expected, DeviceDriver.IsCommitLine(line));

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

	#region PAN-OS: the discard

	/// <summary>
	/// Verifies the whole flow on PAN-OS: the candidate is read before the first line, a rejected line reverts it, and the exception says that the device holds none of the lines.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_OnPanosWithDiscardAndARejectedLine_RevertsTheCandidateAndRetainsNothing()
	{
		// Arrange
		PanosScript device = new();
		device.RejectedConfig.Add("set bogus statement");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(_panosLines, PanosOptions(), Ct));

		// Assert
		Assert.Equal("set bogus statement", exception.Command);
		Assert.Equal(1, exception.LineIndex);
		Assert.Equal(0, exception.RetainedLineCount);
		Assert.Contains("discarded", exception.Message, StringComparison.Ordinal);
		Assert.Equal(NetTillerFailureKind.ConfigRejected, exception.FailureKind);
		Assert.DoesNotContain("bogus", exception.Message, StringComparison.Ordinal);
		Assert.Empty(device.Candidate);
		Assert.Empty(device.Running);
		Assert.Empty(device.Commits);
		Assert.Equal(["revert config"], device.Reverts);
		Assert.Equal(2, device.DiffCount);
		Assert.False(device.InConfig);
		Assert.DoesNotContain("set never sent\n", transport.Writes);

		int probe = IndexOfWrite(transport, "run show config diff\n");
		int firstLine = IndexOfWrite(transport, "set deviceconfig system hostname fw1\n");
		int revert = IndexOfWrite(transport, "revert config\n");
		int exit = IndexOfWrite(transport, "exit\n", revert);
		Assert.InRange(probe, 0, firstLine - 1);
		Assert.InRange(revert, firstLine + 1, exit - 1);
		session.NoteOperationFailure(exception);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that without the option a rejected line leaves the accepted lines in the shared candidate and the exception counts them as retained (the existing behaviour).
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_OnPanosWithoutTheOption_KeepsTheAcceptedLinesInTheCandidate()
	{
		// Arrange
		PanosScript device = new();
		device.RejectedConfig.Add("set bogus statement");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(_panosLines, new ConfigOptions { ErrorPattern = PANOS_ERROR_PATTERN }, Ct));

		// Assert
		Assert.Equal(1, exception.LineIndex);
		Assert.Equal(1, exception.RetainedLineCount);
		Assert.Equal(["set deviceconfig system hostname fw1"], device.Candidate);
		Assert.Empty(device.Reverts);
		Assert.Equal(0, device.DiffCount);
	}

	/// <summary>
	/// Verifies that a candidate that already holds another administrator's lines refuses the send before anything is written, and that the lines are still there.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_OnPanosWithADirtyCandidate_RefusesBeforeTheFirstLineAndRevertsNothing()
	{
		// Arrange
		PanosScript device = new();
		device.SeedCandidate(OTHER_ADMIN_LINE);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);

		// Act
		DeviceUnsupportedException exception = await Assert.ThrowsAsync<DeviceUnsupportedException>(
			() => session.SendConfigAsync(_panosLines, PanosOptions(), Ct));

		// Assert
		Assert.Contains("already holds uncommitted changes", exception.Message, StringComparison.Ordinal);
		Assert.Equal(NetTillerFailureKind.Unsupported, exception.FailureKind);
		Assert.DoesNotContain("9.9.9.9", exception.Message, StringComparison.Ordinal);
		Assert.Equal(0, session.ConfigLinesSent);
		Assert.Equal([OTHER_ADMIN_LINE], device.Candidate);
		Assert.Empty(device.Reverts);
		Assert.Empty(device.Commits);
		Assert.DoesNotContain("set deviceconfig system hostname fw1\n", transport.Writes);
		Assert.DoesNotContain("revert config\n", transport.Writes);
		Assert.False(device.InConfig);
		session.NoteOperationFailure(exception);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that the probe fails closed on PAN-OS as well: a rejected diff command refuses the send.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_OnPanosWhenTheDiffCommandIsRejected_RefusesTheSend()
	{
		// Arrange
		PanosScript device = new() { RejectDiff = true };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);

		// Act
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendConfigAsync(_panosLines, PanosOptions(), Ct));

		// Assert
		Assert.Equal(0, session.ConfigLinesSent);
		Assert.DoesNotContain("set deviceconfig system hostname fw1\n", transport.Writes);
		Assert.Empty(device.Reverts);
	}

	/// <summary>
	/// Verifies that a revert the device rejects is reported as unconfirmed, and the candidate keeps the accepted lines.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_OnPanosWhenTheRevertIsRejected_ReportsItAsUnconfirmed()
	{
		// Arrange
		PanosScript device = new() { RejectRevert = true };
		device.RejectedConfig.Add("set bogus statement");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(_panosLines, PanosOptions(), Ct));

		// Assert
		Assert.Equal(1, exception.RetainedLineCount);
		Assert.Contains("could not be confirmed", exception.Message, StringComparison.Ordinal);
		Assert.Equal(NetTillerFailureKind.ConfigRejected, exception.FailureKind);
		Assert.Equal(["revert config"], device.Reverts);
		Assert.Equal(["set deviceconfig system hostname fw1"], device.Candidate);
	}

	/// <summary>
	/// Verifies that a PAN-OS commit that is refused reverts the candidate that was proven clean, and that the exception has no line index and counts no line as retained.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_OnPanosWhenTheCommitFails_RevertsTheCandidate()
	{
		// Arrange
		PanosScript device = new() { FailCommits = true };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["set deviceconfig system hostname fw1"], PanosOptions(), Ct));

		// Assert
		Assert.Null(exception.LineIndex);
		Assert.Equal(0, exception.RetainedLineCount);
		Assert.Equal(["revert config"], device.Reverts);
		Assert.Empty(device.Candidate);
		Assert.False(device.InConfig);
	}

	#endregion

	#region The hooks

	/// <summary>
	/// Verifies that only Junos and PAN-OS can discard a candidate.
	/// </summary>
	/// <param name="deviceType">A device type.</param>
	/// <param name="expected">Whether the driver supports discarding its candidate.</param>
	[Theory]
	[InlineData("juniper_junos", true)]
	[InlineData("paloalto_panos", true)]
	[InlineData("cisco_ios", false)]
	[InlineData("cisco_xr", false)]
	[InlineData("vyos", false)]
	[InlineData("huawei_vrpv8", false)]
	[InlineData("nokia_srl", false)]
	[InlineData("fortinet", false)]
	[InlineData("frr", false)]
	[InlineData("linux", false)]
	[InlineData("generic", false)]
	public void SupportsCandidateDiscard_ByDriver_IsTrueOnlyOnTheSharedCandidatePlatforms(string deviceType, bool expected)
	{
		// Act
		DeviceDriver driver = AllDrivers.Registry.Resolve(deviceType);

		// Assert
		Assert.Equal(expected, driver.SupportsCandidateDiscard);
		Assert.Equal(expected, driver.Platform.Commit.CandidateDiffCommand is not null);
	}

	/// <summary>
	/// Verifies that the default hooks refuse: a driver without a discard cannot be asked to read or discard a candidate.
	/// </summary>
	[Fact]
	public async Task DiscardCandidateAsync_OnADriverWithoutSupport_ThrowsUnsupported()
	{
		// Arrange
		CiscoIosScript device = new("router");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		DeviceUnsupportedException discard = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.RunDriverAsync((context, token) => session.Driver.DiscardAsync(context, token), Ct));
		DeviceUnsupportedException probe = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.RunDriverAsync((context, token) => session.Driver.IsCandidateCleanAsync(context, token), Ct));

		// Assert
		Assert.Contains("cisco_ios", discard.Message, StringComparison.Ordinal);
		Assert.Contains("cisco_ios", probe.Message, StringComparison.Ordinal);
		Assert.Equal(NetTillerFailureKind.Unsupported, discard.FailureKind);
		Assert.Equal(NetTillerFailureKind.Unsupported, probe.FailureKind);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
	}

	/// <summary>
	/// Verifies that the probe reads an empty difference as clean and any text as changed, on both platforms.
	/// </summary>
	/// <param name="deviceType">The platform.</param>
	/// <param name="seeded">Whether another administrator's line is pending in the candidate.</param>
	/// <param name="expected">Whether the candidate reads as clean.</param>
	[Theory]
	[InlineData("juniper_junos", false, true)]
	[InlineData("juniper_junos", true, false)]
	[InlineData("paloalto_panos", false, true)]
	[InlineData("paloalto_panos", true, false)]
	public async Task IsCandidateCleanAsync_ReadsAnEmptyDifferenceAsCleanAndTextAsChanged(string deviceType, bool seeded, bool expected)
	{
		// Arrange
		JunosScript junos = new();
		PanosScript panos = new();
		if (seeded)
		{
			junos.SeedPending(OTHER_ADMIN_LINE);
			panos.SeedCandidate(OTHER_ADMIN_LINE);
		}

		ScriptedDeviceTransport transport = deviceType == "juniper_junos" ? junos.Attach(_time) : panos.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(deviceType, transport, _time);

		// Act
		bool clean = await session.RunDriverAsync(session.Driver.IsCandidateCleanAsync, Ct);

		// Assert
		Assert.Equal(expected, clean);
	}

	#endregion

	#region Commit lines among the lines of the send

	private static readonly string[] _commitLineMarkers = ["COMMIT-COMMENT-MARKER-77"];

	private ScriptedDeviceTransport AttachDevice(string deviceType) => deviceType == "juniper_junos" ? new JunosScript().Attach(_time) : new PanosScript().Attach(_time);

	/// <summary>
	/// Verifies that a send that asks to discard the candidate is refused before anything is written when one of its lines is a commit command: the discard after a later
	/// rejected line would read as clean because the commit made the earlier lines live, and the exception would then say that the device holds none of them. The refusal
	/// names the number of the line, never quotes it, and leaves the shell state known because nothing was written.
	/// </summary>
	/// <param name="deviceType">The platform.</param>
	/// <param name="commitLine">The commit line.</param>
	[Theory]
	[InlineData("juniper_junos", "commit")]
	[InlineData("juniper_junos", "COMMIT")]
	[InlineData("juniper_junos", "  commit and-quit ")]
	[InlineData("juniper_junos", "commit confirmed 5")]
	[InlineData("juniper_junos", "commit\tcomment \"COMMIT-COMMENT-MARKER-77\"")]
	[InlineData("juniper_junos", "comm")]
	[InlineData("paloalto_panos", "commit")]
	[InlineData("paloalto_panos", "commit force")]
	public async Task SendConfigAsync_WithDiscardAndACommitLine_IsRefusedBeforeAnythingIsWritten(string deviceType, string commitLine)
	{
		// Arrange
		ScriptedDeviceTransport transport = AttachDevice(deviceType);
		await using DeviceSession session = await TestSessions.OpenAsync(deviceType, transport, _time);
		ConfigOptions options = deviceType == "juniper_junos" ? JunosOptions() : PanosOptions();
		string[] lines = ["set system ntp server 10.0.0.1", commitLine, "set system ntp server 10.0.0.2"];
		int writesAfterOpen = transport.Writes.Count;

		// Act
		DeviceUnsupportedException exception = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendConfigAsync(lines, options, Ct));

		// Assert
		Assert.Contains("line number 2", exception.Message, StringComparison.Ordinal);
		Assert.Equal(NetTillerFailureKind.Unsupported, exception.FailureKind);
		Assert.DoesNotContain(_commitLineMarkers[0], exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("10.0.0", exception.Message, StringComparison.Ordinal);
		Assert.Equal(0, session.ConfigLinesSent);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
		session.NoteOperationFailure(exception);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that the refusal is also raised where the one-shot client checks a change before it connects: nothing about the device is needed to know that the lines contradict the option.
	/// </summary>
	[Fact]
	public void ThrowIfConfigWouldNotPersist_WithDiscardAndACommitLine_Refuses()
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve("juniper_junos");

		// Act
		DeviceUnsupportedException exception = Assert.Throws<DeviceUnsupportedException>(
			() => driver.ThrowIfConfigWouldNotPersist("juniper_junos", ["set system ntp server 10.0.0.1", "commit"], JunosOptions()));

		// Assert
		Assert.Contains("line number 2", exception.Message, StringComparison.Ordinal);
		Assert.Equal(NetTillerFailureKind.Unsupported, exception.FailureKind);
	}

	/// <summary>
	/// Verifies that a statement that merely contains the word (<c>set system commit synchronize</c>) is not a commit line, and that a commit line is allowed when the option is off (the
	/// caller then takes what the count says: every leading line is retained).
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithAStatementThatContainsTheWordCommit_IsNotRefused()
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);

		// Act
		ConfigResult result = await session.SendConfigAsync(["set system commit synchronize"], JunosOptions(), Ct);

		// Assert
		Assert.True(result.Committed);
		Assert.Equal(["set system commit synchronize"], device.Running);
	}

	/// <summary>
	/// Verifies that without the option a commit line is not refused: the refusal exists only because the discard would misreport it.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithACommitLineAndWithoutTheOption_IsNotRefused()
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);

		// Act
		ConfigResult result = await session.SendConfigAsync(["set system ntp server 10.0.0.1", "commit"], new ConfigOptions { ErrorPattern = JUNOS_ERROR_PATTERN }, Ct);

		// Assert
		Assert.False(result.Committed);
		Assert.Equal(["commit"], device.Commits);
		Assert.Equal(["set system ntp server 10.0.0.1"], device.Running);
	}

	#endregion

	#region Connection-wide echo verification off

	private const string STALE_PROMPT = "netops@junos1# ";

	private const string DIRTY_DIFF_REPLY = "show | compare\r\n[edit]\r\n+  set system ntp server 9.9.9.9\r\n\r\n[edit]\r\nnetops@junos1# ";

	private const string CLEAN_DIFF_REPLY = "show | compare\r\n\r\n[edit]\r\nnetops@junos1# ";

	/// <summary>Registers a reply to the probe that starts with a prompt left over from an earlier command, and delivers the real reply a little later.</summary>
	private static void ScriptStaleProbe(ScriptedDeviceTransport transport, string realReply) =>
		transport.On("show | compare\n", [new ScriptChunk(STALE_PROMPT), new ScriptChunk(realReply, TimeSpan.FromMilliseconds(50))]);

	private async Task<DeviceSession> OpenWithoutEchoVerificationAsync(ScriptedDeviceTransport transport) =>
		await TestSessions.OpenAsync(transport, TestSessions.Options("juniper_junos", _time, verifyCommandEchoOverride: false));

	/// <summary>
	/// Verifies that the probe cannot be fooled by a stale prompt when the connection-wide echo verification is off: the engine would end the read at the prompt that was left over,
	/// find nothing after it and take the candidate for clean, although the real reply, which arrives later, lists another administrator's lines.
	/// </summary>
	[Fact]
	public async Task IsCandidateCleanAsync_WithEchoVerificationOffAndAStalePrompt_ReadsTheRealReply()
	{
		// Arrange
		ScriptedDeviceTransport transport = new JunosScript().Attach(_time);
		ScriptStaleProbe(transport, DIRTY_DIFF_REPLY);
		await using DeviceSession session = await OpenWithoutEchoVerificationAsync(transport);

		// Act
		bool clean = await session.RunDriverAsync(session.Driver.IsCandidateCleanAsync, Ct);

		// Assert
		Assert.False(clean);
		Assert.Equal(string.Empty, await session.ReadAsync(Ct));
	}

	/// <summary>
	/// Verifies that a candidate that really is clean still reads as clean behind a stale prompt, and that the whole reply is consumed: nothing is left for the next command to read.
	/// </summary>
	[Fact]
	public async Task IsCandidateCleanAsync_WithEchoVerificationOffAStalePromptAndACleanCandidate_ReadsItAsCleanAndLeavesNothingBehind()
	{
		// Arrange
		ScriptedDeviceTransport transport = new JunosScript().Attach(_time);
		ScriptStaleProbe(transport, CLEAN_DIFF_REPLY);
		await using DeviceSession session = await OpenWithoutEchoVerificationAsync(transport);

		// Act
		bool clean = await session.RunDriverAsync(session.Driver.IsCandidateCleanAsync, Ct);

		// Assert
		Assert.True(clean);
		Assert.Equal(string.Empty, await session.ReadAsync(Ct));
	}

	/// <summary>
	/// Verifies that a device that never echoes the probe does not read as clean either: the probe fails, and a caller treats a failed probe as a candidate that is not known to be clean.
	/// </summary>
	[Fact]
	public async Task IsCandidateCleanAsync_WithEchoVerificationOffAndNoEcho_Fails()
	{
		// Arrange
		ScriptedDeviceTransport transport = new JunosScript().Attach(_time);
		transport.On("show | compare\n", STALE_PROMPT);
		await using DeviceSession session = await OpenWithoutEchoVerificationAsync(transport);

		// Act and assert
		await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => session.RunDriverAsync((context, token) => session.Driver.IsCandidateCleanAsync(context, token), Ct));
	}

	/// <summary>
	/// Verifies that the discard is not confirmed by a probe that a stale prompt cut short: the device rejects the discard command and the candidate still holds the lines, and
	/// the result must be <see langword="false"/>.
	/// </summary>
	[Fact]
	public async Task DiscardCandidateAsync_WithEchoVerificationOffAndAStalePrompt_DoesNotConfirmADiscardThatDidNotHappen()
	{
		// Arrange
		JunosScript device = new() { RejectRollback = true };
		ScriptedDeviceTransport transport = device.Attach(_time);
		ScriptStaleProbe(transport, DIRTY_DIFF_REPLY);
		await using DeviceSession session = await OpenWithoutEchoVerificationAsync(transport);

		// Act
		bool confirmed = await session.RunDriverAsync(session.Driver.DiscardAsync, Ct);

		// Assert
		Assert.False(confirmed);
		Assert.Equal(["rollback 0"], device.Rollbacks);
	}

	/// <summary>
	/// Verifies the effect on a whole send: another administrator's pending lines are still found behind a stale prompt, so the send is refused before its first line is written
	/// instead of going on to stage the lines into a candidate that a later discard would empty.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_OnJunosWithEchoVerificationOffAndAStalePrompt_StillRefusesADirtyCandidate()
	{
		// Arrange
		ScriptedDeviceTransport transport = new JunosScript().Attach(_time);
		ScriptStaleProbe(transport, DIRTY_DIFF_REPLY);
		await using DeviceSession session = await OpenWithoutEchoVerificationAsync(transport);

		// Act
		DeviceUnsupportedException exception = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendConfigAsync(_junosLines, JunosOptions(), Ct));

		// Assert
		Assert.Contains("already holds uncommitted changes", exception.Message, StringComparison.Ordinal);
		Assert.Equal(NetTillerFailureKind.Unsupported, exception.FailureKind);
		Assert.Equal(0, session.ConfigLinesSent);
		Assert.DoesNotContain("set system ntp server 10.0.0.1\n", transport.Writes);
	}

	#endregion
}
