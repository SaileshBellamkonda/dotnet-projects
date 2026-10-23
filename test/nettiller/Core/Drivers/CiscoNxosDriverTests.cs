// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Scripted-transcript tests of the <c>cisco_nxos</c> driver.
/// </summary>
/// <remarks>
/// The expected write sequences are the product's own requirements for session setup, the line-feed normalization, the mode checks, the save, <c>enable</c>, the configuration mode, and the logout; the vendor
/// documents name the commands, not their order. The rows and methods that need the Telnet login are in <c>CiscoNxosDriverTests.Telnet.cs</c>, which waits for it.
/// The tests that read nothing of the internals of the core are in the test project of the Cisco package.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class CiscoNxosDriverTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	#region Session preparation

	/// <summary>
	/// Verifies the exact writes of NX-OS session setup: Enter, terminal width, paging, then prompt detection. The vendor documents give no order for the two terminal commands; the order is a requirement of this product.
	/// </summary>
	[Fact]
	public async Task OpenAsync_CiscoNxos_WritesTheSetupSequence()
	{
		// Arrange
		NxosScript device = new("switch", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_nxos", transport, _time);

		// Assert
		Assert.Equal("CiscoNxosDriver", session.Driver.GetType().Name);
		Assert.Equal(["\n", "terminal width 511\n", "terminal length 0\n", "\n"], transport.Writes);
		Assert.Equal("switch", session.BasePrompt);
		Assert.True(session.StripEscapeSequences);
	}

	/// <summary>
	/// Verifies that, unlike IOS, the NX-OS base prompt is not abbreviated.
	/// </summary>
	[Fact]
	public async Task OpenAsync_CiscoNxosWithLongHostname_KeepsTheFullBasePrompt()
	{
		// Arrange
		NxosScript device = new("core-distribution-sw-01", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_nxos", transport, _time);

		// Assert
		Assert.Equal("core-distribution-sw-01", session.BasePrompt);
	}

	/// <summary>
	/// Verifies that user mode (prompt ending in <c>&gt;</c>) is accepted during preparation.
	/// </summary>
	[Fact]
	public async Task OpenAsync_CiscoNxosInUserMode_SetsBasePromptFromAlternateTerminator()
	{
		// Arrange
		NxosScript device = new("edge01");
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_nxos", transport, _time);

		// Assert
		Assert.Equal("edge01", session.BasePrompt);
		Assert.False(await session.IsEnabledAsync(Ct));
	}

	/// <summary>
	/// Verifies that the device type runs the NX-OS driver.
	/// </summary>
	[Theory]
	[InlineData("cisco_nxos")]
	public async Task OpenAsync_NxosDeviceTypes_UseTheNxosDriver(string deviceType)
	{
		// Arrange
		NxosScript device = new("switch", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync(deviceType, transport, _time);

		// Assert
		Assert.Equal("CiscoNxosDriver", session.Driver.GetType().Name);
		Assert.Equal("switch", session.BasePrompt);
	}

	#endregion

	#region Line-feed normalization and ANSI

	/// <summary>
	/// Verifies NX-OS line-feed normalization: <c>\r\n</c>, <c>\r\r\n</c>, and <c>\r\r\n\r</c> become one line feed, and every
	/// remaining carriage return becomes a line feed.
	/// </summary>
	[Theory]
	[InlineData("a\r\nb", "a\nb")]
	[InlineData("a\r\r\nb", "a\nb")]
	[InlineData("a\r\r\n\rb", "a\nb")]
	[InlineData("a\rb", "a\nb")]
	[InlineData("a\n\rb", "a\n\nb")]
	[InlineData("plain", "plain")]
	[InlineData("", "")]
	public async Task ReplaceLineEnds_WithNxosSequences_ReturnsSingleLineFeeds(string text, string expected)
	{
		// Arrange
		NxosScript device = new("switch", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_nxos", transport, _time);

		// Act
		string normalized = session.ReplaceLineEnds(text);

		// Assert
		Assert.Equal(expected, normalized);
	}

	/// <summary>
	/// Verifies that the NX-OS normalization differs from the IOS one for <c>\r\r\n\r</c>, which NX-OS 9K switches produce.
	/// </summary>
	[Fact]
	public async Task ReplaceLineEnds_WithTripleSequence_DiffersFromIos()
	{
		// Arrange
		ScriptedDeviceTransport nxosTransport = new NxosScript("switch", startPrivileged: true).Attach(_time);
		ScriptedDeviceTransport iosTransport = new CiscoIosScript("router", startPrivileged: true).Attach(_time);
		await using DeviceSession nxos = await TestSessions.OpenAsync("cisco_nxos", nxosTransport, _time);
		await using DeviceSession ios = await TestSessions.OpenAsync("cisco_ios", iosTransport, _time);

		// Act
		string nxosResult = nxos.ReplaceLineEnds("a\r\r\n\rb");
		string iosResult = ios.ReplaceLineEnds("a\r\r\n\rb");

		// Assert
		Assert.Equal("a\nb", nxosResult);
		Assert.Equal("a\n\nb", iosResult);
	}

	#endregion

	#region Modes

	/// <summary>
	/// Verifies the enable exchange: check, enable command, secret, check.
	/// </summary>
	[Fact]
	public async Task EnableAsync_FromUserMode_SendsEnableCommandThenSecret()
	{
		// Arrange
		NxosScript device = new("switch");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_nxos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		await session.EnableAsync(Ct);

		// Assert
		Assert.Equal(["\n", "enable\n", "s3cret\n", "\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.True(device.Privileged);
	}

	/// <summary>
	/// Verifies that enable in privileged mode only checks the state.
	/// </summary>
	[Fact]
	public async Task EnableAsync_WhenAlreadyPrivileged_OnlyChecksState()
	{
		// Arrange
		NxosScript device = new("switch", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_nxos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		string output = await session.EnableAsync(Ct);

		// Assert
		Assert.Equal(string.Empty, output);
		Assert.Equal(["\n"], transport.Writes.Skip(writesAfterOpen));
	}

	/// <summary>
	/// Verifies that a wrong enable secret fails with a mode exception.
	/// </summary>
	[Fact]
	public async Task EnableAsync_WithWrongSecret_ThrowsDeviceModeException()
	{
		// Arrange
		NxosScript device = new("switch", enableSecret: "different");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_nxos", transport, _time);

		// Act
		DeviceModeException exception = await Assert.ThrowsAsync<DeviceModeException>(() => session.EnableAsync(Ct));

		// Assert
		Assert.Equal(DeviceModeKind.Enable, exception.Kind);
		Assert.Equal(NetTillerFailureKind.AuthenticationFailed, exception.FailureKind);
		Assert.False(exception.IsRetriable);
		Assert.False(device.Privileged);
	}

	/// <summary>
	/// Verifies the exact writes of leaving enable mode: check, <c>disable</c>, check.
	/// </summary>
	[Fact]
	public async Task ExitEnableModeAsync_FromPrivilegedMode_ReturnsToUserMode()
	{
		// Arrange
		NxosScript device = new("switch", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_nxos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		await session.ExitEnableModeAsync(Ct);

		// Assert
		Assert.Equal(["\n", "disable\n", "\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.False(device.Privileged);
	}

	/// <summary>
	/// Verifies the configuration-mode round trip and the exact commands sent.
	/// </summary>
	[Fact]
	public async Task EnterAndExitConfigModeAsync_RoundTrip_UsesConfigureTerminalAndEnd()
	{
		// Arrange
		NxosScript device = new("switch", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_nxos", transport, _time);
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
			["\n", "configure terminal\n", "\n", "\n", "end\n", "\n"],
			transport.Writes.Skip(writesAfterOpen));
	}

	/// <summary>
	/// Verifies that a sub-mode prompt such as <c>switch(config-if)#</c> still counts as configuration mode.
	/// </summary>
	[Fact]
	public async Task IsInConfigModeAsync_InInterfaceSubMode_ReturnsTrue()
	{
		// Arrange
		NxosScript device = new("switch", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_nxos", transport, _time);
		await session.SendConfigAsync(["interface Ethernet1/1"], new ConfigOptions { ExitConfigMode = false }, Ct);

		// Act
		bool inConfig = await session.IsInConfigModeAsync(Ct);

		// Assert
		Assert.True(inConfig);
		Assert.Equal("switch(config-if)#", device.Prompt);
	}

	#endregion

	#region Save, commit, and retrieval

	/// <summary>
	/// Verifies that saving elevates privileges first, then copies the running configuration with a prompt-terminated read.
	/// </summary>
	[Fact]
	public async Task SaveConfigAsync_FromUserMode_EnablesThenCopiesRunningConfig()
	{
		// Arrange
		NxosScript device = new("switch");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_nxos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		string output = await session.SaveConfigAsync(cancellationToken: Ct);

		// Assert
		Assert.Equal(
			["\n", "enable\n", "s3cret\n", "\n", "\n", "copy running-config startup-config\n"],
			transport.Writes.Skip(writesAfterOpen));
		Assert.Contains("Copy complete.", output, StringComparison.Ordinal);
		Assert.Equal(1, device.SaveCount);
	}

	/// <summary>
	/// Verifies what a caller gets who says the device asks for a confirmation: NX-OS declares no question, so the save is the one of every caller, a prompt probe and the command, and nothing is answered.
	/// </summary>
	[Fact]
	public async Task SaveConfigAsync_WithConfirmation_SendsCommandThenEnter()
	{
		// Arrange
		NxosScript device = new("switch", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_nxos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		string output = await session.SaveConfigAsync(confirm: true, cancellationToken: Ct);

		// Assert
		Assert.Equal(["\n", "\n", "copy running-config startup-config\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.Contains("Copy complete.", output, StringComparison.Ordinal);
		Assert.Equal(1, device.SaveCount);
	}

	#endregion
}
