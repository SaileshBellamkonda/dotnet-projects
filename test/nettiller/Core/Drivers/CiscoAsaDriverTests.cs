// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Scripted-transcript tests of the <c>cisco_asa</c> driver, including multiple contexts.
/// </summary>
/// <remarks>
/// The expected write sequences are the commands of the ASA CLI for session preparation with the enable and the login paths, the base prompt in every context, configuration, save, and logout. The
/// lone carriage return of the line-feed normalization is tested in <c>CiscoAsaPlatformTests</c>.
/// The tests that read nothing of the internals of the core are in the test project of the Cisco package.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class CiscoAsaDriverTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	#region Session preparation

	/// <summary>
	/// Verifies that a device that rejects <c>terminal width</c> still opens (the error text is not an exception).
	/// </summary>
	[Fact]
	public async Task OpenAsync_CiscoAsaWhenTerminalWidthIsRejected_StillOpens()
	{
		// Arrange
		AsaScript device = new("ciscoasa", startPrivileged: true) { RejectTerminalWidth = true };
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_asa", transport, _time);

		// Assert
		Assert.Equal("ciscoasa", session.BasePrompt);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that the plain and <c>_ssh</c> device types run the ASA driver.
	/// </summary>
	[Theory]
	[InlineData("cisco_asa")]
	public async Task OpenAsync_AsaDeviceTypes_UseTheAsaDriver(string deviceType)
	{
		// Arrange
		AsaScript device = new("ciscoasa", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync(deviceType, transport, _time);

		// Assert
		Assert.Equal("CiscoAsaDriver", session.Driver.GetType().Name);
	}

	#endregion

	#region Modes

	/// <summary>
	/// Verifies that leaving enable mode returns to the user prompt.
	/// </summary>
	[Fact]
	public async Task ExitEnableModeAsync_FromPrivilegedMode_ReturnsToUserMode()
	{
		// Arrange
		AsaScript device = new("ciscoasa", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_asa", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		await session.ExitEnableModeAsync(Ct);

		// Assert
		Assert.Equal(["\n", "disable\n", "\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.False(device.Privileged);
	}

	/// <summary>
	/// Verifies that enable ends at the <c>#</c> read (the ASA enable pattern) instead of a final state check.
	/// </summary>
	[Fact]
	public async Task EnableAsync_FromUserMode_ReadsThePrivilegedPromptWithoutAFinalCheck()
	{
		// Arrange
		AsaScript device = new("ciscoasa", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_asa", transport, _time);
		await session.ExitEnableModeAsync(Ct);
		int writesBeforeEnable = transport.Writes.Count;

		// Act
		await session.EnableAsync(Ct);

		// Assert
		Assert.Equal(["\n", "enable\n", "s3cret\n"], transport.Writes.Skip(writesBeforeEnable));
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
		AsaScript device = new("ciscoasa", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_asa", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		string output = await session.EnableAsync(Ct);

		// Assert
		Assert.Equal(string.Empty, output);
		Assert.Equal(["\n"], transport.Writes.Skip(writesAfterOpen));
	}

	/// <summary>
	/// Verifies the configuration-mode round trip and the exact commands sent.
	/// </summary>
	[Fact]
	public async Task EnterAndExitConfigModeAsync_RoundTrip_UsesConfigureTerminalAndEnd()
	{
		// Arrange
		AsaScript device = new("ciscoasa", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_asa", transport, _time);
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

	#endregion

	#region Line ends

	/// <summary>
	/// Verifies the line-end rule of the ASA: every adjacent combination of carriage returns and line feeds that includes a carriage return becomes one line feed, and where combinations overlap the longest one at a
	/// position wins. A line feed on its own stays one line feed, and a run of four carriage returns before a line feed is read as one carriage return on its own followed by a run of three.
	/// </summary>
	[Theory]
	// Text without a line end, and a line feed on its own.
	[InlineData("plain", "plain")]
	[InlineData("", "")]
	[InlineData("a\nb", "a\nb")]
	// A carriage return on its own, alone or repeated.
	[InlineData("a\rb", "a\nb")]
	[InlineData("a\r\r", "a\n\n")]
	// One carriage return before the line feed, without and with a carriage return behind it.
	[InlineData("a\r\nb", "a\nb")]
	[InlineData("a\r\n\rb", "a\nb")]
	[InlineData("\r\n\r", "\n")]
	// Two and three carriage returns before the line feed.
	[InlineData("a\r\r\nb", "a\nb")]
	[InlineData("a\r\r\r\nb", "a\nb")]
	// A line feed with a carriage return behind it, alone or after a line feed that is kept.
	[InlineData("a\n\rb", "a\nb")]
	[InlineData("a\n\n\rb", "a\n\nb")]
	// Several line ends in a row: where one combination stops and the next one starts.
	[InlineData("a\r\n\r\n\rb", "a\n\nb")]
	[InlineData("a\r\n\r\rb", "a\n\nb")]
	[InlineData("a\r\n\r\r\nb", "a\n\nb")]
	[InlineData("a\r\r\n\r\nb", "a\n\nb")]
	[InlineData("a\r\r\n\r\r\nb", "a\n\nb")]
	[InlineData("a\r\r\r\r\nb", "a\n\nb")]
	public async Task ReplaceLineEnds_WithAsaSequences_ReturnsSingleLineFeeds(string text, string expected)
	{
		// Arrange
		AsaScript device = new("ciscoasa", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_asa", transport, _time);

		// Act
		string normalized = session.ReplaceLineEnds(text);

		// Assert
		Assert.Equal(expected, normalized);
	}

	#endregion

	#region Contexts and base prompt

	/// <summary>
	/// Verifies that <c>changeto</c> ends its read at <c>#</c> and determines the base prompt again.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithChangeTo_ReadsToHashAndUpdatesTheBasePrompt()
	{
		// Arrange
		AsaScript device = new("ciscoasa", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_asa", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		await session.SendCommandAsync("changeto context ctx1", null, Ct);

		// Assert
		Assert.Equal(["changeto context ctx1\n", "\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.Equal("ctx1", device.Context);
		Assert.Equal("ciscoasa/ctx1", session.BasePrompt);
	}

	/// <summary>
	/// Verifies that switching contexts from configuration mode strips the config suffix from the new base prompt.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithChangeToInConfigMode_StripsTheConfigSuffix()
	{
		// Arrange
		AsaScript device = new("ciscoasa", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_asa", transport, _time);
		await session.EnterConfigModeAsync(null, Ct);

		// Act
		await session.SendCommandAsync("changeto context ctx1", null, Ct);

		// Assert
		Assert.Equal("ciscoasa/ctx1(config)#", device.Prompt);
		Assert.Equal("ciscoasa/ctx1", session.BasePrompt);
	}

	/// <summary>
	/// Verifies that a caller-supplied expect pattern wins over the <c>#</c> default of <c>changeto</c>.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithChangeToAndReplyEndPattern_UsesTheCallerPattern()
	{
		// Arrange
		AsaScript device = new("ciscoasa", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_asa", transport, _time);

		// Act
		CommandResult result = await session.SendCommandAsync("changeto context ctx2", new CommandOptions { ReplyEndPattern = "ctx2#", StripPrompt = false }, Ct);

		// Assert
		Assert.EndsWith("ctx2#", result.Output, StringComparison.Ordinal);
		Assert.Equal("ciscoasa/ctx2", session.BasePrompt);
	}

	/// <summary>
	/// Verifies that <c>changeto system</c> returns the base prompt to the system context.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithChangeToSystem_RestoresTheSystemBasePrompt()
	{
		// Arrange
		AsaScript device = new("ciscoasa", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_asa", transport, _time);
		await session.SendCommandAsync("changeto context ctx1", null, Ct);

		// Act
		await session.SendCommandAsync("changeto system", null, Ct);

		// Assert
		Assert.Null(device.Context);
		Assert.Equal("ciscoasa", session.BasePrompt);
	}

	/// <summary>
	/// Verifies that a command without <c>changeto</c> re-detects the prompt but leaves the base prompt untouched.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_ShowCommand_WritesEnterThenCommandAndKeepsTheBasePrompt()
	{
		// Arrange
		AsaScript device = new("ciscoasa", startPrivileged: true);
		device.ShowOutputs["show version"] = ["Cisco Adaptive Security Appliance Software Version 9.16(4)"];
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_asa", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		CommandResult result = await session.SendCommandAsync("show version", null, Ct);

		// Assert
		Assert.Equal(["\n", "show version\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.Equal("Cisco Adaptive Security Appliance Software Version 9.16(4)", result.Output);
		Assert.Equal("ciscoasa", session.BasePrompt);
	}

	#endregion

	#region Save, commit, and retrieval

	/// <summary>
	/// Verifies that saving elevates privileges first and uses <c>write mem</c>.
	/// </summary>
	[Fact]
	public async Task SaveConfigAsync_FromUserMode_EnablesThenWritesMemory()
	{
		// Arrange
		AsaScript device = new("ciscoasa", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_asa", transport, _time);
		await session.ExitEnableModeAsync(Ct);
		int writesBeforeSave = transport.Writes.Count;

		// Act
		string output = await session.SaveConfigAsync(cancellationToken: Ct);

		// Assert
		Assert.Equal(["\n", "enable\n", "s3cret\n", "\n", "write mem\n"], transport.Writes.Skip(writesBeforeSave));
		Assert.Contains("[OK]", output, StringComparison.Ordinal);
		Assert.Equal(1, device.SaveCount);
	}

	/// <summary>
	/// Verifies that saving in privileged mode only checks the state before sending <c>write mem</c>.
	/// </summary>
	[Fact]
	public async Task SaveConfigAsync_WhenPrivileged_WritesMemoryAfterAPromptCheck()
	{
		// Arrange
		AsaScript device = new("ciscoasa", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_asa", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		await session.SaveConfigAsync(cancellationToken: Ct);

		// Assert
		Assert.Equal(["\n", "\n", "write mem\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.Equal(1, device.SaveCount);
	}

	#endregion

	/// <summary>
	/// Verifies that a trailing <c>(config)</c> is removed from the base prompt.
	/// </summary>
	[Fact]
	public async Task SetBasePromptAsync_InConfigMode_StripsTheConfigSuffix()
	{
		// Arrange
		AsaScript device = new("ciscoasa", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_asa", transport, _time);
		await session.EnterConfigModeAsync(null, Ct);

		// Act
		_ = await session.RunDriverAsync((context, token) => context.RebasePromptAsync(token), Ct);

		// Assert
		Assert.Equal("ciscoasa", session.BasePrompt);
	}

	/// <summary>
	/// Verifies that a timing read of a <c>changeto</c> command also determines the base prompt again.
	/// </summary>
	[Fact]
	public async Task SendCommandTimingAsync_WithChangeTo_UpdatesTheBasePrompt()
	{
		// Arrange
		AsaScript device = new("ciscoasa", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_asa", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		await session.SendCommandAsync("changeto context ctx1", new CommandOptions { ReadUntilQuiet = true }, Ct);

		// Assert
		Assert.Equal(["changeto context ctx1\n", "\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.Equal("ciscoasa/ctx1", session.BasePrompt);
	}
}
