// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the calls the DTFx configuration activities make on <see cref="NetTillerClient"/>: a save-only and a commit-only call
/// with no lines, a push that saves, and the snapshot of a configuration. They prove the shapes the activities rely on end to end over scripted devices.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerClientConfigWiringTests : IDisposable
{
	private readonly ManualTimeProvider _time = new();

	private readonly List<IDisposable> _disposables = [];

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (IDisposable disposable in _disposables)
		{
			disposable.Dispose();
		}
	}

	/// <summary>
	/// Verifies that a save-only call (no lines, no configuration mode) saves exactly once and never enters configuration mode.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_SaveOnlyWithNoLines_SavesOnceWithoutEnteringConfigurationMode()
	{
		// Arrange
		ScriptedDeviceFarm farm = new(_time) { CiscoStartsPrivileged = true };
		ClientRig rig = new(static o => o.DeviceType = "cisco_ios", sessions: farm.Factory, time: _time);
		_disposables.Add(rig);
		ConfigOptions options = new() { EnterConfigMode = false, ExitConfigMode = false, SaveAfter = true };

		// Act
		ConfigResult result = await rig.Client.SendConfigAsync(new DeviceTarget(ClientRig.HOST), [], options, Ct);

		// Assert
		CiscoIosScript device = Assert.Single(farm.CiscoDevices);
		Assert.True(result.Saved);
		Assert.False(result.Committed);
		Assert.False(result.ErrorDetected);
		Assert.Equal(1, device.SaveCount);
		Assert.Empty(device.AppliedConfig);
		Assert.DoesNotContain("configure terminal\n", farm.Factory.Transports[0].Writes);
		Assert.DoesNotContain("end\n", farm.Factory.Transports[0].Writes);
	}

	/// <summary>
	/// Verifies that a push with <see cref="ConfigOptions.SaveAfter"/> saves exactly once inside the session, so a caller that
	/// asked for the save in the options must not save again.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithSaveAfter_AppliesTheLinesAndSavesExactlyOnce()
	{
		// Arrange
		ScriptedDeviceFarm farm = new(_time) { CiscoStartsPrivileged = true };
		ClientRig rig = new(static o => o.DeviceType = "cisco_ios", sessions: farm.Factory, time: _time);
		_disposables.Add(rig);

		// Act
		ConfigResult result = await rig.Client.SendConfigAsync(new DeviceTarget(ClientRig.HOST), ["interface Gi0/1", "description uplink"], new ConfigOptions { SaveAfter = true }, Ct);

		// Assert
		CiscoIosScript device = Assert.Single(farm.CiscoDevices);
		Assert.True(result.Saved);
		Assert.Equal(["interface Gi0/1", "description uplink"], device.AppliedConfig);
		Assert.Equal(1, device.SaveCount);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that a commit-only call is issued in configuration mode (a commit is a configuration mode command), so the
	/// session defaults apply: it enters configuration mode, commits, and reports <see cref="ConfigResult.Committed"/>. It uses
	/// Junos, whose candidate is shared, so a commit-only call is meaningful (on a session-scoped candidate such as IOS-XR the
	/// call is rejected before connecting; see <c>NetTillerClientCommitSafetyTests</c>).
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_CommitOnlyWithNoLines_CommitsInsideConfigurationModeOnce()
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport? transport = null;
		FakeDeviceSessionFactory factory = new(_ => transport = device.Attach(_time));
		ClientRig rig = new(options => options.DeviceType = "juniper_junos", sessions: factory, time: _time);
		_disposables.Add(rig);

		// Act
		ConfigResult result = await rig.Client.SendConfigAsync(new DeviceTarget(ClientRig.HOST), [], new ConfigOptions { CommitAfter = true, CommitComment = "nightly" }, Ct);

		// Assert
		Assert.True(result.Committed);
		Assert.False(result.Saved);
		Assert.Equal(["commit comment \"nightly\""], device.Commits);
		Assert.False(device.InConfig);
		Assert.NotNull(transport);
		Assert.Contains("configure\n", transport.Writes);
	}

	/// <summary>
	/// Verifies that a wrong enable secret on a platform that enters privileged mode while the session is prepared (the ASA) is an
	/// enable mode failure, not a read timeout: a probe reports it in its result (with the exception type the DTFx mapper turns
	/// into an authentication failure) and a command throws it, and neither is retriable, so the account is not locked out by retries.
	/// </summary>
	[Fact]
	public async Task TestConnectionAsync_WithAWrongPrivilegedModeSecretOnAnAsa_ReportsAnEnableModeFailure()
	{
		// Arrange
		AsaScript device = new("ciscoasa", enableSecret: "different");
		FakeDeviceSessionFactory factory = new(_ => device.Attach(_time));
		ClientRig rig = new(options =>
		{
			options.DeviceType = "cisco_asa";
			options.PrivilegedModeSecret = TestSessions.SECRET;
		}, sessions: factory, time: _time);
		_disposables.Add(rig);

		// Act
		DeviceProbeResult probe = await rig.Client.TestConnectionAsync(new DeviceTarget(ClientRig.HOST), Ct);
		DeviceModeException failure = await Assert.ThrowsAsync<DeviceModeException>(
			() => rig.Client.SendCommandAsync(new DeviceTarget(ClientRig.HOST), "show version", cancellationToken: Ct));

		// Assert
		Assert.False(probe.Connected);
		Assert.Equal(nameof(DeviceModeException), probe.ErrorKind);
		Assert.DoesNotContain(TestSessions.SECRET, probe.Error, StringComparison.Ordinal);
		Assert.Equal(DeviceModeKind.Enable, failure.Kind);
		Assert.Equal(2, factory.Connections.Count);
		Assert.False(device.Privileged);
	}

	/// <summary>
	/// Verifies that a login that stays in user mode (no enable secret is configured, so the client does not try to enter privileged mode) does not yield a
	/// snapshot: the device rejects <c>show running-config</c> there, and that rejection text must not be stored, hashed, and reported as a backup.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_WhenTheLoginIsUnprivilegedAndNoSecretIsSet_ThrowsInsteadOfSnapshottingTheRejection()
	{
		// Arrange
		ScriptedDeviceFarm farm = new(_time) { CiscoStartsPrivileged = false };
		ClientRig rig = new(static o => o.DeviceType = "cisco_ios", sessions: farm.Factory, time: _time);
		_disposables.Add(rig);

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => rig.Client.GetConfigAsync(new DeviceTarget(ClientRig.HOST), ConfigSource.Running, Ct));

		// Assert
		CiscoIosScript device = Assert.Single(farm.CiscoDevices);
		Assert.False(device.Privileged);
		Assert.DoesNotContain("Invalid input", failure.Message, StringComparison.Ordinal);
		Assert.Contains("enable secret", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the same device yields its configuration once the client enters privileged mode with the secret.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_WhenTheLoginIsUnprivilegedAndASecretIsSet_ReturnsTheConfiguration()
	{
		// Arrange
		ScriptedDeviceFarm farm = new(_time) { CiscoStartsPrivileged = false, ConfigureCisco = device => device.ShowOutputs["show running-config"] = ["hostname router", "end"] };
		ClientRig rig = new(
			static options =>
			{
				options.DeviceType = "cisco_ios";
				options.PrivilegedModeSecret = "s3cret";
			},
			sessions: farm.Factory,
			time: _time);
		_disposables.Add(rig);

		// Act
		ConfigSnapshot snapshot = await rig.Client.GetConfigAsync(new DeviceTarget(ClientRig.HOST), ConfigSource.Running, Ct);

		// Assert
		Assert.Equal("hostname router\nend", snapshot.Text);
	}
}
