// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Sessions;

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// Tests of what a refusal of the session write gate says about the device: its <see cref="NetTillerException.DeviceStateImpact"/> and its fixed text. A refusal reports the impact of what was written before it (the commands that ran on
/// the session before it, the lines of a configuration send that stay or were taken back), and its text follows that impact.
/// </summary>
/// <remarks>
/// The first three tests are one for each case that was imprecise: a command that the client refuses in a batch after earlier commands ran, a refused line that only looks like a commit, and the text after a discard that the device
/// confirmed. The tests after them pin every other refusal, so a change of an impact or of a text of one of them is deliberate: a command that is refused after a command of the caller ran on the same session reports
/// <see cref="DeviceStateImpact.Unknown"/> for every caller (a client batch, a caller-defined operation, a held session), and one that is refused before any ran, or after planned ones only, reports <see cref="DeviceStateImpact.None"/>.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WriteGateImpactTests
{
	private const string DENIED_CODE = "gate.readonly";

	private const string NOTHING_WRITTEN = "The write was refused by the session write gate (reason code: gate.readonly). None of its text was written to the device.";

	private const string PARTLY_APPLIED = "A configuration line was refused by the session write gate (reason code: gate.readonly). The lines before it had already been written to the device, so the change may be partly applied: read the device configuration before retrying it or rolling it back.";

	private const string NOTHING_APPLIED = "A configuration line was refused by the session write gate (reason code: gate.readonly). The lines before it had been written to the device, but the cleanup of the send left the device without any of them, so nothing of this send is applied.";

	private const string COMMANDS_RAN = "A command was refused by the session write gate (reason code: gate.readonly). The commands before it in the same batch had already run on the device, so the device may have changed: read its state before repeating the batch.";

	private static readonly string[] _batch = ["uname -r", "reload"];

	// A platform that drops what it staged when the session leaves configuration mode is left only after a commit, so a send that is to be taken back on such a platform asks for one.
	private static readonly ConfigOptions _commitAfter = new() { CommitAfter = true };

	// The discard of a rejected send needs the commit that it is the alternative to, and a pattern of the caller that names a rejected line.
	private static readonly ConfigOptions _discardOnError = new() { CommitAfter = true, DiscardCandidateOnError = true, ErrorPattern = "error:" };

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>A gate that refuses a write when it is asked about that one text alone: the last guard of a configuration send, and every command of a batch. A request that holds more than one write (the whole list of a send) is allowed.</summary>
	/// <param name="text">The text to refuse.</param>
	private sealed class RefusingGate(string text) : ISessionWriteGate
	{
		/// <inheritdoc/>
		public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken) =>
			ValueTask.FromResult(request.Writes.Count == 1 && request.Writes[0].Text == text ? CommandPolicyDecision.Deny(DENIED_CODE) : CommandPolicyDecision.Allow());
	}

	/// <summary>A gate that refuses every write it is asked about.</summary>
	private sealed class DenyingGate : ISessionWriteGate
	{
		/// <inheritdoc/>
		public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken) => ValueTask.FromResult(CommandPolicyDecision.Deny(DENIED_CODE));
	}

	private async Task<(DeviceSession Session, TDevice Device)> OpenAsync<TDevice>(string deviceType, TDevice device, Func<TDevice, ScriptedDeviceTransport> attach, string refusedText)
	{
		DeviceSession session = await TestSessions.OpenAsync(attach(device), TestSessions.Options(deviceType, _time, writeGate: new RefusingGate(refusedText)));
		return (session, device);
	}

	#region The three imprecise cases

	/// <summary>
	/// Verifies that a command that the gate refuses in a batch, after earlier commands ran, reports the impact of what ran: the earlier commands may have changed the device, so the refusal is not one that left it untouched.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandsAsync_WhenTheGateRefusesALaterCommand_ReportsTheImpactOfTheCommandsThatRan()
	{
		// Arrange
		using ClientRig rig = new(writeGate: new RefusingGate("reload"));

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandsAsync(ClientRig.Target, _batch, cancellationToken: Ct));

		// Assert
		Assert.Equal(DeviceStateImpact.Unknown, refusal.DeviceStateImpact);
		Assert.Equal(COMMANDS_RAN, refusal.Message);
		Assert.Equal(NetTillerFailureKind.Unsupported, refusal.FailureKind);
		Assert.False(refusal.IsRetriable);
	}

	/// <summary>
	/// Verifies that a refused line that only looks like a commit is judged as the line it was asked as: it was never written, so it committed nothing, and the device holds what the lines before it left. On a platform whose
	/// candidate is private to the session, and is dropped when the session leaves configuration mode, that is nothing.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WhenTheLastGuardRefusesACommitLookingLine_ClassifiesItByTheKindTheGateWasAsked()
	{
		// Arrange
		(DeviceSession session, XrScript device) = await OpenAsync("cisco_xr", new XrScript(), script => script.Attach(_time), "commit");
		await using DeviceSession scope = session;

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendConfigAsync(["hostname lab1", "commit"], _commitAfter, Ct));

		// Assert
		Assert.Equal(DeviceStateImpact.None, refusal.DeviceStateImpact);
		Assert.Equal(1, session.ConfigLinesSent);
		Assert.Empty(device.Commits);
		Assert.Empty(device.Candidate);
	}

	/// <summary>
	/// Verifies that the text of a refusal follows its impact after a discard that the device confirmed: the lines before the refused one were written and taken back, so the device holds none of them and the text does not say
	/// that the change may be partly applied.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_AfterAConfirmedDiscard_TheRefusalSaysThatNothingIsApplied()
	{
		// Arrange
		(DeviceSession session, JunosScript device) = await OpenAsync("juniper_junos", new JunosScript(), script => script.Attach(_time), "set system host-name lab2");
		await using DeviceSession scope = session;

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendConfigAsync(["set system host-name lab1", "set system host-name lab2"], _discardOnError, Ct));

		// Assert
		Assert.Equal(DeviceStateImpact.None, refusal.DeviceStateImpact);
		Assert.Equal(NOTHING_APPLIED, refusal.Message);
		Assert.Empty(device.Candidate);
	}

	#endregion

	#region The refusals of commands and writes, by what ran before them

	/// <summary>
	/// Verifies that the first command of a batch, refused before anything ran, keeps the impact <see cref="DeviceStateImpact.None"/> and the text that says that none of it was written.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandsAsync_WhenTheGateRefusesTheFirstCommand_KeepsNoneAndTheTextOfAWrite()
	{
		// Arrange
		using ClientRig rig = new(writeGate: new RefusingGate("uname -r"));

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandsAsync(ClientRig.Target, _batch, cancellationToken: Ct));

		// Assert
		Assert.Equal(DeviceStateImpact.None, refusal.DeviceStateImpact);
		Assert.Equal(NOTHING_WRITTEN, refusal.Message);
	}

	/// <summary>
	/// Verifies that a dry run sends nothing, so a command that is refused after planned ones keeps the impact <see cref="DeviceStateImpact.None"/>: no earlier command ran.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandsAsync_AsADryRun_WhenTheGateRefusesALaterCommand_KeepsNone()
	{
		// Arrange
		using ClientRig rig = new(writeGate: new RefusingGate("reload"));

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandsAsync(ClientRig.Target, _batch, new CommandOptions { DryRun = true }, Ct));

		// Assert
		Assert.Equal(DeviceStateImpact.None, refusal.DeviceStateImpact);
		Assert.Equal(NOTHING_WRITTEN, refusal.Message);
	}

	/// <summary>
	/// Verifies that a caller-defined operation reports the impact of the commands that ran as a batch does: the session notes the commands it ran for its caller, so a command that the gate refuses after another one ran on the same session reports
	/// <see cref="DeviceStateImpact.Unknown"/> and the fixed text of a batch, however the caller sequences its commands.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ExecuteAsync_WhenTheGateRefusesALaterCommand_ReportsTheImpactOfTheCommandsThatRan()
	{
		// Arrange
		using ClientRig rig = new(writeGate: new RefusingGate("reload"));

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(
			() => rig.Client.ExecuteAsync(
				ClientRig.Target,
				async (session, token) =>
				{
					_ = await session.SendCommandAsync("uname -r", null, token);
					return await session.SendCommandAsync("reload", null, token);
				},
				Ct));

		// Assert
		Assert.Equal(DeviceStateImpact.Unknown, refusal.DeviceStateImpact);
		Assert.Equal(COMMANDS_RAN, refusal.Message);
	}

	/// <summary>
	/// Verifies that a command that is refused on a session that a caller holds reports the impact of the commands that ran on that session before it: <see cref="DeviceStateImpact.Unknown"/> and the fixed text of a batch. The session here has no
	/// client call behind it, so the note is the session's own.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_OnAHeldSession_WhenTheGateRefusesALaterCommand_ReportsTheImpactOfTheCommandsThatRan()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		device.ShowOutputs["show clock"] = ["12:00:00 UTC"];
		await using DeviceSession session = await TestSessions.OpenAsync(device.Attach(_time), TestSessions.Options("cisco_ios", _time, writeGate: new RefusingGate("reload")));
		_ = await session.SendCommandAsync("show clock", null, Ct);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendCommandAsync("reload", null, Ct));

		// Assert
		Assert.Equal(DeviceStateImpact.Unknown, refusal.DeviceStateImpact);
		Assert.Equal(COMMANDS_RAN, refusal.Message);
	}

	/// <summary>
	/// Verifies that the first command that a caller-defined operation sends keeps the impact <see cref="DeviceStateImpact.None"/> and the text of a write when the gate refuses it: no command ran before it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ExecuteAsync_WhenTheGateRefusesTheFirstCommand_KeepsNoneAndTheTextOfAWrite()
	{
		// Arrange
		using ClientRig rig = new(writeGate: new RefusingGate("reload"));

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.ExecuteAsync(ClientRig.Target, (session, token) => session.SendCommandAsync("reload", null, token), Ct));

		// Assert
		Assert.Equal(DeviceStateImpact.None, refusal.DeviceStateImpact);
		Assert.Equal(NOTHING_WRITTEN, refusal.Message);
	}

	/// <summary>
	/// Verifies that a command that only the gate refused is not a command that ran: a caller that goes on after a refusal and is refused again keeps the impact <see cref="DeviceStateImpact.None"/> for both refusals, as nothing was written yet.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ExecuteAsync_WhenTheGateRefusesTwoCommandsInARow_KeepsNoneForBoth()
	{
		// Arrange
		using ClientRig rig = new(writeGate: new RefusingGate("reload"));
		List<DeviceStateImpact> impacts = [];

		// Act
		_ = await rig.Client.ExecuteAsync(
			ClientRig.Target,
			async (session, token) =>
			{
				for (int attempt = 0; attempt < 2; attempt++)
				{
					DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendCommandAsync("reload", null, token));
					impacts.Add(refusal.DeviceStateImpact);
				}

				return await session.SendCommandAsync("uname -r", null, token);
			},
			Ct);

		// Assert
		Assert.Equal([DeviceStateImpact.None, DeviceStateImpact.None], impacts);
	}

	/// <summary>
	/// Verifies that a dry run is not noted as a command that ran, because it writes nothing: a command that the gate refuses after planned ones keeps the impact <see cref="DeviceStateImpact.None"/>, whatever the caller that sends them is.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ExecuteAsync_WhenTheCommandsBeforeWereDryRuns_AndTheGateRefusesALaterOne_KeepsNone()
	{
		// Arrange
		using ClientRig rig = new(writeGate: new RefusingGate("reload"));

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(
			() => rig.Client.ExecuteAsync(
				ClientRig.Target,
				async (session, token) =>
				{
					_ = await session.SendCommandAsync("uname -r", new CommandOptions { DryRun = true }, token);
					return await session.SendCommandAsync("reload", null, token);
				},
				Ct));

		// Assert
		Assert.Equal(DeviceStateImpact.None, refusal.DeviceStateImpact);
		Assert.Equal(NOTHING_WRITTEN, refusal.Message);
	}

	/// <summary>
	/// Verifies that the first command that is refused on a session that a caller holds keeps the impact <see cref="DeviceStateImpact.None"/> and the text of a write: the session ran no command before it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_OnAHeldSession_WhenTheGateRefusesTheFirstCommand_KeepsNoneAndTheTextOfAWrite()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		await using DeviceSession session = await TestSessions.OpenAsync(device.Attach(_time), TestSessions.Options("cisco_ios", _time, writeGate: new RefusingGate("reload")));

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendCommandAsync("reload", null, Ct));

		// Assert
		Assert.Equal(DeviceStateImpact.None, refusal.DeviceStateImpact);
		Assert.Equal(NOTHING_WRITTEN, refusal.Message);
	}

	/// <summary>
	/// Verifies that the commands that a command in timing mode ran count too: the session notes a command of its caller in both of the ways it sends one, so a later refusal reports <see cref="DeviceStateImpact.Unknown"/> after a timed command.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_OnAHeldSession_AfterACommandInTimingMode_WhenTheGateRefusesALaterCommand_ReportsTheImpactOfTheCommandsThatRan()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		device.ShowOutputs["show clock"] = ["12:00:00 UTC"];
		await using DeviceSession session = await TestSessions.OpenAsync(device.Attach(_time), TestSessions.Options("cisco_ios", _time, writeGate: new RefusingGate("reload")));
		_ = await session.SendCommandAsync("show clock", new CommandOptions { ReadUntilQuiet = true }, Ct);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendCommandAsync("reload", null, Ct));

		// Assert
		Assert.Equal(DeviceStateImpact.Unknown, refusal.DeviceStateImpact);
		Assert.Equal(COMMANDS_RAN, refusal.Message);
	}

	/// <summary>
	/// Verifies that a command whose reply never came counts as a command that ran: the session notes a command before it writes it, because a command that timed out may have reached the device, so a later refusal on the session
	/// reports <see cref="DeviceStateImpact.Unknown"/>.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_OnAHeldSession_AfterACommandThatTimedOut_WhenTheGateRefusesALaterCommand_ReportsUnknown()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		_ = transport.On("show clock\n", string.Empty);
		await using DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("cisco_ios", _time, writeGate: new RefusingGate("reload")));
		_ = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => session.SendCommandAsync("show clock", null, Ct));

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendCommandAsync("reload", null, Ct));

		// Assert
		Assert.Equal(DeviceStateImpact.Unknown, refusal.DeviceStateImpact);
		Assert.Equal(COMMANDS_RAN, refusal.Message);
	}

	/// <summary>
	/// Verifies that a dry run in timing mode is not noted either: it writes nothing in that mode as in the other, so a command that the gate refuses after it keeps the impact <see cref="DeviceStateImpact.None"/>.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_OnAHeldSession_AfterADryRunInTimingMode_WhenTheGateRefusesALaterCommand_KeepsNone()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		await using DeviceSession session = await TestSessions.OpenAsync(device.Attach(_time), TestSessions.Options("cisco_ios", _time, writeGate: new RefusingGate("reload")));
		_ = await session.SendCommandAsync("show clock", new CommandOptions { ReadUntilQuiet = true, DryRun = true }, Ct);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendCommandAsync("reload", null, Ct));

		// Assert
		Assert.Equal(DeviceStateImpact.None, refusal.DeviceStateImpact);
		Assert.Equal(NOTHING_WRITTEN, refusal.Message);
	}

	/// <summary>
	/// Verifies that the note outlives a refusal: a session that a caller holds, and that ran a command before the gate refused one, reports <see cref="DeviceStateImpact.Unknown"/> for the second refusal as for the first, as the refused
	/// command wrote nothing and the one that ran is still behind the session.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_OnAHeldSession_WhenTheGateRefusesTwoCommandsAfterOneRan_ReportsUnknownForBoth()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		device.ShowOutputs["show clock"] = ["12:00:00 UTC"];
		await using DeviceSession session = await TestSessions.OpenAsync(device.Attach(_time), TestSessions.Options("cisco_ios", _time, writeGate: new RefusingGate("reload")));
		_ = await session.SendCommandAsync("show clock", null, Ct);

		// Act
		DeviceUnsupportedException first = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendCommandAsync("reload", null, Ct));
		DeviceUnsupportedException second = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendCommandAsync("reload", null, Ct));

		// Assert
		Assert.Equal(DeviceStateImpact.Unknown, first.DeviceStateImpact);
		Assert.Equal(DeviceStateImpact.Unknown, second.DeviceStateImpact);
		Assert.Equal(COMMANDS_RAN, second.Message);
	}

	/// <summary>
	/// Verifies that a configuration read with a command that the caller names counts as a command of the caller that ran: a command that the gate refuses after it reports <see cref="DeviceStateImpact.Unknown"/>.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task GetConfigAsync_WithACallerCommand_WhenTheGateRefusesALaterCommand_ReportsUnknown()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		device.ShowOutputs["show running-config | section bgp"] = ["router bgp 65000"];
		await using DeviceSession session = await TestSessions.OpenAsync(device.Attach(_time), TestSessions.Options("cisco_ios", _time, writeGate: new RefusingGate("reload")));
		_ = await session.GetConfigAsync(ConfigSource.Running, new ConfigRetrievalOptions { Command = "show running-config | section bgp" }, Ct);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendCommandAsync("reload", null, Ct));

		// Assert
		Assert.Equal(DeviceStateImpact.Unknown, refusal.DeviceStateImpact);
		Assert.Equal(COMMANDS_RAN, refusal.Message);
	}

	/// <summary>
	/// Verifies that a configuration read with the command of the platform is not noted: that command is the engine's own text and not the caller's, so a command that the gate refuses after it keeps the impact <see cref="DeviceStateImpact.None"/>.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task GetConfigAsync_WithThePlatformCommand_KeepsNone()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		device.ShowOutputs["show running-config"] = ["hostname router"];
		await using DeviceSession session = await TestSessions.OpenAsync(device.Attach(_time), TestSessions.Options("cisco_ios", _time, writeGate: new RefusingGate("reload")));
		_ = await session.GetConfigAsync(ConfigSource.Running, Ct);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendCommandAsync("reload", null, Ct));

		// Assert
		Assert.Equal(DeviceStateImpact.None, refusal.DeviceStateImpact);
		Assert.Equal(NOTHING_WRITTEN, refusal.Message);
	}

	/// <summary>
	/// Verifies that the session that a client call hands to a caller who holds it (<c>OpenAsync</c>) notes the commands that the caller sends on it: a later refusal on the lease reports <see cref="DeviceStateImpact.Unknown"/>, as it does for a
	/// session that was built by hand.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_OnAClientLease_WhenTheGateRefusesALaterCommand_ReportsTheImpactOfTheCommandsThatRan()
	{
		// Arrange
		using ClientRig rig = new(writeGate: new RefusingGate("reload"));
		await using DeviceSessionLease lease = await rig.Client.OpenAsync(ClientRig.Target, cancellationToken: Ct);
		_ = await lease.Session.SendCommandAsync("uname -r", null, Ct);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => lease.Session.SendCommandAsync("reload", null, Ct));

		// Assert
		Assert.Equal(DeviceStateImpact.Unknown, refusal.DeviceStateImpact);
		Assert.Equal(COMMANDS_RAN, refusal.Message);
	}

	/// <summary>
	/// Verifies that the note belongs to one session: a command that ran on one session says nothing of another, even when both share the gate that refuses, so the refusal on the session that ran nothing keeps the impact
	/// <see cref="DeviceStateImpact.None"/> and the one on the session that ran a command reports <see cref="DeviceStateImpact.Unknown"/>.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_OnTwoSessionsOfOneGate_NotesTheCommandsOfEachSessionAlone()
	{
		// Arrange
		RefusingGate gate = new("reload");
		CiscoIosScript busyDevice = new("router-a", startPrivileged: true);
		busyDevice.ShowOutputs["show clock"] = ["12:00:00 UTC"];
		CiscoIosScript idleDevice = new("router-b", startPrivileged: true);
		await using DeviceSession busy = await TestSessions.OpenAsync(busyDevice.Attach(_time), TestSessions.Options("cisco_ios", _time, writeGate: gate));
		await using DeviceSession idle = await TestSessions.OpenAsync(idleDevice.Attach(_time), TestSessions.Options("cisco_ios", _time, writeGate: gate));
		_ = await busy.SendCommandAsync("show clock", null, Ct);

		// Act
		DeviceUnsupportedException fromIdle = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => idle.SendCommandAsync("reload", null, Ct));
		DeviceUnsupportedException fromBusy = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => busy.SendCommandAsync("reload", null, Ct));

		// Assert
		Assert.Equal(DeviceStateImpact.None, fromIdle.DeviceStateImpact);
		Assert.Equal(NOTHING_WRITTEN, fromIdle.Message);
		Assert.Equal(DeviceStateImpact.Unknown, fromBusy.DeviceStateImpact);
		Assert.Equal(COMMANDS_RAN, fromBusy.Message);
	}

	/// <summary>
	/// Verifies that two caller-defined operations that run at the same time do not share a note: the one whose first command is refused keeps the impact <see cref="DeviceStateImpact.None"/> while the other, which ran a command, reports
	/// <see cref="DeviceStateImpact.Unknown"/> for the later command that is refused.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ExecuteAsync_OnTwoCallsAtOnce_NotesTheCommandsOfEachCallAlone()
	{
		// Arrange
		using ClientRig rig = new(static options => options.MaxConcurrentSessionsPerDevice = 2, writeGate: new RefusingGate("reload"));
		TaskCompletionSource ranFirst = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Task<CommandResult> busy = rig.Client.ExecuteAsync(
			ClientRig.Target,
			async (session, token) =>
			{
				_ = await session.SendCommandAsync("uname -r", null, token);
				ranFirst.SetResult();
				await release.Task.WaitAsync(TimeSpan.FromSeconds(5), token);
				return await session.SendCommandAsync("reload", null, token);
			},
			Ct);
		await ranFirst.Task.WaitAsync(TimeSpan.FromSeconds(5), Ct);

		// Act
		DeviceUnsupportedException fromIdle = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.ExecuteAsync(ClientRig.Target, (session, token) => session.SendCommandAsync("reload", null, token), Ct));
		release.SetResult();
		DeviceUnsupportedException fromBusy = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => busy);

		// Assert
		Assert.Equal(DeviceStateImpact.None, fromIdle.DeviceStateImpact);
		Assert.Equal(NOTHING_WRITTEN, fromIdle.Message);
		Assert.Equal(DeviceStateImpact.Unknown, fromBusy.DeviceStateImpact);
		Assert.Equal(COMMANDS_RAN, fromBusy.Message);
	}

	/// <summary>
	/// Verifies, for every entry that hands one write to the gate, that a write that the gate refuses first on its session keeps the impact <see cref="DeviceStateImpact.None"/> and the text of a write: no command of the caller ran
	/// before it, and only the refusal of a command that follows a command that ran says that earlier commands ran.
	/// </summary>
	/// <param name="member">The member that hands the write over: the command that enters configuration mode, the save, a raw write, a commit (with a comment, and built by a driver), or a single command that a client sends.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("EnterConfigModeAsync")]
	[InlineData("SaveConfigAsync")]
	[InlineData("WriteAsync")]
	[InlineData("CommitAsync")]
	[InlineData("CommitWithAsync")]
	[InlineData("SendCommandAsync")]
	public async Task AnEntryThatHandsOneWriteToTheGate_WhenTheGateRefusesIt_KeepsNoneAndTheTextOfAWrite(string member)
	{
		// Arrange and act
		DeviceUnsupportedException refusal = await RefuseAsync(member);

		// Assert
		Assert.Equal(DeviceStateImpact.None, refusal.DeviceStateImpact);
		Assert.Equal(NOTHING_WRITTEN, refusal.Message);
	}

	private async Task<DeviceUnsupportedException> RefuseAsync(string member)
	{
		if (member == "SendCommandAsync")
		{
			using ClientRig rig = new(writeGate: new DenyingGate());
			return await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandAsync(ClientRig.Target, "uname -r", cancellationToken: Ct));
		}

		CiscoIosScript device = new("router", startPrivileged: true);
		await using DeviceSession session = await TestSessions.OpenAsync(device.Attach(_time), TestSessions.Options("cisco_ios", _time, writeGate: new DenyingGate()));
		Func<Task> write = member switch
		{
			"EnterConfigModeAsync" => () => session.EnterConfigModeAsync("configure terminal", Ct),
			"SaveConfigAsync" => () => session.SaveConfigAsync(null, null, null, Ct),
			"WriteAsync" => () => session.WriteAsync("show clock\n", Ct),
			"CommitAsync" => () => session.CommitAsync("ticket 42", Ct),
			"CommitWithAsync" => () => session.CommitWithAsync(static (_, _) => ValueTask.FromResult(string.Empty), "ticket 42", null, Ct),
			_ => throw new ArgumentOutOfRangeException(nameof(member), member, "No call for this member."),
		};
		return await Assert.ThrowsAsync<DeviceUnsupportedException>(write);
	}

	/// <summary>
	/// Verifies that a refusal of the whole configuration list, before a line is written, keeps the impact <see cref="DeviceStateImpact.None"/> and the text of a write.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WhenTheWholeListIsRefused_KeepsNoneAndTheTextOfAWrite()
	{
		// Arrange
		WholeListRefusingGate gate = new();
		CiscoIosScript device = new("router", startPrivileged: true);
		await using DeviceSession session = await TestSessions.OpenAsync(device.Attach(_time), TestSessions.Options("cisco_ios", _time, writeGate: gate));

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendConfigAsync(["hostname lab1", "reload"], null, Ct));

		// Assert
		Assert.Equal(DeviceStateImpact.None, refusal.DeviceStateImpact);
		Assert.Equal(NOTHING_WRITTEN, refusal.Message);
		Assert.Equal(0, session.ConfigLinesSent);
	}

	/// <summary>A gate that refuses a request that holds more than one write, which is the whole list of a send, and allows a single write.</summary>
	private sealed class WholeListRefusingGate : ISessionWriteGate
	{
		/// <inheritdoc/>
		public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken) =>
			ValueTask.FromResult(request.Writes.Count > 1 ? CommandPolicyDecision.Deny(DENIED_CODE) : CommandPolicyDecision.Allow());
	}

	/// <summary>
	/// Verifies that the last guard, refusing the first line, keeps the impact <see cref="DeviceStateImpact.None"/> and the text of a write: nothing of the send was written.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WhenTheLastGuardRefusesTheFirstLine_KeepsNoneAndTheTextOfAWrite()
	{
		// Arrange
		(DeviceSession session, CiscoIosScript device) = await OpenAsync("cisco_ios", new CiscoIosScript("router", startPrivileged: true), script => script.Attach(_time), "hostname lab1");
		await using DeviceSession scope = session;

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendConfigAsync(["hostname lab1", "description uplink"], null, Ct));

		// Assert
		Assert.Equal(DeviceStateImpact.None, refusal.DeviceStateImpact);
		Assert.Equal(NOTHING_WRITTEN, refusal.Message);
		Assert.Empty(device.AppliedConfig);
	}

	/// <summary>
	/// Verifies that a refused first line that looks like a commit keeps the impact <see cref="DeviceStateImpact.None"/> and the text of a write too.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WhenTheLastGuardRefusesACommitLookingFirstLine_KeepsNoneAndTheTextOfAWrite()
	{
		// Arrange
		(DeviceSession session, XrScript device) = await OpenAsync("cisco_xr", new XrScript(), script => script.Attach(_time), "commit");
		await using DeviceSession scope = session;

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendConfigAsync(["commit", "hostname lab1"], _commitAfter, Ct));

		// Assert
		Assert.Equal(DeviceStateImpact.None, refusal.DeviceStateImpact);
		Assert.Equal(NOTHING_WRITTEN, refusal.Message);
		Assert.Empty(device.Commits);
	}

	/// <summary>
	/// Verifies that when the lines before a refused line stay on the device (a platform that keeps what it accepted, and no discard), the refusal keeps the impact <see cref="DeviceStateImpact.Changed"/> and the text that says that the
	/// change may be partly applied.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WhenTheLinesBeforeTheRefusedLineStay_KeepsChangedAndThePartlyAppliedText()
	{
		// Arrange
		(DeviceSession session, CiscoIosScript device) = await OpenAsync("cisco_ios", new CiscoIosScript("router", startPrivileged: true), script => script.Attach(_time), "description uplink");
		await using DeviceSession scope = session;

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendConfigAsync(["hostname lab1", "description uplink"], null, Ct));

		// Assert
		Assert.Equal(DeviceStateImpact.Changed, refusal.DeviceStateImpact);
		Assert.Equal(PARTLY_APPLIED, refusal.Message);
		Assert.Equal(["hostname lab1"], device.AppliedConfig);
	}

	/// <summary>
	/// Verifies that a refused line that looks like a commit, on a platform whose lines before it stay, is still <see cref="DeviceStateImpact.Changed"/> with the partly applied text: the refusal changes nothing about those lines.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WhenTheLinesBeforeARefusedCommitLookingLineStay_KeepsChangedAndThePartlyAppliedText()
	{
		// Arrange
		(DeviceSession session, CiscoIosScript device) = await OpenAsync("cisco_ios", new CiscoIosScript("router", startPrivileged: true), script => script.Attach(_time), "commit");
		await using DeviceSession scope = session;

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendConfigAsync(["hostname lab1", "commit"], null, Ct));

		// Assert
		Assert.Equal(DeviceStateImpact.Changed, refusal.DeviceStateImpact);
		Assert.Equal(PARTLY_APPLIED, refusal.Message);
		Assert.Equal(["hostname lab1"], device.AppliedConfig);
	}

	/// <summary>
	/// Verifies that a commit line that was written before the refused line still leaves it unknown whether the lines before the refused one are held: the earlier commit may have made them live, so the refusal keeps the impact
	/// <see cref="DeviceStateImpact.Unknown"/> and the partly applied text.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WhenACommitLineWasWrittenBeforeTheRefusedLine_KeepsUnknownAndThePartlyAppliedText()
	{
		// Arrange
		(DeviceSession session, XrScript device) = await OpenAsync("cisco_xr", new XrScript(), script => script.Attach(_time), "hostname lab2");
		await using DeviceSession scope = session;

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendConfigAsync(["hostname lab1", "commit", "hostname lab2"], _commitAfter, Ct));

		// Assert
		Assert.Equal(DeviceStateImpact.Unknown, refusal.DeviceStateImpact);
		Assert.Equal(PARTLY_APPLIED, refusal.Message);
		Assert.Equal(["commit"], device.Commits);
	}

	/// <summary>
	/// Verifies that the text of a refusal after a candidate that the session dropped when it left configuration mode says that nothing is applied too, as it does after a discard: the text follows the impact whatever took the lines back.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WhenTheCandidateIsDroppedWithTheMode_TheRefusalSaysThatNothingIsApplied()
	{
		// Arrange
		(DeviceSession session, XrScript device) = await OpenAsync("cisco_xr", new XrScript(), script => script.Attach(_time), "hostname lab2");
		await using DeviceSession scope = session;

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendConfigAsync(["hostname lab1", "hostname lab2"], _commitAfter, Ct));

		// Assert
		Assert.Equal(DeviceStateImpact.None, refusal.DeviceStateImpact);
		Assert.Equal(NOTHING_APPLIED, refusal.Message);
		Assert.Empty(device.Candidate);
	}

	#endregion

	#region The refusal as it is made

	/// <summary>
	/// Verifies the fixed text and the impact of every refusal that <see cref="SessionWriteGates.Refusal"/> makes: the text follows what was written before the refused write and what the session could tell of the device, and the
	/// reason code is the only thing in it.
	/// </summary>
	/// <param name="earlierLinesWritten">Whether lines of the same send were already written.</param>
	/// <param name="impact">What the refusal left of the device, or <see langword="null"/> for the default.</param>
	/// <param name="expectedImpact">The impact the exception reports.</param>
	/// <param name="expectedMessage">The text of the exception.</param>
	[Theory]
	[InlineData(false, null, DeviceStateImpact.None, NOTHING_WRITTEN)]
	[InlineData(false, DeviceStateImpact.None, DeviceStateImpact.None, NOTHING_WRITTEN)]
	[InlineData(true, null, DeviceStateImpact.Unknown, PARTLY_APPLIED)]
	[InlineData(true, DeviceStateImpact.Unknown, DeviceStateImpact.Unknown, PARTLY_APPLIED)]
	[InlineData(true, DeviceStateImpact.Changed, DeviceStateImpact.Changed, PARTLY_APPLIED)]
	[InlineData(true, DeviceStateImpact.None, DeviceStateImpact.None, NOTHING_APPLIED)]
	public void Refusal_FollowsWhatWasWrittenAndTheImpact(bool earlierLinesWritten, DeviceStateImpact? impact, DeviceStateImpact expectedImpact, string expectedMessage)
	{
		// Arrange
		CommandPolicyDecision denial = CommandPolicyDecision.Deny(DENIED_CODE);

		// Act
		DeviceUnsupportedException refusal = SessionWriteGates.Refusal(denial, earlierLinesWritten, impact);

		// Assert
		Assert.Equal(expectedImpact, refusal.DeviceStateImpact);
		Assert.Equal(expectedMessage, refusal.Message);
		Assert.Equal(NetTillerFailureKind.Unsupported, refusal.FailureKind);
	}

	/// <summary>
	/// Verifies the refusal of a command that follows commands that ran before it: the impact is <see cref="DeviceStateImpact.Unknown"/>, and the text names the reason code and nothing else.
	/// </summary>
	[Fact]
	public void RefusalAfterEarlierCommands_ReportsUnknownWithFixedText()
	{
		// Arrange
		CommandPolicyDecision denial = CommandPolicyDecision.Deny(DENIED_CODE);

		// Act
		DeviceUnsupportedException refusal = SessionWriteGates.RefusalAfterEarlierCommands(denial);

		// Assert
		Assert.Equal(DeviceStateImpact.Unknown, refusal.DeviceStateImpact);
		Assert.Equal(COMMANDS_RAN, refusal.Message);
		Assert.Equal(NetTillerFailureKind.Unsupported, refusal.FailureKind);
		Assert.False(refusal.IsRetriable);
	}

	/// <summary>
	/// Verifies the argument check of the refusal of a command that follows commands that ran.
	/// </summary>
	[Fact]
	public void RefusalAfterEarlierCommands_RejectsANullDenial() => Assert.Throws<ArgumentNullException>(() => SessionWriteGates.RefusalAfterEarlierCommands(null!));

	/// <summary>
	/// Verifies that a rejected send, where the device printed an error for a line that was written, counts that line when it looks for a commit, and that a send that stopped at a line that was never written does not: a line that
	/// the gate refused committed nothing.
	/// </summary>
	/// <param name="rejectedLineWritten">Whether the line at the index was written.</param>
	/// <param name="expected">Whether a commit command counts as written.</param>
	[Theory]
	[InlineData(true, true)]
	[InlineData(false, false)]
	public void RejectedSend_CommitLineSent_CountsTheLineAtTheIndexOnlyWhenItWasWritten(bool rejectedLineWritten, bool expected)
	{
		// Arrange
		RejectedSend send = new(["hostname lab1", "commit"], 1, DiscardConfirmed: true, DiscardFailed: false, RejectionCleanup.Left) { RejectedLineWritten = rejectedLineWritten };

		// Act
		bool committed = send.CommitLineSent;

		// Assert
		Assert.Equal(expected, committed);
	}

	/// <summary>
	/// Verifies that a commit line before the line at the index counts whether or not the line at the index was written.
	/// </summary>
	/// <param name="rejectedLineWritten">Whether the line at the index was written.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void RejectedSend_CommitLineSent_AlwaysCountsTheLinesBeforeTheIndex(bool rejectedLineWritten)
	{
		// Arrange
		RejectedSend send = new(["commit", "hostname lab1"], 1, DiscardConfirmed: true, DiscardFailed: false, RejectionCleanup.Left) { RejectedLineWritten = rejectedLineWritten };

		// Act
		bool committed = send.CommitLineSent;

		// Assert
		Assert.True(committed);
	}

	#endregion
}
