// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Engine;

using Microsoft.Extensions.Configuration;

namespace GoldBull.NetTiller.Core.Sessions;

public sealed partial class CommandOutputRedactionTests
{
	#region Results of commands

	/// <summary>
	/// Verifies that with the switch on the output of a command is redacted with the built-in rules, the added rules and the patterns of the host.
	/// </summary>
	[Fact]
	public async Task SendCommand_WithTheSwitchOn_RedactsTheOutput()
	{
		// Act
		CommandResult result = await Client(Container(redact: true)).SendCommandAsync(Target, SHOW, cancellationToken: Ct);

		// Assert
		Assert.Equal(MASKED, Normalized(result.Output));
		Assert.True(Volatile.Read(ref _scans) > 0);
	}

	/// <summary>
	/// Verifies that every result of a batch is redacted.
	/// </summary>
	[Fact]
	public async Task SendCommands_WithTheSwitchOn_RedactsEveryOutput()
	{
		// Act
		IReadOnlyList<CommandResult> results = await Client(Container(redact: true)).SendCommandsAsync(Target, [SHOW, SHOW], cancellationToken: Ct);

		// Assert
		Assert.Equal([MASKED, MASKED], results.Select(static result => Normalized(result.Output)));
	}

	/// <summary>
	/// Verifies that the commands and the configuration read on a session of the caller, and on a leased session, are redacted.
	/// </summary>
	[Fact]
	public async Task SessionsOfTheCaller_WithTheSwitchOn_AreRedacted()
	{
		// Arrange
		ServiceProvider provider = Container(redact: true);

		// Act
		(string Output, string Config) executed = await Client(provider).ExecuteAsync(
			Target,
			async (session, token) =>
			{
				CommandResult result = await session.SendCommandAsync(SHOW, cancellationToken: token);
				string text = await session.GetConfigAsync(ConfigSource.Running, new ConfigRetrievalOptions { Command = SHOW }, token);
				return (result.Output, text);
			},
			Ct);
		string leased;
		await using (DeviceSessionLease lease = await ((INetTillerDeviceClient)Client(provider)).OpenAsync(Target, cancellationToken: Ct))
		{
			leased = (await lease.Session.SendCommandAsync(SHOW, cancellationToken: Ct)).Output;
		}

		// Assert
		Assert.Equal(MASKED, Normalized(executed.Output));
		Assert.Equal(MASKED, Normalized(executed.Config));
		Assert.Equal(MASKED, Normalized(leased));
	}

	/// <summary>
	/// Verifies that a pooled session, which the client reuses, is redacted for every call.
	/// </summary>
	[Fact]
	public async Task PooledSessions_WithTheSwitchOn_AreRedacted()
	{
		// Arrange
		INetTillerClient client = Client(Container(redact: true, static options => options.SessionPoolEnabled = true));

		// Act
		CommandResult first = await client.SendCommandAsync(Target, SHOW, cancellationToken: Ct);
		CommandResult second = await client.SendCommandAsync(Target, SHOW, cancellationToken: Ct);

		// Assert
		Assert.Equal(MASKED, Normalized(first.Output));
		Assert.Equal(MASKED, Normalized(second.Output));
	}

	/// <summary>
	/// Verifies that the parser reads the redacted text, so no parsed value can hold what the output does not show.
	/// </summary>
	[Fact]
	public async Task SendCommand_ParsingTheOutput_ParsesTheRedactedText()
	{
		// Arrange
		CapturingParser parser = new();
		ServiceProvider provider = Container(redact: true, before: services => services.AddSingleton<ICliOutputParser>(parser));

		// Act
		CommandResult result = await Client(provider).SendCommandAsync(Target, SHOW, new CommandOptions { ParseOutput = true }, Ct);

		// Assert
		Assert.Equal(MASKED, Normalized(parser.Seen));
		Assert.NotNull(result.Parsed);
	}

	/// <summary>
	/// Verifies that the engine decides on the text as the device printed it: a failure text that the redaction would mask is found, and the output that is returned is masked.
	/// </summary>
	[Fact]
	public async Task SendCommand_WithAFailureTextThatIsASecret_IsJudgedOnTheRawText()
	{
		// Act
		CommandResult result = await Client(Container(redact: true)).SendCommandAsync(Target, SHOW, new CommandOptions { FailedWhenContains = ["BADGEVALUE1"] }, Ct);

		// Assert
		Assert.True(result.Failed);
		Assert.Equal(MASKED, Normalized(result.Output));
	}

