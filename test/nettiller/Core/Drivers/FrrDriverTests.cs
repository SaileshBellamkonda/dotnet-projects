// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Scripted-transcript tests of the <c>frr</c> driver (FRRouting <c>vtysh</c>) that read internals of the session which only this project sees: the base prompt, the driver of the session, the privileged-mode and configuration-mode checks and the save.
/// </summary>
/// <remarks>
/// <para>
/// The transcripts are shaped by a capture of a real <c>vtysh</c> (FRR 10.7.1, image <c>quay.io/frrouting/frr:containerlab-10.7.1</c>, 2026-10-09; see
/// <see cref="FrrScript"/>): a login banner with a complaint before the first prompt, the prompts <c>n1# </c>, <c>n1(config)# </c> and
/// <c>n1(config-if)# </c> (trailing space), and <c>terminal width 511</c> rejected as an unknown command. The driver is not a type of this project: it comes from the registry that the test kit
/// builds with the default drivers, by the key <c>frr</c>. The tests that use the public API of the session only, and the tests of the data of the platform, are in the test project of the Frr package.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FrrDriverTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	#region Session preparation

	/// <summary>
	/// Verifies the exact writes of session preparation: the session's Enter, paging off, then prompt detection, and that no terminal width command is sent
	/// (the device would answer it with <c>% Unknown command</c>).
	/// </summary>
	[Fact]
	public async Task OpenAsync_Frr_WritesPagingAndNoTerminalWidth()
	{
		// Arrange
		FrrScript device = new("n1");
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("frr", transport, _time);

		// Assert
		Assert.Equal("frr", session.Driver.Platform.Name);
		Assert.Equal(["\n", "terminal length 0\n", "\n"], transport.Writes);
		Assert.DoesNotContain(transport.Writes, write => write.Contains("terminal width", StringComparison.Ordinal));
		Assert.Equal("n1", session.BasePrompt);
	}

	/// <summary>
	/// Verifies that the login noise before the first prompt, which holds a <c>&gt;</c> (<c>ssh root@&lt;node&gt;</c>), is not taken for the prompt: the base
	/// prompt is the host name, not a banner line.
	/// </summary>
	[Fact]
	public async Task OpenAsync_FrrBannerWithAnAngleBracket_TakesTheRealPrompt()
	{
		// Arrange
		FrrScript device = new("n1");
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("frr", transport, _time);
		string prompt = await session.FindPromptAsync(cancellationToken: Ct);

		// Assert
		Assert.Contains("<node>", FrrScript.BANNER, StringComparison.Ordinal);
		Assert.Equal("n1", session.BasePrompt);
		Assert.Equal("n1#", prompt);
	}

	/// <summary>
	/// Verifies that the base prompt keeps a long host name whole: <c>vtysh</c> does not abbreviate its configuration prompt, so (unlike IOS) there is nothing to cut.
	/// </summary>
	[Fact]
	public async Task OpenAsync_FrrWithLongHostname_KeepsTheFullBasePrompt()
	{
		// Arrange
		FrrScript device = new("spine-frankfurt-rack-12-leaf-03");
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("frr", transport, _time);

		// Assert
		Assert.Equal("spine-frankfurt-rack-12-leaf-03", session.BasePrompt);
	}

	/// <summary>
	/// Verifies that the plain device type runs the FRR platform and finds the host name as the base prompt.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[InlineData("frr")]
	public async Task OpenAsync_FrrDeviceTypes_UseTheFrrDriver(string deviceType)
	{
		// Arrange
		FrrScript device = new("n1");
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync(deviceType, transport, _time);

		// Assert
		Assert.Equal("frr", session.Driver.Platform.Name);
		Assert.Equal("n1", session.BasePrompt);
	}

	/// <summary>
	/// Verifies that the device is privileged from the first prompt: the session reports enable mode without writing anything, and an enable request
	/// sends nothing.
	/// </summary>
	[Fact]
	public async Task EnableAsync_OnFrr_SendsNothing()
	{
		// Arrange
		FrrScript device = new("n1");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("frr", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		bool enabled = await session.IsEnabledAsync(Ct);
		string output = await session.EnableAsync(Ct);

		// Assert
		Assert.True(enabled);
		Assert.Equal(string.Empty, output);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
	}

	#endregion

	#region Modes

	/// <summary>
	/// Verifies the configuration-mode round trip, the prompts it passes through, and the exact commands sent.
	/// </summary>
	[Fact]
	public async Task EnterAndExitConfigModeAsync_RoundTrip_UsesConfigureTerminalAndEnd()
	{
		// Arrange
		FrrScript device = new("n1");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("frr", transport, _time);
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
	/// Verifies that an interface sub-mode prompt (<c>n1(config-if)# </c>) still counts as configuration mode.
	/// </summary>
	[Fact]
	public async Task IsInConfigModeAsync_InAnInterfaceSubMode_IsTrue()
	{
		// Arrange
		FrrScript device = new("n1");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("frr", transport, _time);
		_ = await session.SendConfigAsync(["interface eth1"], new ConfigOptions { ExitConfigMode = false }, Ct);

		// Act
		bool inConfig = await session.IsInConfigModeAsync(Ct);

		// Assert
		Assert.Equal("n1(config-if)# ", device.Prompt);
		Assert.True(inConfig);
	}

	#endregion

	#region Save

	/// <summary>
	/// Verifies that saving sends <c>write memory</c> (no enable exchange, no confirmation) and returns the device text.
	/// </summary>
	[Fact]
	public async Task SaveConfigAsync_SendsWriteMemory()
	{
		// Arrange
		FrrScript device = new("n1");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("frr", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		string output = await session.SaveConfigAsync(cancellationToken: Ct);

		// Assert
		Assert.Contains("write memory\n", transport.Writes.Skip(writesAfterOpen));
		Assert.DoesNotContain(transport.Writes, write => write.StartsWith("copy ", StringComparison.Ordinal));
		Assert.Contains("Configuration saved to /etc/frr/zebra.conf", output, StringComparison.Ordinal);
		Assert.Equal(1, device.SaveCount);
	}

	#endregion
}
