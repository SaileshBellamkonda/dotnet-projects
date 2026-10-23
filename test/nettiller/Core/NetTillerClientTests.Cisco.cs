// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// The part of <see cref="NetTillerClientTests"/> with the rows that run on an IOS device: the enable handling, the probe and the configuration-mode safety of the session.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class NetTillerClientTests
{
	private static readonly DeviceTarget _ciscoTarget = new(HOST, DeviceType: "cisco_ios");

	private sealed class NoEnableIosDriver() : DeviceDriver(CiscoDescriptors.Ios)
	{
		public override bool SupportsEnableMode => false;
	}

	#region SendConfigAsync

	/// <summary>
	/// Verifies that a session driven directly (which the pre-flight does not guard) still refuses a commit on a platform without a commit model, as unsupported, and still releases the session.
	/// </summary>
	[Fact]
	public async Task ExecuteAsync_WithCommitAfterOnAPlatformWithoutCommit_ThrowsUnsupportedAndDisposes()
	{
		// Arrange
		Harness h = CreateHarness();
		h.Farm.CiscoStartsPrivileged = true;

		// Act & Assert
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => h.Client.ExecuteAsync(_ciscoTarget, (session, token) => session.SendConfigAsync(["hostname x"], new ConfigOptions { CommitAfter = true }, token), Ct));
		Assert.True(h.Farm.Factory.Transports[0].Disposed);
		Assert.Equal(0, h.Leases.TrackedKeyCount);
	}

	/// <summary>
	/// Verifies that configuration lines are applied in order and the session ends outside configuration mode.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_AppliesTheConfigurationOverOneConnection()
	{
		// Arrange
		Harness h = CreateHarness();
		h.Farm.CiscoStartsPrivileged = true;

		// Act
		ConfigResult result = await h.Client.SendConfigAsync(_ciscoTarget, ["interface Gi0/1", "description uplink"], cancellationToken: Ct);

		// Assert
		Assert.False(result.ErrorDetected);
		Assert.False(result.Saved);
		Assert.Equal(["interface Gi0/1", "description uplink"], h.Farm.CiscoDevices[0].AppliedConfig);
		Assert.Single(h.Farm.Factory.Connections);
	}

	/// <summary>
	/// Verifies that <see cref="ConfigOptions.SaveAfter"/> saves exactly once: the session does it and the client does not repeat it.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithSaveAfter_SavesExactlyOnce()
	{
		// Arrange
		Harness h = CreateHarness();
		h.Farm.CiscoStartsPrivileged = true;

		// Act
		ConfigResult result = await h.Client.SendConfigAsync(_ciscoTarget, ["hostname edge01"], new ConfigOptions { SaveAfter = true }, Ct);

		// Assert
		Assert.True(result.Saved);
		Assert.Equal(1, h.Farm.CiscoDevices[0].SaveCount);
	}

	/// <summary>
	/// Verifies that a commit requested on a platform without a commit model fails as unsupported before anything is opened: no connection, no login, no device slot.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithCommitAfterOnAPlatformWithoutCommit_ThrowsUnsupportedBeforeConnecting()
	{
		// Arrange
		Harness h = CreateHarness();
		h.Farm.CiscoStartsPrivileged = true;

		// Act & Assert
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => h.Client.SendConfigAsync(_ciscoTarget, ["hostname x"], new ConfigOptions { CommitAfter = true }, Ct));
		Assert.Empty(h.Farm.Factory.Connections);
		Assert.Empty(h.Farm.Factory.Transports);
		Assert.Equal(0, h.Leases.TrackedKeyCount);
	}

	/// <summary>
	/// Verifies that a rejected configuration line fails with the device's error, leaves nothing open, and is recorded as a configuration failure without command text in the log.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheDeviceRejectsALine_ThrowsDisposesAndRecordsTheOutcome()
	{
		// Arrange
		Harness h = CreateHarness();
		h.Farm.CiscoStartsPrivileged = true;
		h.Farm.ConfigureCisco = static device => device.RejectedConfig.Add("bogus command with-a-secret");

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(() => h.Client.SendConfigAsync(
			_ciscoTarget,
			["hostname ok", "bogus command with-a-secret"],
			new ConfigOptions { ErrorPattern = "% Invalid input" },
			Ct));

		// Assert
		Assert.Equal("bogus command with-a-secret", exception.Command);
		Assert.True(h.Farm.Factory.Transports[0].Disposed);
		Assert.Equal(0, h.Leases.TrackedKeyCount);
		CapturedMeasurement failure = Assert.Single(h.Recorder.Of("nettiller.command.failures"));
		Assert.Equal("config", failure.Tags["outcome"]);
		Assert.DoesNotContain("with-a-secret", h.Logger.AllText, StringComparison.Ordinal);
	}

	#endregion

	#region Enable handling

	/// <summary>
	/// Verifies that an enable secret makes the client enter privileged mode before running the command.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithASecret_EntersEnableModeFirst()
	{
		// Arrange
		Harness h = CreateHarness(o => o.PrivilegedModeSecret = TestSessions.SECRET);
		h.Farm.ConfigureCisco = static device => device.ShowOutputs["show version"] = ["Cisco IOS Software"];

		// Act
		CommandResult result = await h.Client.SendCommandAsync(_ciscoTarget, "show version", cancellationToken: Ct);

		// Assert
		Assert.True(h.Farm.CiscoDevices[0].Privileged);
		Assert.Contains("Cisco IOS Software", result.Output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that without a secret the client does not try to enter enable mode.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithoutASecret_DoesNotEnterEnableMode()
	{
		// Arrange
		Harness h = CreateHarness();
		h.Farm.ConfigureCisco = static device => device.ShowOutputs["show version"] = ["Cisco IOS Software"];

		// Act
		await h.Client.SendCommandAsync(_ciscoTarget, "show version", cancellationToken: Ct);

		// Assert
		Assert.False(h.Farm.CiscoDevices[0].Privileged);
		Assert.DoesNotContain("enable\n", h.Farm.Factory.Transports[0].Writes);
	}

	/// <summary>
	/// Verifies that a device already in privileged mode is not asked to enable again.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithASecretOnAnAlreadyPrivilegedDevice_DoesNotSendEnable()
	{
		// Arrange
		Harness h = CreateHarness(o => o.PrivilegedModeSecret = TestSessions.SECRET);
		h.Farm.CiscoStartsPrivileged = true;

		// Act
		await h.Client.SendCommandAsync(_ciscoTarget, "show clock", cancellationToken: Ct);

		// Assert
		Assert.DoesNotContain("enable\n", h.Farm.Factory.Transports[0].Writes);
	}

	/// <summary>
	/// Verifies that a wrong enable secret fails the operation with a mode error and releases the session.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithAWrongSecret_ThrowsDeviceModeExceptionAndDisposes()
	{
		// Arrange
		Harness h = CreateHarness(o => o.PrivilegedModeSecret = "wrong-secret");

		// Act & Assert
		DeviceModeException exception = await Assert.ThrowsAsync<DeviceModeException>(() => h.Client.SendCommandAsync(_ciscoTarget, "show version", cancellationToken: Ct));
		Assert.DoesNotContain("wrong-secret", exception.Message, StringComparison.Ordinal);
		Assert.True(h.Farm.Factory.Transports[0].Disposed);
		Assert.Equal("mode", Assert.Single(h.Recorder.Of("nettiller.command.failures")).Tags["outcome"]);
	}

	/// <summary>
	/// Verifies that a driver without an enable mode is never asked to enable, even when a secret is configured.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithASecretOnADriverWithoutEnableMode_DoesNotEnable()
	{
		// Arrange
		Harness h = CreateHarness(o => o.PrivilegedModeSecret = TestSessions.SECRET, registry: AllDrivers.Registry.ToBuilder().Add("no_enable_ios", static () => new NoEnableIosDriver()).Build());
		h.Farm.CiscoStartsPrivileged = true;

		// Act
		await h.Client.SendCommandAsync(new DeviceTarget(HOST, DeviceType: "no_enable_ios"), "show clock", cancellationToken: Ct);

		// Assert
		Assert.DoesNotContain("enable\n", h.Farm.Factory.Transports[0].Writes);
	}

	/// <summary>
	/// Verifies that <see cref="INetTillerClient.ExecuteAsync{T}"/> is privileged too, so multi-step flows behave like the single operations.
	/// </summary>
	[Fact]
	public async Task ExecuteAsync_WithASecret_EntersEnableModeBeforeTheOperation()
	{
		// Arrange
		Harness h = CreateHarness(o => o.PrivilegedModeSecret = TestSessions.SECRET);

		// Act
		bool privilegedInside = await h.Client.ExecuteAsync(_ciscoTarget, (session, _) => Task.FromResult(h.Farm.CiscoDevices[0].Privileged), Ct);

		// Assert
		Assert.True(privilegedInside);
	}

	#endregion

	#region TestConnectionAsync

	/// <summary>
	/// Verifies that a successful probe reports the prompt, the target, and connection details, and does not enter enable mode.
	/// </summary>
	[Fact]
	public async Task TestConnectionAsync_OnASuccessfulConnection_ReportsPromptAndDoesNotEnable()
	{
		// Arrange
		Harness h = CreateHarness(o => o.PrivilegedModeSecret = TestSessions.SECRET);

		// Act
		DeviceProbeResult result = await h.Client.TestConnectionAsync(_ciscoTarget, Ct);

		// Assert
		Assert.True(result.Connected);
		Assert.Equal(HOST, result.Host);
		Assert.Equal(22, result.Port);
		Assert.Equal("cisco_ios", result.DeviceType);
		Assert.Equal("router>", result.Prompt);
		Assert.Null(result.Error);
		Assert.Null(result.ErrorKind);
		Assert.False(h.Farm.CiscoDevices[0].Privileged);
		Assert.True(h.Farm.Factory.Transports[0].Disposed);
		Assert.Equal(0, h.Leases.TrackedKeyCount);
	}

	#endregion

	#region Failure messages

	/// <summary>
	/// Verifies that a configuration line whose echo never arrives times out without the line in the message (lines can hold secrets), while the partial output is still attached.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheEchoNeverArrives_TimesOutWithoutTheCommandText()
	{
		// Arrange
		Harness h = CreateHarness();
		h.Farm.CiscoStartsPrivileged = true;

		// Act
		DeviceReadTimeoutException exception = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => h.Client.ExecuteAsync(
			_ciscoTarget,
			async (session, token) =>
			{
				await session.EnterConfigModeAsync(cancellationToken: token);
				h.Farm.Factory.Transports[0].Responder = _ => [];
				return await session.SendConfigAsync(["username admin secret S3CR3T-VALUE"], new ConfigOptions { EnterConfigMode = false, ExitConfigMode = false }, token);
			},
			Ct));

		// Assert
		Assert.DoesNotContain("S3CR3T-VALUE", exception.Message, StringComparison.Ordinal);
		Assert.Null(exception.InnerException);
		Assert.DoesNotContain("S3CR3T-VALUE", h.Logger.AllText, StringComparison.Ordinal);
	}

	#endregion
}
