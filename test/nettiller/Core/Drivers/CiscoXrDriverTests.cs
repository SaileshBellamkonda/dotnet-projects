// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Scripted-transcript tests of the <c>cisco_xr</c> driver and its commit model that need the internals of the core: the driver and the base prompt that the session found, the privileged-mode entry points that the driver never lets touch the device, the entry points of the session for the configuration mode and the save, and the commit whose comment holds a hash.
/// </summary>
/// <remarks>
/// The tests of the driver that read nothing of the internals of the core are in the test project of the Cisco package.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class CiscoXrDriverTests
{
	private const string PROMPT_PREFIX = "RP/0/RP0/CPU0:";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	#region Session preparation

	/// <summary>
	/// Verifies the exact writes of IOS XR session setup: Enter, terminal width, paging, then prompt detection. The vendor documents give no order for the two terminal commands; the order is a requirement of this product.
	/// </summary>
	[Fact]
	public async Task OpenAsync_CiscoXr_WritesTheSetupSequence()
	{
		// Arrange
		XrScript device = new("router");
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);

		// Assert
		Assert.Equal("CiscoXrDriver", session.Driver.GetType().Name);
		Assert.Equal(["\n", "terminal width 511\n", "terminal length 0\n", "\n"], transport.Writes);
		Assert.Equal("RP/0/RP0/CPU0:router", session.BasePrompt);
	}

	/// <summary>
	/// Verifies that IOS XR keeps a long host name whole as the base prompt, and that the configuration prompt is still recognised with it.
	/// </summary>
	[Fact]
	public async Task OpenAsync_CiscoXrWithLongHostname_KeepsTheBasePromptWhole()
	{
		// Arrange
		XrScript device = new("core-router-with-a-much-longer-made-up-name");
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);
		_ = await session.SendConfigAsync(["hostname lab"], new ConfigOptions { CommitAfter = true }, Ct);

		// Assert
		Assert.Equal(PROMPT_PREFIX + device.Hostname, session.BasePrompt);
		Assert.Equal(["commit"], device.Commits);
	}

	/// <summary>
	/// Verifies that the device type runs the IOS XR driver.
	/// </summary>
	[Theory]
	[InlineData("cisco_xr")]
	public async Task OpenAsync_XrDeviceTypes_UseTheXrDriver(string deviceType)
	{
		// Arrange
		XrScript device = new("router");
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync(deviceType, transport, _time);

		// Assert
		Assert.Equal("CiscoXrDriver", session.Driver.GetType().Name);
		Assert.Equal("RP/0/RP0/CPU0:router", session.BasePrompt);
	}

	#endregion

	#region Enable mode (none)

	/// <summary>
	/// Verifies that IOS XR has no enable mode: the session is always privileged and enable never touches the device.
	/// </summary>
	[Fact]
	public async Task EnableModeMethods_OnXr_NeverTouchTheDevice()
	{
		// Arrange
		XrScript device = new("router");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);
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

	#region Configuration mode

	/// <summary>
	/// Verifies the configuration-mode round trip and the exact commands sent.
	/// </summary>
	[Fact]
	public async Task EnterAndExitConfigModeAsync_RoundTrip_UsesConfigureTerminalAndEnd()
	{
		// Arrange
		XrScript device = new("router");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		await session.EnterConfigModeAsync(null, Ct);
		bool inConfig = await session.IsInConfigModeAsync(Ct);
		await session.ExitConfigModeAsync(Ct);
		bool stillInConfig = await session.IsInConfigModeAsync(Ct);

		// Assert
		Assert.True(inConfig);
		Assert.False(stillInConfig);
		Assert.Equal(
			["\n", "configure terminal\n", "\n", "\n", "\n", "end\n", "\n", "\n"],
			transport.Writes.Skip(writesAfterOpen));
	}

	/// <summary>
	/// Verifies that the admin exec prompt <c>host(admin)#</c> is not mistaken for configuration mode.
	/// </summary>
	[Fact]
	public async Task IsInConfigModeAsync_InAdminExecMode_ReturnsFalse()
	{
		// Arrange
		XrScript device = new("router");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);
		await session.WriteAsync("admin\n", Ct);
		await session.ReadUntilPatternAsync(@"\(admin\)#", cancellationToken: Ct);

		// Act
		bool inConfig = await session.IsInConfigModeAsync(Ct);

		// Assert
		Assert.True(device.InAdmin);
		Assert.False(inConfig);
	}

	/// <summary>
	/// Verifies that the admin configuration prompt <c>host(admin-config)#</c> is configuration mode.
	/// </summary>
	[Fact]
	public async Task EnterConfigModeAsync_FromAdminExecMode_EntersAdminConfiguration()
	{
		// Arrange
		XrScript device = new("router");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);
		await session.WriteAsync("admin\n", Ct);
		await session.ReadUntilPatternAsync(@"\(admin\)#", cancellationToken: Ct);

		// Act
		await session.EnterConfigModeAsync(null, Ct);

		// Assert
		Assert.True(device.InConfig);
		Assert.Equal(PROMPT_PREFIX + "router(admin-config)#", device.Prompt);
		Assert.True(await session.IsInConfigModeAsync(Ct));
	}

	#endregion

	#region Commit

	/// <summary>
	/// Verifies that a <c>#</c> in the comment (a ticket number) does not end the read at the command echo.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithHashInComment_ReadsThroughToThePrompt()
	{
		// Arrange
		XrScript device = new("router");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);

		// Act
		string output = await session.CommitAsync("CHG #123", Ct);

		// Assert
		Assert.Equal(["commit comment CHG #123"], device.Commits);
		Assert.EndsWith("(config)#", output, StringComparison.Ordinal);
		Assert.True(await session.IsInConfigModeAsync(Ct));
	}

	#endregion

	#region Save and retrieval

	/// <summary>
	/// Verifies that IOS XR has no save command, whatever arguments are supplied.
	/// </summary>
	[Fact]
	public async Task SaveConfigAsync_OnXr_ThrowsDeviceUnsupportedException()
	{
		// Arrange
		XrScript device = new("router");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		Task<string> plain = session.SaveConfigAsync(cancellationToken: Ct);
		Task<string> withCommand = session.SaveConfigAsync("copy running-config startup-config", cancellationToken: Ct);

		// Assert
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => plain);
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => withCommand);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
	}

	#endregion
}
