// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Scripted-transcript tests of the Huawei VRP drivers over SSH (<c>huawei</c>, <c>huawei_vrp</c>, and <c>huawei_vrpv8</c>) that need the internals of the core: the driver and the base prompt that the session found, the privileged, configuration-mode and
/// save entry points of the session, and the properties of the driver that the session exposes.
/// </summary>
/// <remarks>
/// The device types are opened through the driver package that the test host references, and the driver itself is read by its platform name and its type name only: its type is internal to that package. The tests of the drivers that
/// read nothing of the core's internals are in the test project of the package.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class HuaweiDriverTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	#region Session preparation

	/// <summary>
	/// Verifies the session preparation: after the login, <c>screen-length 0 temporary</c> is the first command that is written (the Enter presses that look for the prompt are not commands), and the
	/// base prompt is the system name.
	/// </summary>
	[Fact]
	public async Task OpenAsync_Huawei_WritesTheSetupSequence()
	{
		// Arrange
		HuaweiScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("huawei", transport, _time);

		// Assert
		AssertRunsTheDriver(session, "huawei", "HuaweiDriver");
		Assert.Equal(["screen-length 0 temporary\n"], transport.Writes.Where(static write => write != "\n"));
		Assert.Equal("HUAWEI", session.BasePrompt);
		Assert.True(session.StripEscapeSequences);
	}

	/// <summary>
	/// Verifies which driver serves each device type: the VRP driver (over SSH and over Telnet, the same class) or the VRPv8 driver.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="expectedPlatform">The platform name of the driver.</param>
	/// <param name="expectedDriver">The simple name of the driver class.</param>
	/// <param name="telnet">Whether the session protocol of the domain is Telnet; otherwise SSH.</param>
	[Theory]
	[InlineData("huawei", "huawei", "HuaweiDriver", false)]
	[InlineData("huawei_vrp", "huawei", "HuaweiDriver", false)]
	[InlineData("huawei_vrpv8", "huawei_vrpv8", "HuaweiVrpv8Driver", false)]
	[InlineData("huawei", "huawei", "HuaweiDriver", true)]
	[InlineData("huawei_vrp", "huawei", "HuaweiDriver", true)]
	public async Task OpenAsync_HuaweiDeviceTypes_UseTheExpectedDriver(string deviceType, string expectedPlatform, string expectedDriver, bool telnet)
	{
		// Arrange: over Telnet the session needs a login exchange first (the driver always reads a fresh user-name question, unlike SSH, where authentication already happened at the transport level).
		ArgumentNullException.ThrowIfNull(deviceType);
		HuaweiScript device = new(telnetLogin: telnet);
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync(deviceType, transport, _time, telnet ? TransportDescriptor.ForTelnetLike() : null);

		// Assert
		AssertRunsTheDriver(session, expectedPlatform, expectedDriver);
		Assert.Equal("HUAWEI", session.BasePrompt);
	}

	/// <summary>
	/// Verifies that the leading <c>HRP_M</c> (or <c>HRP_S</c>) of a hot-standby firewall prompt, and the terminators, are
	/// removed from the base prompt.
	/// </summary>
	[Theory]
	[InlineData("HRP_M")]
	[InlineData("HRP_S")]
	public async Task OpenAsync_WithHotStandbyPrompt_RemovesTheHrpPrefixFromTheBasePrompt(string prefix)
	{
		// Arrange
		HuaweiScript device = new("USG") { HaPrefix = prefix };
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("huawei", transport, _time);

		// Assert
		Assert.Equal("USG", session.BasePrompt);
	}

	#endregion

	#region Enable mode (none)

	/// <summary>
	/// Verifies that VRP has no enable mode: the session is always privileged and enable never touches the device.
	/// </summary>
	[Fact]
	public async Task EnableModeMethods_OnHuawei_NeverTouchTheDevice()
	{
		// Arrange
		HuaweiScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("huawei", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		bool enabled = await session.IsEnabledAsync(Ct);
		string enableOutput = await session.EnableAsync(Ct);
		string exitOutput = await session.ExitEnableModeAsync(Ct);

		// Assert
		Assert.True(enabled);
		Assert.Equal(string.Empty, enableOutput);
		Assert.Equal(string.Empty, exitOutput);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
	}

	#endregion

	#region System view

	/// <summary>
	/// Verifies the system-view round trip and the exact commands sent.
	/// </summary>
	[Fact]
	public async Task EnterAndExitConfigModeAsync_RoundTrip_UsesSystemViewAndReturn()
	{
		// Arrange
		HuaweiScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("huawei", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		string enterOutput = await session.EnterConfigModeAsync(null, Ct);
		bool inConfig = await session.IsInConfigModeAsync(Ct);
		await session.ExitConfigModeAsync(Ct);
		bool stillInConfig = await session.IsInConfigModeAsync(Ct);

		// Assert
		Assert.True(inConfig);
		Assert.False(stillInConfig);
		Assert.Contains("Enter system view", enterOutput, StringComparison.Ordinal);
		Assert.Equal(
			["\n", "system-view\n", "\n", "\n", "return\n", "\n"],
			transport.Writes.Skip(writesAfterOpen));
	}

	/// <summary>
	/// Verifies that user view is not configuration mode.
	/// </summary>
	[Fact]
	public async Task IsInConfigModeAsync_InUserView_ReturnsFalse()
	{
		// Arrange
		HuaweiScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("huawei", transport, _time);

		// Act
		bool inConfig = await session.IsInConfigModeAsync(Ct);

		// Assert
		Assert.False(inConfig);
	}

	/// <summary>
	/// Verifies that a sub-view prompt such as <c>[HUAWEI-GigabitEthernet0/0/1]</c> is still configuration mode and is
	/// left with <c>return</c>.
	/// </summary>
	[Fact]
	public async Task ExitConfigModeAsync_FromASubView_ReturnsToUserView()
	{
		// Arrange
		HuaweiScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("huawei", transport, _time);
		await session.SendConfigAsync(["interface GigabitEthernet0/0/1"], new ConfigOptions { ExitConfigMode = false }, Ct);

		// Act
		bool inConfig = await session.IsInConfigModeAsync(Ct);
		await session.ExitConfigModeAsync(Ct);

		// Assert
		Assert.True(inConfig);
		Assert.False(device.InSystemView);
	}

	#endregion

	#region Sending configuration lines

	/// <summary>
	/// Verifies that VRP (before VRPv8) has no commit model.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithCommitAfterOnVrp_ThrowsDeviceUnsupportedException()
	{
		// Arrange
		HuaweiScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("huawei", transport, _time);

		// Act
		Task<ConfigResult> Send() => session.SendConfigAsync(["description uplink"], new ConfigOptions { CommitAfter = true }, Ct);

		// Assert
		await Assert.ThrowsAsync<DeviceUnsupportedException>(Send);
		Assert.False(session.Driver.SupportsCommit);
		Assert.False(session.Driver.RequiresCommitToPersist);
	}

	#endregion

	#region Save

	/// <summary>
	/// Verifies that <c>save</c> answers the <c>Continue?</c> question with <c>y</c> and reads to the prompt.
	/// </summary>
	[Fact]
	public async Task SaveConfigAsync_WithConfirmation_AnswersY()
	{
		// Arrange
		HuaweiScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("huawei", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		string output = await session.SaveConfigAsync(cancellationToken: Ct);

		// Assert
		Assert.Equal(["save\n", "y\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.Contains("Continue? [Y/N]", output, StringComparison.Ordinal);
		Assert.Contains("running configuration was saved", output, StringComparison.Ordinal);
		Assert.Equal(1, device.SaveCount);
	}

	/// <summary>
	/// Verifies that the older wording <c>Are you sure to continue?[Y/N]</c> is recognized too.
	/// </summary>
	[Fact]
	public async Task SaveConfigAsync_WithLegacyConfirmationWording_AnswersY()
	{
		// Arrange
		HuaweiScript device = new() { LegacySaveWording = true };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("huawei", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		string output = await session.SaveConfigAsync(cancellationToken: Ct);

		// Assert
		Assert.Equal(["save\n", "y\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.Contains("configuration file was saved", output, StringComparison.Ordinal);
		Assert.Equal(1, device.SaveCount);
	}

	/// <summary>
	/// Verifies that a device that saves without asking is not answered: the read ends at the prompt.
	/// </summary>
	[Fact]
	public async Task SaveConfigAsync_WhenTheDeviceDoesNotAsk_DoesNotSendTheAnswer()
	{
		// Arrange
		HuaweiScript device = new() { ConfirmOnSave = false };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("huawei", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		string output = await session.SaveConfigAsync(cancellationToken: Ct);

		// Assert
		Assert.Equal(["save\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.Contains("running configuration was saved", output, StringComparison.Ordinal);
		Assert.Equal(1, device.SaveCount);
	}

	/// <summary>
	/// Verifies that without confirmation the command is read up to the prompt (which is detected first, like a normal
	/// command).
	/// </summary>
	[Fact]
	public async Task SaveConfigAsync_WithoutConfirmation_ReadsUpToThePrompt()
	{
		// Arrange
		HuaweiScript device = new() { ConfirmOnSave = false };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("huawei", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		string output = await session.SaveConfigAsync(confirm: false, cancellationToken: Ct);

		// Assert
		Assert.Equal(["\n", "save\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.EndsWith("<HUAWEI>", output, StringComparison.Ordinal);
		Assert.Equal(1, device.SaveCount);
	}

	/// <summary>
	/// Verifies that a custom confirmation response is sent.
	/// </summary>
	[Fact]
	public async Task SaveConfigAsync_WithConfirmResponse_SendsTheResponse()
	{
		// Arrange
		HuaweiScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("huawei", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		await session.SaveConfigAsync(confirmResponse: "Y", cancellationToken: Ct);

		// Assert
		Assert.Equal(["save\n", "Y\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.Equal(1, device.SaveCount);
	}

	/// <summary>
	/// Verifies that saving does not enter or leave any mode: it works from system view and stays there.
	/// </summary>
	[Fact]
	public async Task SaveConfigAsync_FromSystemView_StaysInSystemView()
	{
		// Arrange
		HuaweiScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("huawei", transport, _time);
		await session.EnterConfigModeAsync(null, Ct);
		int writesBeforeSave = transport.Writes.Count;

		// Act
		await session.SaveConfigAsync(cancellationToken: Ct);

		// Assert
		Assert.Equal(["save\n", "y\n"], transport.Writes.Skip(writesBeforeSave));
		Assert.True(device.InSystemView);
		Assert.Equal(1, device.SaveCount);
	}

	#endregion

	/// <summary>Asserts that the session runs the driver of the platform: the driver is read by its platform name and its type name only, because its type is internal to the driver package.</summary>
	/// <param name="session">The session.</param>
	/// <param name="platform">The expected platform name.</param>
	/// <param name="driverName">The expected simple name of the driver class.</param>
	private static void AssertRunsTheDriver(DeviceSession session, string platform, string driverName)
	{
		Assert.Equal(platform, session.Driver.Platform.Name);
		Assert.Equal(driverName, session.Driver.GetType().Name);
	}
}