	/// <summary>
	/// Verifies that a command that is read until the traffic goes quiet is redacted.
	/// </summary>
	[Fact]
	public async Task SendCommand_WithTiming_RedactsTheOutput()
	{
		// Act
		CommandResult result = await Client(Container(redact: true)).SendCommandAsync(Target, SHOW, new CommandOptions { ReadUntilQuiet = true }, Ct);

		// Assert
		Assert.Equal(MASKED, Normalized(result.Output));
	}

	/// <summary>
	/// Verifies that a read that ends in the middle of a line, because the caller names the end of the reply, has that line masked whole.
	/// </summary>
	[Fact]
	public async Task SendCommand_EndingInTheMiddleOfALine_MasksThatLine()
	{
		// Act
		CommandResult result = await Client(Container(redact: true, device: static script => script.ShowOutputs["show part"] = ["hostname r1", "token-value PARTIAL4 and more"]))
			.SendCommandAsync(Target, "show part", new CommandOptions { ReplyEndPattern = "PARTIAL4" }, Ct);

		// Assert
		Assert.Equal("hostname r1\n<redacted>", Normalized(result.Output));
	}

	/// <summary>
	/// Verifies that the prompt of a result is redacted like the rest of the text.
	/// </summary>
	[Fact]
	public async Task SendCommand_WithAPatternThatHitsThePrompt_RedactsThePrompt()
	{
		// Act
		CommandResult result = await Client(Container(redact: true, static options => options.SecretLinePatterns.Add(@"^(?<secret>router)#"))).SendCommandAsync(Target, SHOW, cancellationToken: Ct);

		// Assert
		Assert.Equal("<redacted>#", result.Prompt);
	}

