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
public sealed class AristaEosDriverTests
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

	#region Enable question and output limits

	/// <summary>
	/// Verifies the wordings of the enable question that are recognised and answered with the secret: the word in any letter case, any text between it and the colon, blanks after the colon, and a line before the question.
	/// </summary>
	/// <param name="question">The text that the device prints after the <c>enable</c> command.</param>
	[Theory]
	[InlineData("Password:")]
	[InlineData("password: ")]
	[InlineData("PASSWORD:\t")]
	[InlineData("Enable Password:")]
	[InlineData("Password for admin:")]
	[InlineData("Password :")]
	[InlineData("Last login: Mon Jan  1\r\nPassword:")]
	public async Task EnableAsync_WithARecognisedQuestion_WritesTheSecretOnce(string question)
	{
		// Arrange
		EosScript device = new("arista1");
		ScriptedDeviceTransport transport = AttachWithEnableQuestion(device, question);
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time);

		// Act
		await session.EnableAsync(Ct);

		// Assert
		Assert.Equal(1, transport.Writes.Count(static write => write == "s3cret\n"));
		Assert.True(device.Privileged);
		Assert.True(await session.IsEnabledAsync(Ct));
	}

	/// <summary>
	/// Verifies the wordings that are not the enable question and are not answered: no colon, text after the colon, a line end between the word and the colon, and another word: the call fails and the secret is not written.
	/// </summary>
	/// <param name="question">The text that the device prints after the <c>enable</c> command.</param>
	[Theory]
	[InlineData("Password")]
	[InlineData("Password?")]
	[InlineData("Password: x")]
	[InlineData("Password:\r\narista1>")]
	[InlineData("password\r\n:")]
	[InlineData("Pass word:")]
	[InlineData("Secret:")]
	public async Task EnableAsync_WithAnUnrecognisedQuestion_FailsAndWritesNoSecret(string question)
	{
		// Arrange
		EosScript device = new("arista1");
		ScriptedDeviceTransport transport = AttachWithEnableQuestion(device, question);
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time);

		// Act
		Task<string> enable = session.EnableAsync(Ct);

		// Assert
		_ = await Assert.ThrowsAnyAsync<NetTillerException>(() => enable);
		Assert.DoesNotContain("s3cret\n", transport.Writes);
		Assert.False(device.Privileged);
	}

	/// <summary>
	/// Verifies how long the driver waits for the privileged prompt after the secret: the read timeout of the session, so a prompt that comes within it is taken and a prompt that comes later fails the enable exchange.
	/// </summary>
	/// <param name="delaySeconds">The time the device takes to print the prompt after the secret.</param>
	/// <param name="enabled">Whether the enable exchange ends with the privilege.</param>
	[Theory]
	[InlineData(5, true)]
	[InlineData(9, true)]
	[InlineData(11, false)]
	public async Task EnableAsync_WhenThePromptFollowsTheSecretLate_WaitsTheReadTimeoutOfTheSession(int delaySeconds, bool enabled)
	{
		// Arrange
		EosScript device = new("arista1");
		ScriptedDeviceTransport transport = device.Attach(_time);
		Func<string, IReadOnlyList<ScriptChunk>?> inner = transport.Responder!;
		transport.Responder = write => write == "s3cret\n" ? [new ScriptChunk(string.Concat((inner(write) ?? []).Select(static chunk => chunk.Text)), TimeSpan.FromSeconds(delaySeconds))] : inner(write);
		DeviceConnectionOptions options = TestSessions.Options("arista_eos", _time, readTimeout: TimeSpan.FromSeconds(10));
		await using DeviceSession session = await TestSessions.OpenAsync(transport, options);

		// Act
		Task<string> enable = session.EnableAsync(Ct);

		// Assert
		if (enabled)
		{
			_ = await enable;
			Assert.True(device.Privileged);
		}
		else
		{
			_ = await Assert.ThrowsAnyAsync<NetTillerException>(() => enable);
		}
	}

	/// <summary>
	/// Verifies that an answer to the <c>enable</c> command longer than the limit fails the call with the limit, and that the secret is not written: the read of the question does not take the beginning of the text for the question.
	/// </summary>
	[Fact]
	public async Task EnableAsync_WhenTheAnswerExceedsTheOutputLimit_FailsWithTheLimitAndWritesNoSecret()
	{
		// Arrange
		EosScript device = new("arista1");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(transport, OptionsWithLimit());
		_ = transport.On("enable\n", LongText);

		// Act
		DeviceOutputLimitExceededException exception = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => session.EnableAsync(Ct));

		// Assert
		Assert.Equal(LIMIT, exception.Limit);
		Assert.DoesNotContain("s3cret\n", transport.Writes);
		Assert.False(device.Privileged);
	}

	/// <summary>
	/// Verifies that an answer to the secret longer than the limit fails the call with the limit: the read that follows the secret does not take a part of the text for the privileged prompt, and the Enter key that confirms the mode is not written.
	/// </summary>
	[Fact]
	public async Task EnableAsync_WhenTheAnswerToTheSecretExceedsTheOutputLimit_FailsWithTheLimit()
	{
		// Arrange
		EosScript device = new("arista1");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(transport, OptionsWithLimit());
		_ = transport.On("s3cret\n", LongText);

		// Act
		DeviceOutputLimitExceededException exception = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => session.EnableAsync(Ct));

		// Assert
		Assert.Equal(LIMIT, exception.Limit);
		Assert.Equal("s3cret\n", transport.Writes[^1]);
	}

	/// <summary>
	/// Verifies that an answer to <c>disable</c> longer than the limit fails the call with the limit.
	/// </summary>
	[Fact]
	public async Task ExitEnableModeAsync_WhenTheAnswerExceedsTheOutputLimit_FailsWithTheLimit()
	{
		// Arrange
		EosScript device = new("arista1", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(transport, OptionsWithLimit());
		_ = transport.On("disable\n", LongText);

		// Act
		DeviceOutputLimitExceededException exception = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => session.ExitEnableModeAsync(Ct));

		// Assert
		Assert.Equal(LIMIT, exception.Limit);
	}

	/// <summary>
	/// Verifies that text longer than the limit fails the search for the prompt with the limit: the read does not take the part it read for the prompt.
	/// </summary>
	[Fact]
	public async Task FindPromptAsync_WhenTheTextExceedsTheOutputLimit_FailsWithTheLimit()
	{
		// Arrange
		EosScript device = new("arista1", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(transport, OptionsWithLimit());
		_ = transport.On("\n", LongText);

		// Act
		DeviceOutputLimitExceededException exception = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => session.FindPromptAsync(Ct));

		// Assert
		Assert.Equal(LIMIT, exception.Limit);
	}

	/// <summary>
	/// Verifies that an answer to the copy command of the save longer than the limit fails the save with the limit: the read of the reply does not take a part of the text for the whole reply, and the save is not counted as done.
	/// </summary>
	[Fact]
	public async Task SaveConfigAsync_WhenTheAnswerExceedsTheOutputLimit_FailsWithTheLimit()
	{
		// Arrange
		EosScript device = new("arista1", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(transport, OptionsWithLimit());
		_ = transport.On("copy running-config startup-config\n", LongText);

		// Act
		DeviceOutputLimitExceededException exception = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => session.SaveConfigAsync(cancellationToken: Ct));

		// Assert
		Assert.Equal(LIMIT, exception.Limit);
		Assert.Equal(0, device.SaveCount);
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

	private static string LongText => "\r\n" + new string('x', 2000) + "arista1#";

	private ScriptedDeviceTransport AttachWithEnableQuestion(EosScript device, string question)
	{
		// The device handles the enable command itself, so it waits for the secret; only the text that it prints for the command is the text of the row.
		ScriptedDeviceTransport transport = device.Attach(_time);
		Func<string, IReadOnlyList<ScriptChunk>?> inner = transport.Responder!;
		transport.Responder = write =>
		{
			IReadOnlyList<ScriptChunk>? reply = inner(write);
			return write == "enable\n" ? [new ScriptChunk("enable\r\n" + question)] : reply;
		};
		return transport;
	}

	private DeviceConnectionOptions OptionsWithLimit() =>
		new()
		{
			Host = "device.example.com",
			DriverRegistry = AllDrivers.Registry,
			Port = 22,
			DeviceType = "arista_eos",
			Transport = TransportDescriptor.ForSshLike(),
			Username = "netops",
			Password = TestSessions.PASSWORD,
			PrivilegedModeSecret = TestSessions.SECRET,
			TimeProvider = _time,
			MaxBufferedOutputLength = LIMIT,
		};
}
