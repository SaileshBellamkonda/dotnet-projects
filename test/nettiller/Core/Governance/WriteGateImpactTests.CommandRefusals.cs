// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Sessions;

namespace GoldBull.NetTiller.Core.Governance;

public sealed partial class WriteGateImpactTests
{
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

	#endregion
}
