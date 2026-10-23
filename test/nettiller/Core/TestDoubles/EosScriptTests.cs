// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the configuration sessions of <see cref="EosScript"/>: a session that is left pending stays pending until it is committed or aborted, whatever else the user does in the meantime.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class EosScriptTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	private static ConfigOptions InSession(string name) => new() { ConfigModeCommand = "configure session " + name };

	/// <summary>
	/// Verifies that entering and leaving the plain configuration mode while a session is pending leaves the session pending: its name stays in the prompt and its lines stay held.
	/// </summary>
	[Fact]
	public async Task LeaveConfig_OfThePlainModeWhileASessionIsPending_KeepsTheSessionPending()
	{
		// Arrange
		EosScript device = new("arista1", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time);
		await session.SendConfigAsync(["vlan 100"], InSession("s1"), Ct);

		// Act
		await session.SendConfigAsync(["vlan 200"], null, Ct);

		// Assert
		Assert.Equal("s1", device.PendingSession);
		Assert.Equal("arista1(s1)#", device.Prompt);
		Assert.Equal(["vlan 100"], device.SessionLines("s1"));
		Assert.Equal(["vlan 200"], device.AppliedConfig);
	}

	/// <summary>
	/// Verifies that committing a session that was not the pending one leaves the pending one alone.
	/// </summary>
	[Fact]
	public async Task Commit_OfAnotherSession_LeavesThePendingSessionPending()
	{
		// Arrange
		EosScript device = new("arista1", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time);
		await session.SendConfigAsync(["vlan 100"], InSession("s1"), Ct);

		// Act
		await session.SendConfigAsync(["vlan 200", "commit"], InSession("s2"), Ct);

		// Assert
		Assert.Equal("s1", device.PendingSession);
		Assert.Equal(["vlan 100"], device.SessionLines("s1"));
		Assert.Equal(["vlan 200"], device.AppliedConfig);
	}

	/// <summary>
	/// Verifies that committing or aborting the pending session ends it: the prompt loses the name and the lines are gone.
	/// </summary>
	/// <param name="ending">The line that ends the session.</param>
	/// <param name="applied">Whether the lines reach the running configuration.</param>
	[Theory]
	[InlineData("commit", true)]
	[InlineData("abort", false)]
	public async Task EndOfThePendingSession_ClearsItsNameAndItsLines(string ending, bool applied)
	{
		// Arrange
		EosScript device = new("arista1", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time);
		await session.SendConfigAsync(["vlan 100"], InSession("s1"), Ct);

		string[] expected = applied ? ["vlan 100"] : [];

		// Act
		await session.SendConfigAsync([ending], InSession("s1"), Ct);

		// Assert
		Assert.Null(device.PendingSession);
		Assert.Equal("arista1#", device.Prompt);
		Assert.Empty(device.SessionLines("s1"));
		Assert.Equal(expected, device.AppliedConfig);
	}

	/// <summary>
	/// Verifies that the abort line is a configuration error outside a configuration session, as the commit line is.
	/// </summary>
	[Fact]
	public async Task Abort_OutsideAConfigurationSession_IsRejected()
	{
		// Arrange
		EosScript device = new("arista1", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync(["abort"], null, Ct));

		// Assert
		Assert.Equal("abort", exception.Command);
		Assert.Empty(device.AppliedConfig);
	}
}
