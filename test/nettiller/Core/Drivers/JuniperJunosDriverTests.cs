// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Scripted-transcript tests of the <c>juniper_junos</c> driver that need the internals of the core: the base prompt that the session found, the privileged and configuration-mode queries of the session, and the save entry point of the session.
/// </summary>
/// <remarks>
/// The device types of the driver are opened through the driver package that the test host references, and the driver itself is read by its platform name and its type name only: its type is internal to that package. The tests of the driver that read
/// nothing of the core's internals are in the test project of the package.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class JuniperJunosDriverTests
{
	private const string BASE_PROMPT = "netops@junos1";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	#region Session preparation

	/// <summary>
	/// Verifies the session preparation: the three setup commands (screen length, completion on space, screen width) are written, as a set, after the first prompt probe and before the first
	/// command of the caller.
	/// </summary>
	[Fact]
	public async Task OpenAsync_JuniperJunos_WritesTheSetupSequence()
	{
		// Arrange
		JunosScript device = new();
		device.ShowOutputs["show version"] = ["Junos: 21.4R3-S2.3"];
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		await session.SendCommandAsync("show version", null, Ct);

		// Assert
		string[] writes = [.. transport.Writes];
		string[] setup = ["set cli complete-on-space off\n", "set cli screen-length 0\n", "set cli screen-width 511\n"];
		int firstCommand = Array.IndexOf(writes, "show version\n");
		Assert.Equal("juniper_junos", session.Driver.Platform.Name);
		Assert.Equal("\n", writes[0]);
		Assert.Equal(setup, writes.Where(static write => write.StartsWith("set cli", StringComparison.Ordinal)).Order(StringComparer.Ordinal));
		Assert.All(setup, command => Assert.InRange(Array.IndexOf(writes, command), 1, firstCommand - 1));
		Assert.Equal(BASE_PROMPT, session.BasePrompt);
	}

	/// <summary>
	/// Verifies that the device type runs the Junos driver.
	/// </summary>
	[Theory]
	[InlineData("juniper")]
	[InlineData("juniper_junos")]
	public async Task OpenAsync_JunosDeviceTypes_UseTheJunosDriver(string deviceType)
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync(deviceType, transport, _time);

		// Assert
		Assert.Equal("juniper_junos", session.Driver.Platform.Name);
		Assert.Equal("JuniperJunosDriver", session.Driver.GetType().Name);
		Assert.Equal(BASE_PROMPT, session.BasePrompt);
	}

	/// <summary>
	/// Verifies that a bare <c>%</c> shell prompt is also left with <c>cli</c>.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenLoginLandsInAShellWithABarePercentPrompt_EntersTheCli()
	{
		// Arrange
		JunosScript device = new(startInShell: true, shellPrompt: "% ");
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);

		// Assert
		Assert.Contains("cli\n", transport.Writes);
		Assert.False(device.InShell);
		Assert.Equal(BASE_PROMPT, session.BasePrompt);
	}

	#endregion

	#region Enable mode (none)

	/// <summary>
	/// Verifies that Junos has no enable mode: the session is always privileged and enable never touches the device.
	/// </summary>
	[Fact]
	public async Task EnableModeMethods_OnJunos_NeverTouchTheDevice()
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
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
	public async Task EnterAndExitConfigModeAsync_RoundTrip_UsesConfigureAndExitConfigurationMode()
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		string enterOutput = await session.EnterConfigModeAsync(null, Ct);
		bool inConfig = await session.IsInConfigModeAsync(Ct);
		await session.ExitConfigModeAsync(Ct);
		bool stillInConfig = await session.IsInConfigModeAsync(Ct);

		// Assert
		Assert.True(inConfig);
		Assert.False(stillInConfig);
		Assert.Contains("Entering configuration mode", enterOutput, StringComparison.Ordinal);
		Assert.Equal(
			["\n", "configure\n", "\n", "\n", "\n", "exit configuration-mode\n", "\n", "\n"],
			transport.Writes.Skip(writesAfterOpen));
	}

	#endregion

	#region Save and retrieval

	/// <summary>
	/// Verifies that Junos has no save command, whatever arguments are supplied (a commit persists the configuration).
	/// </summary>
	[Fact]
	public async Task SaveConfigAsync_OnJunos_ThrowsDeviceUnsupportedException()
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		Task<string> plain = session.SaveConfigAsync(cancellationToken: Ct);
		Task<string> withCommand = session.SaveConfigAsync("request system configuration save", cancellationToken: Ct);

		// Assert
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => plain);
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => withCommand);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
	}

	#endregion
}
