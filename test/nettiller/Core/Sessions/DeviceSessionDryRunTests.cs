// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Sessions;

/// <summary>
/// Tests of the dry run of a command and of a configuration send: the checks and the write gate run exactly as for a real send, and the call then returns what a real send would have written, without writing anything.
/// </summary>
/// <remarks>
/// <para>
/// The strong form of "nothing is written" holds for a session: <see cref="ScriptedDeviceTransport.Writes"/> is exactly what it was when the session was opened, because the dry run returns before the Enter that finds the prompt.
/// A client call enters enable mode before its body and logs out when it closes, so the tests of the client assert that none of the text of the caller reaches the device instead.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceSessionDryRunTests
{
	private const string DENIED_CODE = "gate.readonly";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	private static DeviceTarget Target => ClientRig.Target;

	/// <summary>A gate that records every request and answers with the decision it was given; without one it allows everything.</summary>
	/// <param name="denyText">The text that makes the gate deny a request, or <see langword="null"/> to allow everything.</param>
	private sealed class RecordingGate(string? denyText = null) : ISessionWriteGate
	{
		private readonly List<WriteGateRequest> _requests = [];

		/// <summary>Gets the requests the gate got, in order.</summary>
		public List<WriteGateRequest> Requests => _requests;

		/// <summary>Gets every write the gate was asked about, in order, across the requests.</summary>
		public IEnumerable<GatedWrite> Writes => _requests.SelectMany(static request => request.Writes);

		/// <inheritdoc/>
		public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken)
		{
			_requests.Add(request);
			return ValueTask.FromResult(denyText is not null && request.Writes.Any(write => write.Text == denyText) ? CommandPolicyDecision.Deny(DENIED_CODE) : CommandPolicyDecision.Allow());
		}
	}

	private async Task<(DeviceSession Session, ScriptedDeviceTransport Transport, CiscoIosScript Device)> OpenIosAsync(ISessionWriteGate? gate = null)
	{
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("cisco_ios", _time, writeGate: gate));
		return (session, transport, device);
	}

	#region Defaults

	/// <summary>
	/// Verifies that a result that was sent is not marked as planned: both flags are off and the planned text is absent.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WithoutDryRun_ReturnsAResultThatIsNotPlanned()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		device.ShowOutputs["show clock"] = ["12:00:00 UTC"];
		int writesAfterOpen = transport.Writes.Count;

		// Act
		CommandResult result = await session.SendCommandAsync("show clock", null, Ct);

		// Assert
		Assert.False(result.IsDryRun);
		Assert.Null(result.PlannedText);
		Assert.Contains("12:00:00 UTC", result.Output, StringComparison.Ordinal);
		Assert.Contains(transport.Writes.Skip(writesAfterOpen), static write => write.StartsWith("show clock", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a configuration send that was sent is not marked as planned, and that the planned lines are absent.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WithoutDryRun_ReturnsAResultThatIsNotPlanned()
	{
		// Arrange
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;

		// Act
		ConfigResult result = await session.SendConfigAsync(["hostname lab1"], null, Ct);

		// Assert
		Assert.False(result.IsDryRun);
		Assert.Null(result.PlannedLines);
		Assert.Equal(["hostname lab1"], device.AppliedConfig);
	}

	#endregion

	#region A command

	/// <summary>
	/// Verifies, in pattern mode and in timing mode, that a dry run writes nothing at all (the transport holds exactly what the open wrote, so not even the Enter that finds the prompt), reads nothing, and returns the text that the
	/// gate was asked about, with an empty output and no timing.
	/// </summary>
	/// <param name="readUntilQuiet">Whether the command uses quiet-period reads.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SendCommandAsync_WithDryRun_WritesNothingAndReturnsThePlannedText(bool readUntilQuiet)
	{
		// Arrange
		RecordingGate gate = new();
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenIosAsync(gate);
		await using DeviceSession scope = session;
		int writesAfterOpen = transport.Writes.Count;

		// Act
		CommandResult result = await session.SendCommandAsync("show clock  ", new CommandOptions { DryRun = true, ReadUntilQuiet = readUntilQuiet }, Ct);

		// Assert
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
		Assert.True(result.IsDryRun);
		Assert.Equal("show clock", result.PlannedText);
		Assert.Equal("show clock  ", result.Command);
		Assert.Equal(string.Empty, result.Output);
		Assert.Null(result.Prompt);
		Assert.False(result.Failed);
		Assert.Null(result.FailureMatch);
		Assert.Null(result.Parsed);
		Assert.Null(result.ParseError);
		Assert.Equal(TimeSpan.Zero, result.Duration);
		Assert.Equal(result.StartedAt, result.FinishedAt);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that the planned text is the text the gate saw: one question, with the kind of a command and the same text.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WithDryRun_ReturnsTheTextTheGateWasAskedAbout()
	{
		// Arrange
		RecordingGate gate = new();
		(DeviceSession session, _, _) = await OpenIosAsync(gate);
		await using DeviceSession scope = session;

		// Act
		CommandResult result = await session.SendCommandAsync("show clock \t", new CommandOptions { DryRun = true }, Ct);

		// Assert
		GatedWrite asked = Assert.Single(gate.Writes);
		Assert.Equal(WriteKind.Command, asked.Kind);
		Assert.Equal(asked.Text, result.PlannedText);
	}

	/// <summary>
	/// Verifies that a command that is not normalized is planned exactly as it was passed, white space at its end included, as the session would write it and as the gate is asked about it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WithDryRunAndNoNormalization_ReturnsTheCommandAsPassed()
	{
		// Arrange
		RecordingGate gate = new();
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenIosAsync(gate);
		await using DeviceSession scope = session;
		int writesAfterOpen = transport.Writes.Count;

		// Act
		CommandResult result = await session.SendCommandAsync("show clock  ", new CommandOptions { DryRun = true, AppendEnter = false }, Ct);

		// Assert
		Assert.Equal("show clock  ", result.PlannedText);
		Assert.Equal("show clock  ", Assert.Single(gate.Writes).Text);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
	}

	/// <summary>
	/// Verifies that a session with no gate plans a command too: there is nothing to ask, and nothing is written.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WithDryRunAndNoGate_ReturnsThePlannedText()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenIosAsync();
		await using DeviceSession scope = session;
		int writesAfterOpen = transport.Writes.Count;

		// Act
		CommandResult result = await session.SendCommandAsync("show clock", new CommandOptions { DryRun = true }, Ct);

		// Assert
		Assert.True(result.IsDryRun);
		Assert.Equal("show clock", result.PlannedText);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
	}

	/// <summary>
	/// Verifies that a gate that denies the command denies the dry run too, in pattern mode and in timing mode: the refusal is the one a real send gets, nothing is written, and the shell state is still known.
	/// </summary>
	/// <param name="readUntilQuiet">Whether the command uses quiet-period reads.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SendCommandAsync_WithDryRun_UnderADenyingGate_IsDenied(bool readUntilQuiet)
	{
		// Arrange
		RecordingGate gate = new("reload");
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenIosAsync(gate);
		await using DeviceSession scope = session;
		int writesAfterOpen = transport.Writes.Count;

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendCommandAsync("reload", new CommandOptions { DryRun = true, ReadUntilQuiet = readUntilQuiet }, Ct));

		// Assert
		Assert.Contains($"reason code: {DENIED_CODE}", refusal.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("reload", refusal.Message, StringComparison.Ordinal);
		Assert.Single(gate.Requests);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that the checks of the input run for a dry run: a command that holds a line break is refused, and nothing is asked of the gate or written.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WithDryRun_AndACommandOfTwoLines_ThrowsArgumentException()
	{
		// Arrange
		RecordingGate gate = new();
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenIosAsync(gate);
		await using DeviceSession scope = session;
		int writesAfterOpen = transport.Writes.Count;

		// Act
		ArgumentException failure = await Assert.ThrowsAsync<ArgumentException>(() => session.SendCommandAsync("show clock\nreload", new CommandOptions { DryRun = true }, Ct));

		// Assert
		Assert.DoesNotContain("reload", failure.Message, StringComparison.Ordinal);
		Assert.Empty(gate.Requests);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
	}

	/// <summary>
	/// Verifies that a dry run leaves the session as it was: the next real command is written and answered as it would have been without the dry run.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_AfterADryRun_SendsTheNextCommandNormally()
	{
		// Arrange
		RecordingGate gate = new();
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosScript device) = await OpenIosAsync(gate);
		await using DeviceSession scope = session;
		device.ShowOutputs["show clock"] = ["12:00:00 UTC"];
		_ = await session.SendCommandAsync("show clock", new CommandOptions { DryRun = true }, Ct);
		int writesAfterDryRun = transport.Writes.Count;

		// Act
		CommandResult result = await session.SendCommandAsync("show clock", null, Ct);

		// Assert
		Assert.False(result.IsDryRun);
		Assert.Contains("12:00:00 UTC", result.Output, StringComparison.Ordinal);
		Assert.Contains(transport.Writes.Skip(writesAfterDryRun), static write => write.StartsWith("show clock", StringComparison.Ordinal));
		Assert.True(session.IsShellStateKnown);
	}

	#endregion

	#region A configuration send

	/// <summary>
	/// Verifies that a dry run of a configuration send writes nothing (not the command that enters configuration mode, not a line, not the save), applies nothing, leaves the device out of configuration mode and the count of lines at
	/// zero, and returns the lines as the gate was asked about them: in order, without the white space at their end, and without the command of the mode and the save.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WithDryRun_WritesNothingAndReturnsThePlannedLines()
	{
		// Arrange
		RecordingGate gate = new();
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosScript device) = await OpenIosAsync(gate);
		await using DeviceSession scope = session;
		int writesAfterOpen = transport.Writes.Count;

		// Act
		ConfigResult result = await session.SendConfigAsync(
			["hostname lab1", "interface GigabitEthernet0/1  ", "description uplink\t"],
			new ConfigOptions { DryRun = true, ConfigModeCommand = "configure terminal", SaveAfter = true },
			Ct);

		// Assert
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
		Assert.Empty(device.AppliedConfig);
		Assert.False(device.InConfig);
		Assert.Equal(0, device.SaveCount);
		Assert.Equal(0, session.ConfigLinesSent);
		Assert.True(result.IsDryRun);
		Assert.Equal(["hostname lab1", "interface GigabitEthernet0/1", "description uplink"], result.PlannedLines);
		Assert.Equal(string.Empty, result.Output);
		Assert.False(result.Saved);
		Assert.False(result.Committed);
		Assert.False(result.ErrorDetected);
		Assert.Null(result.ErrorLine);
		Assert.Equal(TimeSpan.Zero, result.Duration);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that the planned lines are the lines the gate saw: the gate is asked once, about the whole list (the command of the mode, the lines and the save), and not again for each line, since no line is written.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WithDryRun_ReturnsTheLinesTheGateWasAskedAbout()
	{
		// Arrange
		RecordingGate gate = new();
		(DeviceSession session, _, _) = await OpenIosAsync(gate);
		await using DeviceSession scope = session;

		// Act
		ConfigResult result = await session.SendConfigAsync(["hostname lab1", "description uplink  "], new ConfigOptions { DryRun = true, ConfigModeCommand = "configure terminal", SaveAfter = true }, Ct);

		// Assert
		WriteGateRequest request = Assert.Single(gate.Requests);
		Assert.Equal(
			[
				new GatedWrite { Kind = WriteKind.ConfigModeCommand, Text = "configure terminal" },
				new GatedWrite { Kind = WriteKind.ConfigLine, Text = "hostname lab1" },
				new GatedWrite { Kind = WriteKind.ConfigLine, Text = "description uplink" },
				new GatedWrite { Kind = WriteKind.Save, Text = string.Empty },
			],
			request.Writes);
		Assert.Equal(request.Writes.Where(static write => write.Kind == WriteKind.ConfigLine).Select(static write => write.Text), result.PlannedLines);
	}

	/// <summary>
	/// Verifies that a gate that denies a line of the list, or the save, denies the dry run, before anything is written: the refusal is the one a real send gets.
	/// </summary>
	/// <param name="denied">The text that the gate denies: a line of the list, or the empty text of the save.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("reload")]
	[InlineData("")]
	public async Task SendConfigAsync_WithDryRun_UnderADenyingGate_IsDenied(string denied)
	{
		// Arrange
		RecordingGate gate = new(denied);
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosScript device) = await OpenIosAsync(gate);
		await using DeviceSession scope = session;
		int writesAfterOpen = transport.Writes.Count;

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(
			() => session.SendConfigAsync(["hostname lab1", "reload", "description uplink"], new ConfigOptions { DryRun = true, SaveAfter = true }, Ct));

		// Assert
		Assert.Contains($"reason code: {DENIED_CODE}", refusal.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("reload", refusal.Message, StringComparison.Ordinal);
		Assert.Single(gate.Requests);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
		Assert.Empty(device.AppliedConfig);
		Assert.Equal(0, session.ConfigLinesSent);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that the checks of the request run for a dry run: a line that holds a line break, and an option that the platform cannot honor, are refused before the gate is asked and before anything is written.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WithDryRun_RunsThePreflight()
	{
		// Arrange
		RecordingGate gate = new();
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenIosAsync(gate);
		await using DeviceSession scope = session;
		int writesAfterOpen = transport.Writes.Count;

		// Act
		ArgumentException twoLines = await Assert.ThrowsAsync<ArgumentException>(() => session.SendConfigAsync(["hostname lab1\nreload"], new ConfigOptions { DryRun = true }, Ct));
		DeviceUnsupportedException unsupported = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendConfigAsync(["hostname lab1"], new ConfigOptions { DryRun = true, DiscardCandidateOnError = true }, Ct));

		// Assert
		Assert.DoesNotContain("reload", twoLines.Message, StringComparison.Ordinal);
		Assert.NotNull(unsupported);
		Assert.Empty(gate.Requests);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
	}

	/// <summary>
	/// Verifies that a dry run of a configuration send leaves the session as it was: the next real send enters configuration mode and applies its lines.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_AfterADryRun_SendsTheNextConfigurationNormally()
	{
		// Arrange
		RecordingGate gate = new();
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync(gate);
		await using DeviceSession scope = session;
		_ = await session.SendConfigAsync(["hostname lab1"], new ConfigOptions { DryRun = true }, Ct);

		// Act
		ConfigResult result = await session.SendConfigAsync(["hostname lab2"], null, Ct);

		// Assert
		Assert.False(result.IsDryRun);
		Assert.Equal(["hostname lab2"], device.AppliedConfig);
		Assert.Equal(1, session.ConfigLinesSent);
		Assert.True(session.IsShellStateKnown);
	}

	#endregion

	#region Through the client

	/// <summary>
	/// Verifies that a command policy of the client denies a dry run as it denies a send: the refusal is raised before a lease is taken or a session is opened, and the policy was asked about the command.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Client_SendCommandAsync_WithDryRun_UnderADenyingPolicy_IsDeniedBeforeAnythingIsOpened()
	{
		// Arrange
		RecordingCommandPolicy policy = new() { Decision = CommandPolicyDecision.Deny("policy.denied") };
		using ClientRig rig = new(policies: [policy]);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandAsync(Target, "reload", new CommandOptions { DryRun = true }, Ct));

		// Assert
		Assert.Contains("reason code: policy.denied", refusal.Message, StringComparison.Ordinal);
		(DeviceOperationKind kind, string[] commands) = Assert.Single(policy.Evaluations);
		Assert.Equal(DeviceOperationKind.SendCommand, kind);
		Assert.Equal(["reload"], commands);
		Assert.Empty(rig.Leases.Requests);
		Assert.Empty(rig.Transports.Transports);
	}

	/// <summary>
	/// Verifies that a command policy of the client denies the dry run of a configuration send before a lease is taken or a session is opened.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Client_SendConfigAsync_WithDryRun_UnderADenyingPolicy_IsDeniedBeforeAnythingIsOpened()
	{
		// Arrange
		RecordingCommandPolicy policy = new() { Decision = CommandPolicyDecision.Deny("policy.denied") };
		using ClientRig rig = new(policies: [policy]);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendConfigAsync(Target, ["reload"], new ConfigOptions { DryRun = true }, Ct));

		// Assert
		Assert.Contains("reason code: policy.denied", refusal.Message, StringComparison.Ordinal);
		(DeviceOperationKind kind, string[] commands) = Assert.Single(policy.Evaluations);
		Assert.Equal(DeviceOperationKind.SendConfig, kind);
		Assert.Equal(["reload"], commands);
		Assert.Empty(rig.Leases.Requests);
		Assert.Empty(rig.Transports.Transports);
	}

	/// <summary>
	/// Verifies that a dry run through the client still takes and releases a lease and opens a session, that none of the text of the command reaches the device, and that the result is the planned one.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Client_SendCommandAsync_WithDryRun_TakesALeaseAndSendsNoTextOfTheCommand()
	{
		// Arrange
		using ClientRig rig = new();

		// Act
		CommandResult result = await rig.Client.SendCommandAsync(Target, "uname -r  ", new CommandOptions { DryRun = true }, Ct);

		// Assert
		Assert.True(result.IsDryRun);
		Assert.Equal("uname -r", result.PlannedText);
		Assert.Equal(string.Empty, result.Output);
		Assert.Single(rig.Leases.Requests);
		Assert.Equal(1, rig.Leases.Releases);
		ScriptedDeviceTransport transport = Assert.Single(rig.Transports.Transports);
		Assert.DoesNotContain(transport.Writes, static write => write.Contains("uname", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a batch with the option plans every command of it, in order, over one session, and sends none.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Client_SendCommandsAsync_WithDryRun_PlansEveryCommandAndSendsNone()
	{
		// Arrange
		using ClientRig rig = new();

		// Act
		IReadOnlyList<CommandResult> results = await rig.Client.SendCommandsAsync(Target, ["uname -r", "id  "], new CommandOptions { DryRun = true }, Ct);

		// Assert
		Assert.Equal(["uname -r", "id"], results.Select(static result => result.PlannedText));
		Assert.All(results, static result => Assert.True(result.IsDryRun));
		ScriptedDeviceTransport transport = Assert.Single(rig.Transports.Transports);
		Assert.DoesNotContain(transport.Writes, static write => write.Contains("uname", StringComparison.Ordinal) || write.TrimEnd() == "id");
	}

	/// <summary>
	/// Verifies that a gate of the client denies a dry run: the gate of the container reaches the session the client opens, and the refusal leaves the device without any text of the command.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Client_SendCommandAsync_WithDryRun_UnderADenyingGate_IsDenied()
	{
		// Arrange
		RecordingGate gate = new("uname -r");
		using ClientRig rig = new(writeGate: gate);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandAsync(Target, "uname -r", new CommandOptions { DryRun = true }, Ct));

		// Assert
		Assert.Contains($"reason code: {DENIED_CODE}", refusal.Message, StringComparison.Ordinal);
		Assert.Single(gate.Requests);
		ScriptedDeviceTransport transport = Assert.Single(rig.Transports.Transports);
		Assert.DoesNotContain(transport.Writes, static write => write.Contains("uname", StringComparison.Ordinal));
	}

	#endregion

	#region The audit event of a dry run

	private AuditOperationFilter AuditOf(RecordingAuditSink sink, AuditFailureMode mode = AuditFailureMode.FailOpen) => new([sink], _time, TimeSpan.FromSeconds(10), failureMode: mode);

	private ClientRig IosRig(RecordingAuditSink sink, AuditFailureMode mode = AuditFailureMode.FailOpen, ISessionWriteGate? gate = null)
	{
		CiscoIosScript device = new("router", startPrivileged: true);
		return new ClientRig(static options => options.DeviceType = "cisco_ios", filters: [AuditOf(sink, mode)], sessions: new FakeDeviceSessionFactory(_ => device.Attach(_time)), time: _time, writeGate: gate);
	}

	/// <summary>
	/// Verifies that the dry run of a command through the client writes exactly one event, a successful one of the kind of the call, and that it carries the marker of a dry run.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Client_SendCommandAsync_WithDryRun_WritesOneSucceededAuditEventWithTheMarker()
	{
		// Arrange
		RecordingAuditSink sink = new();
		using ClientRig rig = new(filters: [AuditOf(sink)], time: _time);

		// Act
		CommandResult result = await rig.Client.SendCommandAsync(Target, "uname -r", new CommandOptions { DryRun = true }, Ct);

		// Assert
		Assert.True(result.IsDryRun);
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(DeviceOperationKind.SendCommand, auditEvent.Kind);
		Assert.Equal(AuditOutcome.Succeeded, auditEvent.Outcome);
		Assert.True(auditEvent.IsDryRun);
		Assert.Equal(1, auditEvent.CommandCount);
	}

	/// <summary>
	/// Verifies that the dry run of a batch through the client writes exactly one event for the batch, successful, with the count of its commands and the marker.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Client_SendCommandsAsync_WithDryRun_WritesOneSucceededAuditEventWithTheMarker()
	{
		// Arrange
		RecordingAuditSink sink = new();
		using ClientRig rig = new(filters: [AuditOf(sink)], time: _time);

		// Act
		_ = await rig.Client.SendCommandsAsync(Target, ["uname -r", "id"], new CommandOptions { DryRun = true }, Ct);

		// Assert
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(DeviceOperationKind.SendCommands, auditEvent.Kind);
		Assert.Equal(AuditOutcome.Succeeded, auditEvent.Outcome);
		Assert.True(auditEvent.IsDryRun);
		Assert.Equal(2, auditEvent.CommandCount);
	}

	/// <summary>
	/// Verifies that the dry run of a configuration send through the client writes exactly one event, a successful one of the kind of the call, and that it carries the marker of a dry run.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Client_SendConfigAsync_WithDryRun_WritesOneSucceededAuditEventWithTheMarker()
	{
		// Arrange
		RecordingAuditSink sink = new();
		using ClientRig rig = IosRig(sink);

		// Act
		ConfigResult result = await rig.Client.SendConfigAsync(Target, ["hostname lab1"], new ConfigOptions { DryRun = true }, Ct);

		// Assert
		Assert.True(result.IsDryRun);
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(DeviceOperationKind.SendConfig, auditEvent.Kind);
		Assert.Equal(AuditOutcome.Succeeded, auditEvent.Outcome);
		Assert.True(auditEvent.IsDryRun);
		Assert.Equal(1, auditEvent.CommandCount);
	}

	/// <summary>
	/// Verifies that a command that is really sent, with no options and with the option set to <see langword="false"/>, writes an event without the marker: the member tells a plan from a change.
	/// </summary>
	/// <param name="explicitOptions">Whether the call passes options with the dry run off, or none.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Client_SendCommandAsync_WithoutDryRun_WritesAnAuditEventWithoutTheMarker(bool explicitOptions)
	{
		// Arrange
		RecordingAuditSink sink = new();
		using ClientRig rig = new(filters: [AuditOf(sink)], time: _time);

		// Act
		CommandResult result = await rig.Client.SendCommandAsync(Target, "uname -r", explicitOptions ? new CommandOptions { DryRun = false } : null, Ct);

		// Assert
		Assert.False(result.IsDryRun);
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(AuditOutcome.Succeeded, auditEvent.Outcome);
		Assert.False(auditEvent.IsDryRun);
	}

	/// <summary>
	/// Verifies that a configuration send that is really sent writes an event without the marker.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Client_SendConfigAsync_WithoutDryRun_WritesAnAuditEventWithoutTheMarker()
	{
		// Arrange
		RecordingAuditSink sink = new();
		using ClientRig rig = IosRig(sink);

		// Act
		ConfigResult result = await rig.Client.SendConfigAsync(Target, ["hostname lab1"], new ConfigOptions(), Ct);

		// Assert
		Assert.False(result.IsDryRun);
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(AuditOutcome.Succeeded, auditEvent.Outcome);
		Assert.False(auditEvent.IsDryRun);
	}

	/// <summary>
	/// Verifies that a dry run that a command policy of the client refuses is one Denied event with the reason code of the policy and the marker, and that the refusal of a real run has no marker.
	/// </summary>
	/// <param name="dryRun">Whether the call is a dry run.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Client_SendCommandAsync_UnderADenyingPolicy_WritesOneDeniedAuditEvent_WithTheMarkerOfTheCall(bool dryRun)
	{
		// Arrange
		RecordingAuditSink sink = new();
		RecordingCommandPolicy policy = new() { Decision = CommandPolicyDecision.Deny("policy.denied") };
		using ClientRig rig = new(filters: [AuditOf(sink)], time: _time, policies: [policy]);

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandAsync(Target, "reload", new CommandOptions { DryRun = dryRun }, Ct));

		// Assert
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(AuditOutcome.Denied, auditEvent.Outcome);
		Assert.Equal("policy.denied", auditEvent.ReasonCode);
		Assert.Equal(dryRun, auditEvent.IsDryRun);
	}

	/// <summary>
	/// Verifies that a dry run of a configuration send that a command policy of the client refuses is one Denied event with the marker.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Client_SendConfigAsync_WithDryRun_UnderADenyingPolicy_WritesOneDeniedAuditEventWithTheMarker()
	{
		// Arrange
		RecordingAuditSink sink = new();
		RecordingCommandPolicy policy = new() { Decision = CommandPolicyDecision.Deny("policy.denied") };
		using ClientRig rig = new(filters: [AuditOf(sink)], time: _time, policies: [policy]);

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendConfigAsync(Target, ["reload"], new ConfigOptions { DryRun = true }, Ct));

		// Assert
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(AuditOutcome.Denied, auditEvent.Outcome);
		Assert.True(auditEvent.IsDryRun);
	}

	/// <summary>
	/// Verifies that a dry run that the write gate of the session refuses is one Denied event with the reason code of the gate and the marker: the refusal comes from inside the call, and the event still says that the call planned.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Client_SendCommandAsync_WithDryRun_UnderADenyingGate_WritesOneDeniedAuditEventWithTheMarker()
	{
		// Arrange
		RecordingAuditSink sink = new();
		RecordingGate gate = new("uname -r");
		using ClientRig rig = new(filters: [AuditOf(sink)], time: _time, writeGate: gate);

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandAsync(Target, "uname -r", new CommandOptions { DryRun = true }, Ct));

		// Assert
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(AuditOutcome.Denied, auditEvent.Outcome);
		Assert.Equal(DENIED_CODE, auditEvent.ReasonCode);
		Assert.True(auditEvent.IsDryRun);
	}

	/// <summary>
	/// Verifies that a domain that fails closed writes the Started event of a dry run with the marker, and the event of its end too, in that order; the sequence and the outcomes are those of a real run, whose events have no marker.
	/// </summary>
	/// <param name="dryRun">Whether the call is a dry run.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Client_SendCommandAsync_UnderFailClosed_WritesTheStartedAndTheEndEvent_WithTheMarkerOfTheCall(bool dryRun)
	{
		// Arrange
		RecordingAuditSink sink = new();
		using ClientRig rig = new(filters: [AuditOf(sink, AuditFailureMode.FailClosed)], time: _time);

		// Act
		_ = await rig.Client.SendCommandAsync(Target, "uname -r", new CommandOptions { DryRun = dryRun }, Ct);

		// Assert
		Assert.Equal([AuditOutcome.Started, AuditOutcome.Succeeded], sink.Events.Select(static auditEvent => auditEvent.Outcome));
		Assert.Equal([1L, 2L], sink.Events.Select(static auditEvent => auditEvent.Sequence));
		Assert.All(sink.Events, auditEvent => Assert.Equal(dryRun, auditEvent.IsDryRun));
	}

	/// <summary>
	/// Verifies that a call of a kind that has no dry run (an operation that runs a delegate on a session) writes an event without the marker: a call that does not say that it is a dry run is not one.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Client_ExecuteAsync_WritesOneAuditEventWithoutTheMarker()
	{
		// Arrange
		RecordingAuditSink sink = new();
		using ClientRig rig = new(filters: [AuditOf(sink)], time: _time);

		// Act
		int result = await rig.Client.ExecuteAsync(Target, static (_, _) => Task.FromResult(7), Ct);

		// Assert
		Assert.Equal(7, result);
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(DeviceOperationKind.Execute, auditEvent.Kind);
		Assert.Equal(AuditOutcome.Succeeded, auditEvent.Outcome);
		Assert.False(auditEvent.IsDryRun);
	}

	/// <summary>
	/// Verifies that a batch that is really sent, with no options and with the option set to <see langword="false"/>, writes an event without the marker.
	/// </summary>
	/// <param name="explicitOptions">Whether the call passes options with the dry run off, or none.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Client_SendCommandsAsync_WithoutDryRun_WritesAnAuditEventWithoutTheMarker(bool explicitOptions)
	{
		// Arrange
		RecordingAuditSink sink = new();
		using ClientRig rig = new(filters: [AuditOf(sink)], time: _time);

		// Act
		IReadOnlyList<CommandResult> results = await rig.Client.SendCommandsAsync(Target, ["uname -r", "id"], explicitOptions ? new CommandOptions { DryRun = false } : null, Ct);

		// Assert
		Assert.All(results, static result => Assert.False(result.IsDryRun));
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(DeviceOperationKind.SendCommands, auditEvent.Kind);
		Assert.Equal(AuditOutcome.Succeeded, auditEvent.Outcome);
		Assert.Equal(2, auditEvent.CommandCount);
		Assert.False(auditEvent.IsDryRun);
	}

	/// <summary>
	/// Verifies that a batch that a command policy of the client refuses is one Denied event with the reason code of the policy, with the marker when the call is a dry run and without it when it is not.
	/// </summary>
	/// <param name="dryRun">Whether the call is a dry run.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Client_SendCommandsAsync_UnderADenyingPolicy_WritesOneDeniedAuditEvent_WithTheMarkerOfTheCall(bool dryRun)
	{
		// Arrange
		RecordingAuditSink sink = new();
		RecordingCommandPolicy policy = new() { Decision = CommandPolicyDecision.Deny("policy.denied") };
		using ClientRig rig = new(filters: [AuditOf(sink)], time: _time, policies: [policy]);

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandsAsync(Target, ["uname -r", "reload"], new CommandOptions { DryRun = dryRun }, Ct));

		// Assert
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(DeviceOperationKind.SendCommands, auditEvent.Kind);
		Assert.Equal(AuditOutcome.Denied, auditEvent.Outcome);
		Assert.Equal("policy.denied", auditEvent.ReasonCode);
		Assert.Equal(dryRun, auditEvent.IsDryRun);
	}

	/// <summary>
	/// Verifies that a domain that fails closed writes both events of a batch, the Started event and the event of its end, with the marker when the call is a dry run and without it when it is not.
	/// </summary>
	/// <param name="dryRun">Whether the call is a dry run.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Client_SendCommandsAsync_UnderFailClosed_WritesTheStartedAndTheEndEvent_WithTheMarkerOfTheCall(bool dryRun)
	{
		// Arrange
		RecordingAuditSink sink = new();
		using ClientRig rig = new(filters: [AuditOf(sink, AuditFailureMode.FailClosed)], time: _time);

		// Act
		_ = await rig.Client.SendCommandsAsync(Target, ["uname -r", "id"], new CommandOptions { DryRun = dryRun }, Ct);

		// Assert
		Assert.Equal([AuditOutcome.Started, AuditOutcome.Succeeded], sink.Events.Select(static auditEvent => auditEvent.Outcome));
		Assert.Equal([1L, 2L], sink.Events.Select(static auditEvent => auditEvent.Sequence));
		Assert.All(sink.Events, auditEvent => Assert.Equal(dryRun, auditEvent.IsDryRun));
	}

	/// <summary>
	/// Verifies that a configuration send that the write gate of the session refuses is one Denied event with the reason code of the gate, with the marker when the call is a dry run and without it when it is not.
	/// </summary>
	/// <param name="dryRun">Whether the call is a dry run.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Client_SendConfigAsync_UnderADenyingGate_WritesOneDeniedAuditEvent_WithTheMarkerOfTheCall(bool dryRun)
	{
		// Arrange
		RecordingAuditSink sink = new();
		RecordingGate gate = new("hostname lab1");
		using ClientRig rig = IosRig(sink, gate: gate);

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendConfigAsync(Target, ["hostname lab1"], new ConfigOptions { DryRun = dryRun }, Ct));

		// Assert
		Assert.Single(gate.Requests);
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(DeviceOperationKind.SendConfig, auditEvent.Kind);
		Assert.Equal(AuditOutcome.Denied, auditEvent.Outcome);
		Assert.Equal(DENIED_CODE, auditEvent.ReasonCode);
		Assert.Equal(dryRun, auditEvent.IsDryRun);
	}

	/// <summary>
	/// Verifies that a domain that fails closed writes both events of a configuration send, the Started event and the event of its end, with the marker when the call is a dry run and without it when it is not.
	/// </summary>
	/// <param name="dryRun">Whether the call is a dry run.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Client_SendConfigAsync_UnderFailClosed_WritesTheStartedAndTheEndEvent_WithTheMarkerOfTheCall(bool dryRun)
	{
		// Arrange
		RecordingAuditSink sink = new();
		using ClientRig rig = IosRig(sink, AuditFailureMode.FailClosed);

		// Act
		_ = await rig.Client.SendConfigAsync(Target, ["hostname lab1"], new ConfigOptions { DryRun = dryRun }, Ct);

		// Assert
		Assert.Equal([AuditOutcome.Started, AuditOutcome.Succeeded], sink.Events.Select(static auditEvent => auditEvent.Outcome));
		Assert.Equal([1L, 2L], sink.Events.Select(static auditEvent => auditEvent.Sequence));
		Assert.All(sink.Events, auditEvent => Assert.Equal(dryRun, auditEvent.IsDryRun));
	}

	#endregion
}
