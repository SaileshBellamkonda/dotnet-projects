// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Juniper;

public sealed partial class JunosSessionTests
{
	#region Session preparation

	/// <summary>
	/// Verifies that a session over Telnet ends every Enter and every setup command with a line feed, the Enter key of the platform, and writes the same three setup commands as the SSH form; the Telnet transport turns each line feed into a carriage return and a line feed on the wire.
	/// </summary>
	[Fact]
	public async Task OpenAsync_JuniperJunosTelnet_WritesTheSetupSequenceWithTheEnterOfThePlatform()
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time, TransportDescriptor.ForTelnetLike());

		// Assert
		string[] setup = ["set cli complete-on-space off\n", "set cli screen-length 0\n", "set cli screen-width 511\n"];
		Assert.Equal(setup, transport.Writes.Where(static write => write.StartsWith("set cli", StringComparison.Ordinal)).Order(StringComparer.Ordinal));
		Assert.All(transport.Writes.Where(static write => !write.StartsWith("set cli", StringComparison.Ordinal)), static write => Assert.Equal("\n", write));
		Assert.DoesNotContain(transport.Writes, static write => write.Contains('\r', StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies the rule that only <c>root@</c> and a bare <c>%</c> shell prompts trigger <c>cli</c>: a named
	/// non-root shell prompt stays in the shell, where the CLI commands are not understood and preparation times out.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenLoginLandsInANonRootShell_DoesNotSendCliAndTimesOut()
	{
		// Arrange
		JunosScript device = new(startInShell: true, shellPrompt: "netops@junos1:~ % ");
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync("juniper_junos", transport, _time);

		// Assert
		await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => open);
		Assert.DoesNotContain("cli\n", transport.Writes);
	}

	/// <summary>
	/// Verifies that a login that lands in a shell whose prompt is the bare <c>%</c> or starts with the lower-case <c>root@</c> and ends in a shell terminator is sent <c>cli</c> once, before the setup commands, and that the device is in the CLI
	/// when the session is open.
	/// </summary>
	/// <param name="shellPrompt">The prompt of the shell that the login lands in.</param>
	[Theory]
	[InlineData("% ")]
	[InlineData("\t% ")]
	[InlineData("root@junos1:RE:0% ")]
	[InlineData("root@junos1 % ")]
	[InlineData("root@junos1:~ # ")]
	[InlineData("root@junos1:~$ ")]
	[InlineData("root@junos1# ")]
	public async Task OpenAsync_WhenTheShellPromptIsRootOrBare_SendsCliOnceBeforeTheSetupCommands(string shellPrompt)
	{
		// Arrange
		JunosScript device = new(startInShell: true, shellPrompt: shellPrompt);
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);

		// Assert
		string[] writes = [.. transport.Writes];
		Assert.Equal(1, writes.Count(static write => write == "cli\n"));
		Assert.True(Array.IndexOf(writes, "cli\n") < Array.IndexOf(writes, "set cli screen-width 511\n"));
		Assert.False(device.InShell);
	}

	/// <summary>
	/// Verifies that an answer longer than the output limit of the session fails the read it belongs to with the limit, at each of the four reads that the platform judges: the first prompt of a login, the prompt line that the CLI step
	/// reads once more, the reply to <c>start shell sh</c> and the reply to <c>exit</c> of a shell. A flow never draws a conclusion from truncated text, so none of them takes the part that was read for the whole answer.
	/// </summary>
	/// <param name="site">The read that gets the long answer.</param>
	[Theory]
	[InlineData("FirstPrompt")]
	[InlineData("ReplyToStartShell")]
	[InlineData("ReplyToExitOfTheShell")]
	public async Task Reads_WhenTheAnswerExceedsTheOutputLimit_FailWithTheLimit(string site)
	{
		// Arrange
		const int LIMIT = 300;
		string longText = new('x', 2000);
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceConnectionOptions options = new()
		{
			Host = "device.example.com",
			DriverRegistry = AllDrivers.Registry,
			Port = 22,
			DeviceType = "juniper_junos",
			Transport = TransportDescriptor.ForSshLike(),
			Username = "netops",
			Password = TestSessions.PASSWORD,
			PrivilegedModeSecret = TestSessions.SECRET,
			TimeProvider = _time,
			MaxBufferedOutputLength = LIMIT,
		};

		// Act
		DeviceOutputLimitExceededException exception;
		if (site == "FirstPrompt")
		{
			_ = transport.Emit(longText + "\r\nnetops@junos1> ");
			exception = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => TestSessions.OpenAsync(transport, options));
		}
		else
		{
			await using DeviceSession session = await TestSessions.OpenAsync(transport, options);
			if (site == "ReplyToStartShell")
			{
				_ = transport.On("start shell sh\n", longText + "\r\n$ ");
				exception = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => JuniperJunosDriver.OpenShellAsync(session, Ct));
			}
			else
			{
				_ = transport.On("exit\n", longText + "\r\nnetops@junos1> ");
				exception = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => JuniperJunosDriver.CloseShellAsync(session, Ct));
			}
		}

		// Assert
		Assert.Equal(LIMIT, exception.Limit);
	}

	/// <summary>
	/// Verifies that the reply to <c>cli</c> is waited for as long as the preparation allows: a login shell echoes the command at once and shows the CLI prompt after 15 seconds on the clock of the test, between the 10 seconds of a read
	/// and the 20 seconds of the preparation, and the session opens in the CLI.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenTheReplyToCliComesAfterMoreThanTheReadTimeout_WaitsAsLongAsThePreparationAllows()
	{
		// Arrange
		TimeSpan late = TimeSpan.FromSeconds(15);
		JunosScript device = new(startInShell: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		Func<string, IReadOnlyList<ScriptChunk>?>? answerOfTheDevice = transport.Responder;
		transport.Responder = write => write == "cli\n" ? LateAnswer(answerOfTheDevice!(write)!, late) : answerOfTheDevice?.Invoke(write);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);

		// Assert
		Assert.True(_time.Elapsed >= late);
		Assert.False(device.InShell);
		Assert.Equal(1, transport.Writes.Count(static write => write == "cli\n"));
	}

	/// <summary>
	/// Verifies that the reply to <c>start shell sh</c> is read up to a prompt that ends in any of the three terminators of a shell, <c>$</c>, <c>%</c> and <c>#</c>, as a shell of Junos can end in each of them.
	/// </summary>
	/// <param name="prompt">The prompt of the shell that follows the command.</param>
	[Theory]
	[InlineData("$ ")]
	[InlineData("% ")]
	[InlineData("# ")]
	public async Task OpenShellAsync_WhenThePromptOfTheShellEndsInAShellTerminator_ReadsUpToIt(string prompt)
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		_ = transport.On("start shell sh\n", "start shell sh\r\nwelcome\r\n" + prompt);

		// Act
		string text = await JuniperJunosDriver.OpenShellAsync(session, Ct);

		// Assert
		Assert.EndsWith(prompt, text, StringComparison.Ordinal);
		Assert.Contains("welcome", text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that command output comes back without the trailing prompt.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_ShowCommand_ReturnsOutputWithoutPrompt()
	{
		// Arrange
		JunosScript device = new();
		device.ShowOutputs["show version"] = ["Hostname: junos1", "Junos: 21.4R3-S2.3"];
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		CommandResult result = await session.SendCommandAsync("show version", null, Ct);

		// Assert
		Assert.Equal(["\n", "show version\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.Equal("Hostname: junos1\nJunos: 21.4R3-S2.3", result.Output);
		Assert.Equal("netops@junos1>", result.Prompt);
	}

	#endregion
}
