// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

public sealed partial class NetTillerClientCommitSafetyTests
{
	#region What stays allowed

	/// <summary>
	/// Verifies that lines with a commit run and commit on a commit-model platform.
	/// </summary>
	/// <param name="deviceType">The commit-model device type.</param>
	/// <param name="line">A configuration line the scripted device accepts.</param>
	[Theory]
	[InlineData("cisco_xr", "description uplink")]
	[InlineData("juniper_junos", "set system ntp server 10.0.0.1")]
	[InlineData("paloalto_panos", "set deviceconfig system hostname fw1")]
	[InlineData("vyos", "set system time-zone UTC")]
	[InlineData("huawei_vrpv8", "description uplink")]
	[InlineData("nokia_srl", "set / interface ethernet-1/1 admin-state disable")]
	public async Task SendConfigAsync_WithLinesAndCommitAfter_CommitsOnce(string deviceType, string line)
	{
		// Arrange
		Harness h = HarnessFor(deviceType, out Func<IReadOnlyList<string>> commits);

		// Act
		ConfigResult result = await h.Client.SendConfigAsync(new DeviceTarget(HOST), [line], new ConfigOptions { CommitAfter = true }, Ct);

		// Assert
		Assert.True(result.Committed);
		Assert.Single(commits());
		Assert.Single(h.Factory.Connections);
		Assert.Equal(0, h.TrackedDeviceCount);
	}

	/// <summary>
	/// Verifies that deliberate staging on a shared candidate (Junos) stays allowed: the change is neither committed nor lost, it stays
	/// pending in the candidate after the one-shot session ends.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_StagingOnJunos_LeavesTheChangePending()
	{
		// Arrange
		JunosScript device = new();
		Harness h = CreateHarness("juniper_junos", _ => device.Attach(_time));

		// Act
		ConfigResult result = await h.Client.SendConfigAsync(new DeviceTarget(HOST), _lines, new ConfigOptions { ExitConfigMode = false }, Ct);

		// Assert
		Assert.False(result.Committed);
		Assert.Empty(device.Commits);
		Assert.Contains("set system ntp server 10.0.0.1", device.Pending, StringComparer.Ordinal);
	}

	/// <summary>
	/// Verifies that a commit-only call on a shared candidate (Junos) is valid: it commits what is pending.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_CommitOnlyOnJunos_CommitsThePendingCandidate()
	{
		// Arrange
		JunosScript device = new();
		Harness h = CreateHarness("juniper_junos", _ => device.Attach(_time));
		await h.Client.SendConfigAsync(new DeviceTarget(HOST), _lines, new ConfigOptions { ExitConfigMode = false }, Ct);

		// Act
		ConfigResult result = await h.Client.SendConfigAsync(new DeviceTarget(HOST), [], new ConfigOptions { CommitAfter = true }, Ct);

		// Assert
		Assert.True(result.Committed);
		Assert.Equal(["commit"], device.Commits);
		Assert.Contains("set system ntp server 10.0.0.1", device.Running, StringComparer.Ordinal);
	}

	/// <summary>
	/// Verifies that a save-only call is not guarded on the commit-model platforms that can save: it has no change to lose.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_SaveOnlyOnVyos_Saves()
	{
		// Arrange
		VyosScript device = new();
		Harness h = CreateHarness("vyos", _ => device.Attach(_time));

		// Act
		ConfigResult result = await h.Client.SendConfigAsync(new DeviceTarget(HOST), [], new ConfigOptions { EnterConfigMode = false, ExitConfigMode = false, SaveAfter = true }, Ct);

		// Assert
		Assert.True(result.Saved);
		Assert.Equal(1, device.SaveCount);
		Assert.Empty(device.Commits);
	}

	/// <summary>
	/// Verifies that a save-only call is not guarded on SR Linux either: the save needs no candidate, and a session that only saves stays in running mode.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_SaveOnlyOnNokiaSrl_Saves()
	{
		// Arrange
		NokiaSrlScript device = new();
		Harness h = CreateHarness("nokia_srl", _ => device.Attach(_time));

		// Act
		ConfigResult result = await h.Client.SendConfigAsync(new DeviceTarget(HOST), [], new ConfigOptions { EnterConfigMode = false, ExitConfigMode = false, SaveAfter = true }, Ct);

		// Assert
		Assert.True(result.Saved);
		Assert.Equal(1, device.SaveCount);
		Assert.Empty(device.Commits);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that platforms without a commit model are not guarded at all: the default options send and leave without any guard.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_OnAPlatformWithoutACommitModel_IsNotGuarded()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		Harness h = CreateHarness("cisco_ios", _ => device.Attach(_time));

		// Act
		ConfigResult result = await h.Client.SendConfigAsync(new DeviceTarget(HOST), ["interface Gi0/1", "description uplink"], cancellationToken: Ct);

		// Assert
		Assert.False(result.Committed);
		Assert.Equal(["interface Gi0/1", "description uplink"], device.AppliedConfig);
	}

	#endregion

	#region Commit outcome unknown

	/// <summary>
	/// Verifies that a commit that the device never confirms surfaces from the client as the unknown-outcome exception, records the bounded
	/// <c>commit_unknown</c> outcome, honors the commit timeout, and releases the session and the slot.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheCommitIsNeverConfirmed_ThrowsCommitOutcomeUnknownAndRecordsTheOutcome()
	{
		// Arrange
		XrScript device = new();
		Harness h = CreateHarness("cisco_xr", _ =>
		{
			ScriptedDeviceTransport transport = device.Attach(_time);
			transport.OnRegex("^commit.*", static match => [new ScriptChunk(match.Value + "\r\n")]);
			return transport;
		});
		TimeSpan before = _time.Elapsed;

		// Act
		await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(
			() => h.Client.SendConfigAsync(new DeviceTarget(HOST), ["description uplink"], new ConfigOptions { CommitAfter = true, CommitTimeout = TimeSpan.FromSeconds(40) }, Ct));
		TimeSpan waited = _time.Elapsed - before;

		// Assert
		Assert.True(waited >= TimeSpan.FromSeconds(40) && waited < TimeSpan.FromSeconds(70), $"Waited {waited}.");
		ObservedMeasurement failure = Assert.Single(h.Rig.Observation.Of("nettiller.command.failures"));
		Assert.Equal("commit_unknown", failure.Tags["outcome"]);
		Assert.True(h.Factory.Transports[0].Disposed);
		Assert.Equal(0, h.TrackedDeviceCount);
		Assert.Empty(device.Commits);
	}

	#endregion
}