	/// <summary>
	/// Verifies that the output of a configuration send is redacted.
	/// </summary>
	[Fact]
	public async Task SendConfig_WithTheSwitchOn_RedactsTheOutput()
	{
		// Act
		ConfigResult result = await Client(Container(redact: true)).SendConfigAsync(Target, ["snmp-server community public RO", "acme-badge BADGEVALUE1"], cancellationToken: Ct);

		// Assert
		Assert.Contains("snmp-server community <redacted> RO", result.Output, StringComparison.Ordinal);
		Assert.Contains("<redacted>", result.Output, StringComparison.Ordinal);
		Assert.DoesNotContain("public", result.Output, StringComparison.Ordinal);
		Assert.DoesNotContain("BADGEVALUE1", result.Output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a line that was sent and holds a secret is masked when a later reply of the session repeats it behind a prompt, where a rule that starts at the start of a line cannot see it.
	/// </summary>
	/// <param name="readUntilQuiet">Whether the line was sent with a quiet-period read.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ASentCommandThatALaterReplyRepeatsBehindAPrompt_IsMasked(bool readUntilQuiet)
	{
		// Arrange
		INetTillerClient client = Client(Container(redact: true, device: static script => script.ShowOutputs["show history"] = ["  1 router#acme-badge CMDSECRET7"]));

		// Act
		string history = await client.ExecuteAsync(
			Target,
			async (session, token) =>
			{
				_ = await session.SendCommandAsync("acme-badge CMDSECRET7", new CommandOptions { ReadUntilQuiet = readUntilQuiet }, token);
				return (await session.SendCommandAsync("show history", cancellationToken: token)).Output;
			},
			Ct);

		// Assert
		Assert.Equal("  1 router#acme-badge <redacted>", Normalized(history));
	}

	/// <summary>
	/// Verifies that only a line that ends in a sent line is taken for its echo, and that the longest sent line it ends in decides, so that a shorter one never leaves a part of the secret of a longer one.
	/// </summary>
	[Fact]
	public async Task NoteSentLines_MasksTheEchoOfTheLongestLineAtTheEndOfALine()
	{
		// Arrange
		ManualTimeProvider time = new();
		await using ScriptedDeviceTransport transport = new(time);
		SessionContext context = NewContext(transport, time);
		context.OutputRedaction = new ConfigRedaction(expressions:
		[
			new Regex(@"kk (?<secret>\S+)$", RegexOptions.None, TimeSpan.FromSeconds(1)),
			new Regex(@"^pre (?<secret>\S+) ", RegexOptions.None, TimeSpan.FromSeconds(1)),
		]);
		context.NoteSentLines(["kk abc", "pre ZZTOP kk abc"]);

		// Act
		string echoed = context.Emit("r#pre ZZTOP kk abc  \r\nr#kk abc then more\r\n");

		// Assert
		Assert.Equal("r#pre <redacted> kk <redacted>  \r\nr#kk abc then more\r\n", echoed);
	}

	/// <summary>
	/// Verifies that the echo of a sent line is masked also when a log message of the device follows it on its line.
	/// </summary>
	[Fact]
	public async Task NoteSentLines_MasksAnEchoThatALogMessageFollows()
	{
		// Arrange
		ManualTimeProvider time = new();
		await using ScriptedDeviceTransport transport = new(time);
		SessionContext context = NewContext(transport, time);
		context.OutputRedaction = new ConfigRedaction(expressions: [new Regex(@"^acme (?<secret>\S+)", RegexOptions.None, TimeSpan.FromSeconds(1))]);
		context.NoteSentLines(["acme ZZTOP"]);

		// Act
		string echoed = context.Emit("r#acme ZZTOP*Jan  1 00:00:01.000: %SYS-5-CONFIG_I: Configured\r\nr#acme ZZTOP and more\r\n");

		// Assert
		Assert.Equal("r#acme <redacted>*Jan  1 00:00:01.000: %SYS-5-CONFIG_I: Configured\r\nr#acme ZZTOP and more\r\n", echoed);
	}

	/// <summary>
	/// Verifies that on a platform that names no log message a line that goes on behind a sent line is not taken for its echo.
	/// </summary>
	[Fact]
	public async Task NoteSentLines_WithoutALogMessagePattern_LeavesALineThatGoesOn()
	{
		// Arrange
		ManualTimeProvider time = new();
		await using ScriptedDeviceTransport transport = new(time);
		SessionContext context = new(transport, TestSessions.Options("arista_eos", time), AllDrivers.Registry.Resolve("arista_eos").Platform, new SecretSet(TestSessions.PASSWORD, TestSessions.SECRET), new PatternCache())
		{
			OutputRedaction = new ConfigRedaction(expressions: [new Regex(@"^acme (?<secret>\S+)", RegexOptions.None, TimeSpan.FromSeconds(1))]),
		};
		context.NoteSentLines(["acme ZZTOP"]);

		// Act
		string echoed = context.Emit("r#acme ZZTOP and more\r\n");

		// Assert
		Assert.Equal("r#acme ZZTOP and more\r\n", echoed);
	}

	/// <summary>
	/// Verifies that the text that a session returns when it enters configuration mode is redacted.
	/// </summary>
	[Fact]
	public async Task EnterAndExitConfigMode_WithTheSwitchOn_RedactTheReturnedText()
	{
		// Arrange
		INetTillerClient client = Client(Container(redact: true, static options =>
		{
			options.SecretLinePatterns.Add(@"^Enter configuration (?<secret>commands)");
			options.SecretLinePatterns.Add(@"^(?<secret>end)\s*$");
		}));

		// Act
		(string Entered, string Left) text = await client.ExecuteAsync(
			Target,
			static async (session, token) => (await session.EnterConfigModeAsync(cancellationToken: token), await session.ExitConfigModeAsync(token)),
			Ct);

		// Assert
		Assert.Contains("Enter configuration <redacted>", text.Entered, StringComparison.Ordinal);
		Assert.DoesNotContain("Enter configuration commands", text.Entered, StringComparison.Ordinal);
		Assert.StartsWith("<redacted>", text.Left, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the output of a commit is redacted.
	/// </summary>
	[Fact]
	public async Task Commit_WithTheSwitchOn_RedactsTheOutput()
	{
		// Arrange
		ManualTimeProvider time = new();
		await using ScriptedDeviceTransport transport = new JunosScript().Attach(time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, time);
		session.RedactOutputWith(new ConfigRedaction(expressions: [new Regex("^commit (?<secret>complete)", RegexOptions.None, TimeSpan.FromSeconds(1))]));
		_ = await session.EnterConfigModeAsync(cancellationToken: Ct);
		_ = await session.SendConfigAsync(["set system services ssh"], new ConfigOptions { EnterConfigMode = false, ExitConfigMode = false }, Ct);

		// Act
		string output = await session.CommitAsync(cancellationToken: Ct);

		// Assert
		Assert.Contains("commit <redacted>", output, StringComparison.Ordinal);
		Assert.DoesNotContain("commit complete", output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the commands that the engine sends for its own use are read as the device printed them, whatever the switch says.
	/// </summary>
	[Fact]
	public async Task EngineCommands_AreReadAsTheDevicePrintedThem()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceFarm farm = new(time) { ConfigureCisco = static script => script.ShowOutputs[SHOW] = _deviceLines };
		await using DeviceSession session = await farm.Factory.ConnectAsync(TestSessions.Options("cisco_ios", time), Ct);
		session.RedactOutputWith(ConfigRedaction.Default);

		// Act
		CommandResult result = await session.SendEngineCommandAsync(SHOW, null, Ct);

		// Assert
		Assert.Equal(RAW, Normalized(result.Output));
	}

	#endregion
}
