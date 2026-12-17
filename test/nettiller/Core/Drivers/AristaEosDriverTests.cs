// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Scripted-transcript tests of the <c>arista_eos</c> driver that need the internals of the core: the driver and the base prompt that the session found, the privileged, prompt-search, configuration-mode check and save entry points of the session, and the question that the driver answers with the enable secret and the limit on the text of each of those reads.
/// </summary>
/// <remarks>
/// The expected write sequences are the product's own requirements for session setup, the prompt search, <c>enable</c>, the mode checks, the configuration mode, leaving the configuration mode, and the save; the vendor documents name the commands, not their order.
/// The device type is opened through the driver package that the test host references, and the driver itself is read by its platform name and its type name only: its type is internal to that package. The tests of the driver that read nothing of the core's internals
/// are in the test project of the package.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class AristaEosDriverTests
{
	private const int LIMIT = 300;

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	#region Session preparation

	/// <summary>
	/// Verifies the exact writes of Arista session setup: Enter, terminal width, paging, then prompt detection. The vendor documents give no order for the two terminal commands; the order is a requirement of this product.
	/// </summary>
	[Fact]
	public async Task OpenAsync_AristaEos_WritesTheSetupSequence()
	{
		// Arrange
		EosScript device = new("arista1", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time);

		// Assert
		AssertRunsTheDriver(session, "arista_eos", "AristaDriver");
		Assert.Equal(["\n", "terminal length 0\n", "terminal width 511\n", "\n"], transport.Writes);
		Assert.Equal("arista1", session.BasePrompt);
		Assert.True(session.StripEscapeSequences);
	}

	/// <summary>
	/// Verifies that a long host name is kept whole as the base prompt.
	/// </summary>
	[Fact]
	public async Task OpenAsync_AristaEosWithLongHostname_KeepsTheFullBasePrompt()
	{
		// Arrange
		EosScript device = new("loc1-core01-very-long-name", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time);

		// Assert
		Assert.Equal("loc1-core01-very-long-name", session.BasePrompt);
	}

	/// <summary>
	/// Verifies that user mode (prompt ending in <c>&gt;</c>) is accepted during preparation.
	/// </summary>
	[Fact]
	public async Task OpenAsync_AristaEosInUserMode_SetsBasePromptFromAlternateTerminator()
	{
		// Arrange
		EosScript device = new("leaf01");
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time);

		// Assert
		Assert.Equal("leaf01", session.BasePrompt);
		Assert.False(await session.IsEnabledAsync(Ct));
	}

	/// <summary>
	/// Verifies that a device that prints nothing for <c>terminal width</c> still opens: the timeout is ignored and the
	/// paging command follows.
	/// </summary>
	[Fact]
	public async Task OpenAsync_AristaEosWhenTerminalWidthIsSilent_ContinuesWithPaging()
	{
		// Arrange
		EosScript device = new("arista1", startPrivileged: true) { SilentTerminalWidth = true };
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time);

		// Assert
		Assert.Equal(["\n", "terminal length 0\n", "terminal width 511\n", "\n"], transport.Writes);
		Assert.Equal("arista1", session.BasePrompt);
	}

	/// <summary>
	/// Verifies that the device type runs the Arista driver.
	/// </summary>
	[Fact]
	public async Task OpenAsync_AristaEosDeviceType_UsesTheAristaDriver()
	{
		// Arrange
		EosScript device = new("arista1", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time);

		// Assert
		AssertRunsTheDriver(session, "arista_eos", "AristaDriver");
		Assert.Equal("arista1", session.BasePrompt);
	}

	#endregion

	#region Prompt detection

	/// <summary>
	/// Verifies that a duplicated command echo (Arista does this when it falls behind) is not part of the prompt: the prompt is the last one of the reply, cut at its terminator. The engine takes a prompt at the
	/// end of the text only (a reply without one ends in a prompt-not-found failure), so the reply of this test ends with the prompt that follows the echo.
	/// </summary>
	[Fact]
	public async Task FindPromptAsync_WithDuplicatedCommandEcho_ReturnsOnlyThePrompt()
	{
		// Arrange
		EosScript device = new("arista9-lab", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time);
		transport.On("\n", "arista9-lab#\r\nshow version | json\r\narista9-lab#");

		// Act
		string prompt = await session.FindPromptAsync(cancellationToken: Ct);

		// Assert
		Assert.Equal("arista9-lab#", prompt);
	}

	/// <summary>
	/// Verifies that a shell prompt ending in <c>$</c> is also recognized by the default prompt search.
	/// </summary>
	[Fact]
	public async Task FindPromptAsync_WithShellPrompt_ReturnsThePrompt()
	{
		// Arrange
		EosScript device = new("arista1", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time);
		transport.On("\n", "\r\n[admin@arista1 ~]$ ");

		// Act
		string prompt = await session.FindPromptAsync(cancellationToken: Ct);

		// Assert
		Assert.Equal("[admin@arista1 ~]$", prompt);
	}

	#endregion

	#region Modes

	/// <summary>
	/// Verifies the enable exchange: check, enable, secret, and the Enter key that confirms the mode. The engine confirms the mode after the secret with one probe, as it does on every platform of the family.
	/// </summary>
	[Fact]
	public async Task EnableAsync_FromUserMode_SendsEnableCommandThenSecretThenAConfirmingEnter()
	{
		// Arrange
		EosScript device = new("arista1");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		await session.EnableAsync(Ct);

		// Assert
		Assert.Equal(["\n", "enable\n", "s3cret\n", "\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.True(device.Privileged);
		Assert.True(await session.IsEnabledAsync(Ct));
	}

	/// <summary>
	/// Verifies that when the device needs no enable password the prompt already satisfies the enable pattern and the
	/// state is confirmed with a check instead.
	/// </summary>
	[Fact]
	public async Task EnableAsync_WhenTheDeviceAsksForNoPassword_ConfirmsWithAStateCheck()
	{
		// Arrange
		EosScript device = new("arista1", enableSecret: null);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		await session.EnableAsync(Ct);

		// Assert
		Assert.Equal(["\n", "enable\n", "\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.True(device.Privileged);
	}

	/// <summary>
	/// Verifies that enable in privileged mode only checks the state.
	/// </summary>
	[Fact]
	public async Task EnableAsync_WhenAlreadyPrivileged_OnlyChecksState()
	{
		// Arrange
		EosScript device = new("arista1", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		string output = await session.EnableAsync(Ct);

		// Assert
		Assert.Equal(string.Empty, output);
		Assert.Equal(["\n"], transport.Writes.Skip(writesAfterOpen));
	}

	/// <summary>
	/// Verifies that a wrong enable secret, which makes the enable exchange wait in vain for the privileged prompt, is reported as a non-retriable
	/// enable mode failure without chaining the timeout, whose message carries the read pattern. Retrying a wrong secret only risks locking the account.
	/// </summary>
	[Fact]
	public async Task EnableAsync_WithWrongSecret_ThrowsAnEnableModeException()
	{
		// Arrange
		EosScript device = new("arista1", enableSecret: "different");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time);

		// Act
		Task<string> enable = session.EnableAsync(Ct);

		// Assert
		DeviceModeException exception = await Assert.ThrowsAsync<DeviceModeException>(() => enable);
		Assert.Equal(DeviceModeKind.Enable, exception.Kind);
		Assert.Equal(NetTillerFailureKind.AuthenticationFailed, exception.FailureKind);
		Assert.False(exception.IsRetriable);
		Assert.Null(exception.InnerException);
		Assert.False(device.Privileged);
	}

	/// <summary>
	/// Verifies leaving enable mode: check, <c>disable</c>, check.
	/// </summary>
	[Fact]
	public async Task ExitEnableModeAsync_FromPrivilegedMode_ReturnsToUserMode()
	{
		// Arrange
		EosScript device = new("arista1", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time);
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
		EosScript device = new("arista1", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time);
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
			["\n", "configure terminal\n", "\n", "\n", "\n", "end\n", "\n"],
			transport.Writes.Skip(writesAfterOpen));
	}

	/// <summary>
	/// Verifies that entering configuration mode on a host with a long name ends at the configuration prompt, which holds the whole host name.
	/// </summary>
	[Fact]
	public async Task EnterConfigModeAsync_WithLongHostname_ReadsThroughToTheConfigPrompt()
	{
		// Arrange
		EosScript device = new("loc1-core01-very-long-name", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time);

		// Act
		string output = await session.EnterConfigModeAsync(null, Ct);

		// Assert
		Assert.True(device.InConfig);
		Assert.EndsWith("loc1-core01-very-long-name(config)#", output, StringComparison.Ordinal);
		Assert.True(await session.IsInConfigModeAsync(Ct));
	}

	/// <summary>
	/// Verifies a configuration session: entering it prints <c>(config-s-name)#</c>, and leaving it keeps it pending, which
	/// prints <c>host(name)#</c> that must not be mistaken for configuration mode.
	/// </summary>
	[Theory]
	[InlineData("s1")]
	[InlineData("s2")]
	public async Task ConfigSession_WhenLeftWithAPendingSession_IsNotConfigMode(string sessionName)
	{
		// Arrange
		EosScript device = new("arista1", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		await session.EnterConfigModeAsync("configure session " + sessionName, Ct);
		bool inSession = await session.IsInConfigModeAsync(Ct);
		await session.ExitConfigModeAsync(Ct);
		bool afterExit = await session.IsInConfigModeAsync(Ct);

		// Assert
		Assert.True(inSession);
		Assert.False(afterExit);
		Assert.Equal(sessionName, device.PendingSession);
		Assert.Equal($"arista1({sessionName})#", device.Prompt);
		Assert.Equal(
			["\n", "configure session " + sessionName + "\n", "\n", "\n", "\n", "end\n", "\n"],
			transport.Writes.Skip(writesAfterOpen));
	}

	/// <summary>
	/// Verifies that a pending configuration session does not stop a later configuration mode entry.
	/// </summary>
	[Fact]
	public async Task EnterConfigModeAsync_WithPendingSessionPrompt_EntersConfigMode()
	{
		// Arrange
		EosScript device = new("arista1", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time);
		await session.EnterConfigModeAsync("configure session s1", Ct);
		await session.ExitConfigModeAsync(Ct);

		// Act
		await session.EnterConfigModeAsync(null, Ct);

		// Assert
		Assert.True(device.InConfig);
		Assert.True(await session.IsInConfigModeAsync(Ct));
	}

	#endregion

	#region Save, commit, and retrieval

	/// <summary>
	/// Verifies that saving elevates privileges first and uses the family default <c>copy running-config startup-config</c>
	/// (Arista has no <c>write mem</c> in this product). The Enter key that confirms the mode after the secret comes before the one that reads the prompt for the save.
	/// </summary>
	[Fact]
	public async Task SaveConfigAsync_FromUserMode_EnablesThenCopiesRunningConfig()
	{
		// Arrange
		EosScript device = new("arista1");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		string output = await session.SaveConfigAsync(cancellationToken: Ct);

		// Assert
		Assert.Equal(["\n", "enable\n", "s3cret\n", "\n", "\n", "copy running-config startup-config\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.Contains("Copy completed successfully.", output, StringComparison.Ordinal);
		Assert.Equal(1, device.SaveCount);
	}

	/// <summary>
	/// Verifies that saving in privileged mode only checks the state before sending the copy command.
	/// </summary>
	[Fact]
	public async Task SaveConfigAsync_WhenPrivileged_CopiesAfterAPromptCheck()
	{
		// Arrange
		EosScript device = new("arista1", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		await session.SaveConfigAsync(cancellationToken: Ct);

		// Assert
		Assert.Equal(["\n", "\n", "copy running-config startup-config\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.Equal(1, device.SaveCount);
	}

	#endregion
}
