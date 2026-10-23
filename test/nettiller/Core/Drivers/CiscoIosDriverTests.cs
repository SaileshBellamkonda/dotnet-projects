// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Scripted-transcript tests of the <c>cisco_ios</c> and <c>cisco_xe</c> drivers.
/// </summary>
/// <remarks>
/// The expected write sequences are the product's own requirements for opening, saving, entering and leaving the modes of an IOS device, and
/// logging out; the vendor documents name the commands, not their order.
/// The tests that read nothing of the internals of the core are in the test project of the Cisco package.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class CiscoIosDriverTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	#region Session preparation

	/// <summary>
	/// Verifies the exact writes of IOS session setup: Enter, terminal width, paging, then prompt detection. The vendor documents give no order for the two terminal commands; the order is a requirement of this product.
	/// </summary>
	[Fact]
	public async Task OpenAsync_CiscoIos_WritesTheSetupSequence()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);

		// Assert
		Assert.Equal(["\n", "terminal width 511\n", "terminal length 0\n", "\n"], transport.Writes);
		Assert.Equal("router", session.BasePrompt);
	}

	/// <summary>
	/// Verifies that IOS abbreviates the base prompt to 20 characters.
	/// </summary>
	[Fact]
	public async Task OpenAsync_CiscoIosWithLongHostname_TruncatesBasePromptToTwentyCharacters()
	{
		// Arrange
		CiscoIosScript device = new("core-distribution-sw-01", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);

		// Assert
		Assert.Equal("core-distribution-sw", session.BasePrompt);
		Assert.Equal(20, session.BasePrompt.Length);
	}

	/// <summary>
	/// Verifies that IOS user mode (prompt ending in <c>&gt;</c>) is accepted during preparation.
	/// </summary>
	[Fact]
	public async Task OpenAsync_CiscoIosInUserMode_SetsBasePromptFromAlternateTerminator()
	{
		// Arrange
		CiscoIosScript device = new("edge01");
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);

		// Assert
		Assert.Equal("edge01", session.BasePrompt);
		Assert.False(await session.IsEnabledAsync(Ct));
	}

	/// <summary>
	/// Verifies that <c>cisco_xe</c> runs the IOS driver.
	/// </summary>
	[Theory]
	[InlineData("cisco_xe")]
	[InlineData("cisco_ioswlc")]
	public async Task OpenAsync_IosFamilyDeviceTypes_UseTheIosDriver(string deviceType)
	{
		// Arrange
		CiscoIosScript device = new("xe-router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync(deviceType, transport, _time);

		// Assert
		Assert.Equal("CiscoIosDriver", session.Driver.GetType().Name);
		Assert.Equal("terminal width 511\n", transport.Writes[1]);
	}

	#endregion

	#region Modes

	/// <summary>
	/// Verifies the enable exchange: check, enable command, secret.
	/// </summary>
	[Fact]
	public async Task EnableAsync_FromUserMode_SendsEnableCommandThenSecret()
	{
		// Arrange
		CiscoIosScript device = new("router");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		await session.EnableAsync(Ct);

		// Assert
		Assert.Equal(["\n", "enable\n", "s3cret\n", "\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.True(device.Privileged);
		Assert.True(await session.IsEnabledAsync(Ct));
	}

	/// <summary>
	/// Verifies that enable in privileged mode only checks the state.
	/// </summary>
	[Fact]
	public async Task EnableAsync_WhenAlreadyPrivileged_OnlyChecksState()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);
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
		CiscoIosScript device = new("router", enableSecret: "different");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);

		// Act
		DeviceModeException exception = await Assert.ThrowsAsync<DeviceModeException>(() => session.EnableAsync(Ct));

		// Assert
		Assert.Equal(DeviceModeKind.Enable, exception.Kind);
		Assert.Equal(NetTillerFailureKind.AuthenticationFailed, exception.FailureKind);
		Assert.False(exception.IsRetriable);
		Assert.False(device.Privileged);
	}

	/// <summary>
	/// Verifies leaving enable mode returns to the user prompt.
	/// </summary>
	[Fact]
	public async Task ExitEnableModeAsync_FromPrivilegedMode_ReturnsToUserMode()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);

		// Act
		await session.ExitEnableModeAsync(Ct);

		// Assert
		Assert.False(device.Privileged);
		Assert.False(await session.IsEnabledAsync(Ct));
	}

	/// <summary>
	/// Verifies the configuration-mode round trip and the exact commands sent.
	/// </summary>
	[Fact]
	public async Task EnterAndExitConfigModeAsync_RoundTrip_UsesConfigureTerminalAndEnd()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);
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

	#endregion

	#region Save and commit

	/// <summary>
	/// Verifies the confirm branch: the command is sent with a timing read and answered with Enter.
	/// </summary>
	[Fact]
	public async Task SaveConfigAsync_WithConfirmation_AnswersWithEnter()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);

		// Act
		string output = await session.SaveConfigAsync("copy running-config startup-config", confirm: true, cancellationToken: Ct);

		// Assert
		Assert.Contains("Destination filename", output, StringComparison.Ordinal);
		Assert.Contains("[OK]", output, StringComparison.Ordinal);
		Assert.Equal(1, device.SaveCount);
	}

	#endregion
}
