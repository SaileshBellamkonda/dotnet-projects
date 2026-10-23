// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Engine;

using Microsoft.Extensions.Configuration;

namespace GoldBull.NetTiller.Core.Sessions;

/// <summary>
/// Tests of the redaction of command output (<see cref="NetTillerOptions.RedactCommandOutput"/>): off by default and then byte for byte what the device printed with no redaction run at all, and when it is on, every place where device text leaves the engine
/// is masked while the engine itself decides on the text as the device printed it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The sessions own and dispose the scripted transports.")]
public sealed class CommandOutputRedactionTests : IDisposable
{
	private const string HOST = "device.example.com";

	private const string SHOW = "show run";

	private const string REJECTED_LINE = "username bob secret HUNTER2VALUE";

	private const string RECORDING_REFUSAL = "NetTillerOptions.RedactCommandOutput cannot be used together with a recording of the sessions (NetTillerOptions.SessionLogDirectory, a transcript sink, or DeviceConnectionOptions.TranscriptWriter or TranscriptSink): a recording receives the device text as the device printed it. Turn one of the two off.";

	// One line for each kind of rule: a built-in rule, a rule that a package added, a pattern of the host, a stateful rule, and a line that none of them knows.
	private static readonly string[] _deviceLines = ["enable secret 5 $1$abcd$hashedvalue", "acme-badge BADGEVALUE1", "site-token SITEVALUE2", "section vault", "  entry VAULTVALUE3", "hostname r1"];

	private const string RAW = "enable secret 5 $1$abcd$hashedvalue\nacme-badge BADGEVALUE1\nsite-token SITEVALUE2\nsection vault\n  entry VAULTVALUE3\nhostname r1";

	private const string MASKED = "enable secret 5 <redacted>\nacme-badge <redacted>\nsite-token <redacted>\nsection vault\n  entry <redacted>\nhostname r1";

	private readonly List<ServiceProvider> _providers = [];

	private int _scans;

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (ServiceProvider provider in _providers)
		{
			provider.Dispose();
		}
	}

	private static string Normalized(string? text) => (text ?? string.Empty).Replace("\r\n", "\n", StringComparison.Ordinal).TrimEnd('\n');

	// The rules of the container: a secret-line rule, and a stateful rule that counts how often a redaction begins a scan of it.
	private void AddRules(IConfigRulesBuilder rules) => rules
		.AddSecretLineRule(new SecretLineRule(@"^acme-badge (?<secret>\S+)"))
		.AddStatefulSecretLineRule(new StatefulSecretLineRule("probe-vault", () =>
		{
			_ = Interlocked.Increment(ref _scans);
			return new VaultScan();
		}));

	private ServiceProvider Container(bool redact, Action<NetTillerOptions>? configure = null, Action<CiscoIosScript>? device = null, Action<IServiceCollection>? before = null, Action<INetTillerBuilder>? build = null, Func<IDeviceSessionFactory, ManualTimeProvider, IDeviceSessionFactory>? wrap = null)
	{
		ManualTimeProvider time = new();
		ScriptedDeviceFarm farm = new(time)
		{
			ConfigureCisco = script =>
			{
				script.ShowOutputs[SHOW] = _deviceLines;
				script.RejectedConfig.Add(REJECTED_LINE);
				device?.Invoke(script);
			},
		};
		ServiceCollection services = new();
		services.AddSingleton<TimeProvider>(time);
		services.AddSingleton(wrap?.Invoke(farm.Factory, time) ?? farm.Factory);
		before?.Invoke(services);
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers(
			options =>
			{
				options.DeviceType = "cisco_ios";
				options.Username = "netops";
				options.Password = "pw";
				options.PrivilegedModeSecret = "s3cret";
				options.Port = 22;
				options.RedactCommandOutput = redact;
				options.SecretLinePatterns.Add(@"^site-token (?<secret>\S+)");
				configure?.Invoke(options);
			}).UseSshLikeProtocol();
		_ = builder.ConfigureConfigRules(AddRules);
		build?.Invoke(builder);
		ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
		_providers.Add(provider);
		return provider;
	}

	private static INetTillerClient Client(ServiceProvider provider) => provider.GetRequiredService<INetTillerClient>();

	private static DeviceTarget Target => new(HOST);

	#region Off

	/// <summary>
	/// Verifies that by default the output of a command, of a batch, of a configuration send and of a command on a session of the caller is exactly what the device printed, and that no redaction is run: the stateful rule is never asked for a scan.
	/// </summary>
	[Fact]
	public async Task ByDefault_TheOutputIsAsTheDevicePrintedItAndNothingIsRedacted()
	{
		// Arrange
		ServiceProvider provider = Container(redact: false);
		INetTillerClient client = Client(provider);

		// Act
		CommandResult single = await client.SendCommandAsync(Target, SHOW, cancellationToken: Ct);
		IReadOnlyList<CommandResult> batch = await client.SendCommandsAsync(Target, [SHOW], cancellationToken: Ct);
		ConfigResult config = await client.SendConfigAsync(Target, ["snmp-server community public RO"], cancellationToken: Ct);
		(string Output, string Config, string Entered) session = await client.ExecuteAsync(
			Target,
			async (device, token) =>
			{
				CommandResult result = await device.SendCommandAsync(SHOW, cancellationToken: token);
				string text = await device.GetConfigAsync(ConfigSource.Running, new ConfigRetrievalOptions { Command = SHOW }, token);
				string entered = await device.EnterConfigModeAsync(cancellationToken: token);
				_ = await device.ExitConfigModeAsync(token);
				return (result.Output, text, entered);
			},
			Ct);

		// Assert
		Assert.False(new NetTillerOptions().RedactCommandOutput);
		Assert.Equal(RAW, Normalized(single.Output));
		Assert.Equal(RAW, Normalized(batch[0].Output));
		Assert.Contains("snmp-server community public RO", config.Output, StringComparison.Ordinal);
		Assert.Equal(RAW, Normalized(session.Output));
		Assert.Equal(RAW, Normalized(session.Config));
		Assert.Contains("Enter configuration commands", session.Entered, StringComparison.Ordinal);
		Assert.Equal(0, Volatile.Read(ref _scans));
	}

	#endregion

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

	#region Failures

	/// <summary>
	/// Verifies that the refusal of a configuration line is judged on the raw text, even when the caller's error pattern matches a secret, and that the command, the matched text and the output of the exception are redacted, the matched text being the
	/// whole line that holds the match.
	/// </summary>
	[Fact]
	public async Task SendConfig_ThatTheDeviceRefuses_RedactsTheException()
	{
		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(async () => await Client(Container(redact: true))
			.SendConfigAsync(Target, [REJECTED_LINE], new ConfigOptions { ErrorPattern = "HUNTER2VALUE" }, Ct));

		// Assert
		Assert.Equal("username bob secret <redacted>", failure.Command);
		Assert.Contains("username bob secret <redacted>", failure.MatchedError, StringComparison.Ordinal);
		Assert.DoesNotContain("HUNTER2VALUE", failure.MatchedError, StringComparison.Ordinal);
		Assert.Contains("username bob secret <redacted>", failure.Output, StringComparison.Ordinal);
		Assert.DoesNotContain("HUNTER2VALUE", failure.Output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that with the switch off the exception of a refused line carries the text as before.
	/// </summary>
	[Fact]
	public async Task SendConfig_ThatTheDeviceRefusesWithTheSwitchOff_KeepsTheException()
	{
		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(async () => await Client(Container(redact: false))
			.SendConfigAsync(Target, [REJECTED_LINE], new ConfigOptions { ErrorPattern = "HUNTER2VALUE" }, Ct));

		// Assert
		Assert.Equal(REJECTED_LINE, failure.Command);
		Assert.Equal("HUNTER2VALUE", failure.MatchedError);
	}

	/// <summary>
	/// Verifies that the partial output of a read that timed out is redacted and that its last line, which had not ended, is masked.
	/// </summary>
	[Fact]
	public async Task TimeoutOf_WithTheSwitchOn_RedactsTheTextAndMasksTheUnendedLine()
	{
		// Arrange
		ManualTimeProvider time = new();
		await using ScriptedDeviceTransport transport = new(time);
		SessionContext context = NewContext(transport, time);
		context.OutputRedaction = ConfigRedaction.Default;

		// Act
		DeviceReadTimeoutException timeout = context.TimeoutOf("enable secret 5 hunter2\r\nrouter(config)# acme-partial VAL", TimeSpan.FromSeconds(1));

		// Assert
		Assert.Equal("enable secret 5 <redacted>\r\n<redacted>", timeout.PartialOutput);
	}

	/// <summary>
	/// Verifies that the partial output is redacted before it is cut to the length an exception holds, so a cut never leaves the end of a secret behind.
	/// </summary>
	[Fact]
	public async Task TimeoutOf_OfALongText_RedactsBeforeItCuts()
	{
		// Arrange
		ManualTimeProvider time = new();
		await using ScriptedDeviceTransport transport = new(time);
		SessionContext context = NewContext(transport, time);
		context.OutputRedaction = ConfigRedaction.Default;
		string text = "enable secret 5 SECRETVALUE\n" + new string('a', 8183) + "\n";

		// Act
		DeviceReadTimeoutException timeout = context.TimeoutOf(text, TimeSpan.FromSeconds(1));

		// Assert
		Assert.DoesNotContain("VALUE", timeout.PartialOutput, StringComparison.Ordinal);
		Assert.EndsWith(new string('a', 8183) + "\n", timeout.PartialOutput, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a matched text whose place in the output is not known is not passed on.
	/// </summary>
	[Fact]
	public async Task ScrubMatched_OfAMatchWithoutAPlace_GivesTheMaskOnly()
	{
		// Arrange
		ManualTimeProvider time = new();
		await using ScriptedDeviceTransport transport = new(time);
		SessionContext context = NewContext(transport, time);
		context.OutputRedaction = ConfigRedaction.Default;

		// Act
		string matched = context.ScrubMatched("ZZZVALUE", "hostname r1\n", -1);

		// Assert
		Assert.Equal("<redacted>", matched);
	}

	/// <summary>
	/// Verifies that the whole lines that hold a match of more than one line are given, redacted in their context.
	/// </summary>
	[Fact]
	public async Task ScrubMatched_OfAMatchAcrossLines_GivesTheRedactedLines()
	{
		// Arrange
		ManualTimeProvider time = new();
		await using ScriptedDeviceTransport transport = new(time);
		SessionContext context = NewContext(transport, time);
		context.OutputRedaction = ConfigRedaction.Default;

		const string OUTPUT = "hostname r1\r\nenable secret 5 hunter2\r\n% Invalid input\r\nend\r\n";

		// Act
		string matched = context.ScrubMatched("hunter2\r\n% Invalid", OUTPUT, OUTPUT.IndexOf("hunter2", StringComparison.Ordinal));

		// Assert
		Assert.Equal("enable secret 5 <redacted>\r\n% Invalid input", matched);
	}

	#endregion

	#region The raw channel and the probe

	/// <summary>
	/// Verifies that a raw read is refused with fixed text while the output is redacted, and that a raw write is not.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WithTheSwitchOn_IsRefused()
	{
		// Act
		DeviceUnsupportedException failure = await Client(Container(redact: true)).ExecuteAsync(
			Target,
			static async (session, token) =>
			{
				await session.WriteAsync("\r", token);
				return await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await session.ReadAsync(token));
			},
			Ct);

		// Assert
		Assert.Equal("The raw read of the session is not available while the output is redacted (NetTillerOptions.RedactCommandOutput): a raw read can end in the middle of a line or of a block, which no line rule can redact.", failure.Message);
	}

	/// <summary>
	/// Verifies that with the switch off a raw read works.
	/// </summary>
	[Fact]
	public async Task ReadAsync_WithTheSwitchOff_Reads()
	{
		// Act
		string text = await Client(Container(redact: false)).ExecuteAsync(
			Target,
			static async (session, token) =>
			{
				await session.WriteAsync("\r", token);
				return await session.ReadAsync(token);
			},
			Ct);

		// Assert
		Assert.Contains("router#", text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the prompt of a connection test is redacted.
	/// </summary>
	/// <param name="redact">The switch.</param>
	/// <param name="expected">The prompt.</param>
	[Theory]
	[InlineData(true, "<redacted>>")]
	[InlineData(false, "router>")]
	public async Task TestConnection_RedactsThePromptWhenTheSwitchIsOn(bool redact, string expected)
	{
		// Act
		DeviceProbeResult result = await Client(Container(redact, static options => options.SecretLinePatterns.Add(@"^(?<secret>router)>"))).TestConnectionAsync(Target, Ct);

		// Assert
		Assert.Equal(expected, result.Prompt);
	}

	#endregion

	#region The switch

	/// <summary>
	/// Verifies that the switch does not change the snapshot of the configuration: its hash is the one of the unredacted text, and a snapshot that is not to be redacted holds the text as printed.
	/// </summary>
	[Fact]
	public async Task GetConfig_IsNotChangedByTheSwitch()
	{
		// Arrange
		ConfigRetrievalOptions retrieval = new() { Command = SHOW };

		// Act
		ConfigSnapshot off = await Client(Container(redact: false)).GetConfigAsync(Target, ConfigSource.Running, retrieval, Ct);
		ConfigSnapshot on = await Client(Container(redact: true)).GetConfigAsync(Target, ConfigSource.Running, retrieval, Ct);
		ConfigSnapshot raw = await Client(Container(redact: true, static options => options.RedactConfigSecrets = false)).GetConfigAsync(Target, ConfigSource.Running, retrieval, Ct);

		// Assert
		Assert.Equal(off.Sha256, on.Sha256);
		Assert.Equal(MASKED, Normalized(on.Text));
		Assert.Equal(Normalized(off.Text), Normalized(on.Text));
		Assert.Equal(RAW, Normalized(raw.Text));
	}

	/// <summary>
	/// Verifies that a line that moves the cursor and hides no secret is masked in the output of a command while the output is redacted, and kept in the snapshot of the configuration, which is not command output.
	/// </summary>
	[Fact]
	public async Task ALineThatMovesTheCursor_IsMaskedInCommandOutputOnly()
	{
		// Arrange
		const string REDRAW = "\u001b[0mrouter-view\u001b[11D\u001b[0m redraw";
		INetTillerClient client = Client(Container(redact: true, device: static script => script.ShowOutputs[SHOW] = [REDRAW, "hostname r3"]));

		// Act
		CommandResult output = await client.SendCommandAsync(Target, SHOW, cancellationToken: Ct);
		ConfigSnapshot snapshot = await client.GetConfigAsync(Target, ConfigSource.Running, new ConfigRetrievalOptions { Command = SHOW }, Ct);

		// Assert
		Assert.Equal("<redacted>\nhostname r3", Normalized(output.Output));
		Assert.Equal(REDRAW + "\nhostname r3", Normalized(snapshot.Text));
	}

	/// <summary>
	/// Verifies that the switch is read when the client is made.
	/// </summary>
	/// <param name="atFirst">The value when the client is made.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task TheSwitch_IsReadWhenTheClientIsMade(bool atFirst)
	{
		// Arrange
		ServiceProvider provider = Container(atFirst);
		INetTillerClient client = Client(provider);

		// Act
		provider.GetRequiredService<IOptions<NetTillerOptions>>().Value.RedactCommandOutput = !atFirst;
		CommandResult result = await client.SendCommandAsync(Target, SHOW, cancellationToken: Ct);

		// Assert
		Assert.Equal(atFirst ? MASKED : RAW, Normalized(result.Output));
	}

	/// <summary>
	/// Verifies that the switch belongs to a credential domain: it is on for the keyed domain that sets it and off for the default one.
	/// </summary>
	[Fact]
	public async Task TheSwitch_BelongsToACredentialDomain()
	{
		// Arrange
		ServiceProvider provider = Container(redact: false, build: static builder => builder.Services.AddNetTiller(
			static options =>
			{
				options.DeviceType = "cisco_ios";
				options.Username = "netops";
				options.Password = "pw";
				options.PrivilegedModeSecret = "s3cret";
				options.Port = 22;
				options.RedactCommandOutput = true;
			},
			"lab").UseSshLikeProtocol());

		// Act
		CommandResult plain = await Client(provider).SendCommandAsync(Target, SHOW, cancellationToken: Ct);
		CommandResult lab = await provider.GetRequiredKeyedService<INetTillerClient>("lab").SendCommandAsync(Target, SHOW, cancellationToken: Ct);

		// Assert
		Assert.Equal(RAW, Normalized(plain.Output));
		Assert.Equal("enable secret 5 <redacted>\nacme-badge <redacted>\nsite-token SITEVALUE2\nsection vault\n  entry <redacted>\nhostname r1", Normalized(lab.Output));
	}

	/// <summary>
	/// Verifies that the switch is bound from the configuration.
	/// </summary>
	[Fact]
	public void TheSwitch_IsBoundFromTheConfiguration()
	{
		// Act
		ServiceCollection services = new();
		services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["NetTiller:RedactCommandOutput"] = "true" }).Build());
		_ = services.AddNetTiller("NetTiller");
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.True(provider.GetRequiredService<IOptions<NetTillerOptions>>().Value.RedactCommandOutput);
	}

	/// <summary>
	/// Verifies that the options of a connection carry the redaction while the switch is on, so that the text of a login that fails is redacted too, and nothing while it is off.
	/// </summary>
	/// <param name="redact">The switch.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task ConnectionOptions_CarryTheRedactionOnlyWhileTheSwitchIsOn(bool redact)
	{
		// Arrange
		CapturingSessionFactory? factory = null;
		ServiceProvider provider = Container(redact, wrap: (inner, _) => factory = new CapturingSessionFactory(inner));

		// Act
		_ = await Client(provider).SendCommandAsync(Target, SHOW, cancellationToken: Ct);

		// Assert
		Assert.Equal(redact, factory!.Seen!.OutputRedaction is not null);
	}

	/// <summary>
	/// Verifies that a session factory that builds options of its own does not lose the redaction: the client puts it on the session.
	/// </summary>
	[Fact]
	public async Task ASessionFactoryWithOptionsOfItsOwn_IsStillRedacted()
	{
		// Arrange
		ServiceProvider provider = Container(redact: true, wrap: static (inner, time) => new RebuildingSessionFactory(inner, time));

		// Act
		CommandResult result = await Client(provider).SendCommandAsync(Target, SHOW, cancellationToken: Ct);

		// Assert
		Assert.Equal(MASKED, Normalized(result.Output));
	}

	#endregion

	#region Replies that are not whole

	/// <summary>
	/// Verifies that a quiet-period read that ends inside a line has that line masked, that the session then counts the reply as open, and that such a session is not reused.
	/// </summary>
	[Fact]
	public async Task ATimingReadThatEndsInsideALine_MasksThatLineAndLeavesTheReplyOpen()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = Cisco(time);
		AnswerPartially(transport);
		await using DeviceSession session = await RedactedSessionAsync(time, transport, ConfigRedaction.Default);

		// Act
		CommandResult result = await session.SendCommandAsync("show part", new CommandOptions { ReadUntilQuiet = true }, Ct);

		// Assert
		Assert.Equal("hostname r1\n<redacted>", Normalized(result.Output));
		Assert.True(session.IsReplyOpen);
		Assert.False(session.IsReusable);
	}

	/// <summary>
	/// Verifies that without redaction such a read changes nothing about the session.
	/// </summary>
	[Fact]
	public async Task ATimingReadThatEndsInsideALine_WithoutRedaction_LeavesTheSessionAsItWas()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = Cisco(time);
		AnswerPartially(transport);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, time);

		// Act
		CommandResult result = await session.SendCommandAsync("show part", new CommandOptions { ReadUntilQuiet = true }, Ct);

		// Assert
		Assert.Equal("hostname r1\ntoken-value PARTIAL4", Normalized(result.Output));
		Assert.False(session.IsReplyOpen);
		Assert.True(session.IsReusable);
	}

	/// <summary>
	/// Verifies that the reply after one that was not whole is masked whole, because the rest of that one is in it without the words that came before, and that the reply after it is not.
	/// </summary>
	[Fact]
	public async Task TheReplyAfterOneThatWasNotWhole_IsMaskedWhole()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = Cisco(time);
		AnswerPartially(transport);
		_ = transport.OnRegex("^show next", static _ => [new ScriptChunk("show next\r\n SECRETTAIL\r\nhostname r2\r\nrouter#")]);
		await using DeviceSession session = await RedactedSessionAsync(time, transport, ConfigRedaction.Default);
		_ = await session.SendCommandAsync("show part", new CommandOptions { ReadUntilQuiet = true }, Ct);

		// Act
		CommandResult next = await session.SendCommandAsync("show next", cancellationToken: Ct);
		CommandResult after = await session.SendCommandAsync("show host", cancellationToken: Ct);

		// Assert
		AssertAllMasked(next.Output);
		Assert.Equal("hostname r3", Normalized(after.Output));
		Assert.False(session.IsReplyOpen);
	}

	/// <summary>
	/// Verifies that a key block that a read split between two lines does not show its body in the next reply, which has no marker of the block.
	/// </summary>
	[Fact]
	public async Task TheRestOfABlockThatWasSplitAtALineEnd_IsMasked()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = Cisco(time);
		_ = transport.OnRegex("^show key", static _ => [new ScriptChunk("show key\r\n-----BEGIN RSA PRIVATE KEY-----\r\nAAAAKEYBODY\r\n")]);
		_ = transport.OnRegex("^show next", static _ => [new ScriptChunk("show next\r\nBBBBKEYBODY\r\nrouter#")]);
		await using DeviceSession session = await RedactedSessionAsync(time, transport, ConfigRedaction.Default);

		// Act
		CommandResult first = await session.SendCommandAsync("show key", new CommandOptions { ReadUntilQuiet = true }, Ct);
		CommandResult next = await session.SendCommandAsync("show next", cancellationToken: Ct);

		// Assert
		Assert.DoesNotContain("KEYBODY", first.Output, StringComparison.Ordinal);
		AssertAllMasked(next.Output);
	}

	/// <summary>
	/// Verifies that the output of a configuration send that follows a reply that was not whole is masked.
	/// </summary>
	[Fact]
	public async Task AConfigSendAfterAReplyThatWasNotWhole_IsMaskedWhole()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = Cisco(time);
		AnswerPartially(transport);
		await using DeviceSession session = await RedactedSessionAsync(time, transport, ConfigRedaction.Default);
		_ = await session.EnterConfigModeAsync(cancellationToken: Ct);
		_ = await session.SendCommandAsync("show part", new CommandOptions { ReadUntilQuiet = true }, Ct);

		// Act
		ConfigResult result = await session.SendConfigAsync(["snmp-server location lab"], new ConfigOptions { EnterConfigMode = false, ExitConfigMode = false }, Ct);

		// Assert
		AssertAllMasked(result.Output);
		Assert.False(session.IsReplyOpen);
	}

	/// <summary>
	/// Verifies that the exception of a line that the device refuses after a reply that was not whole carries a masked output.
	/// </summary>
	[Fact]
	public async Task ARefusalAfterAReplyThatWasNotWhole_CarriesAMaskedOutput()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = Cisco(time, static script => script.RejectedConfig.Add("snmp-server location lab"));
		AnswerPartially(transport);
		await using DeviceSession session = await RedactedSessionAsync(time, transport, ConfigRedaction.Default);
		_ = await session.EnterConfigModeAsync(cancellationToken: Ct);
		_ = await session.SendCommandAsync("show part", new CommandOptions { ReadUntilQuiet = true }, Ct);

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(async () => await session.SendConfigAsync(["snmp-server location lab"], new ConfigOptions { EnterConfigMode = false, ExitConfigMode = false }, Ct));

		// Assert
		AssertAllMasked(failure.Output!);
		Assert.Equal("<redacted>", failure.MatchedError);
	}

	/// <summary>
	/// Verifies that the other verbs that hand out a reply follow the same rule.
	/// </summary>
	[Fact]
	public async Task GetConfigAndEnterConfigModeAfterAReplyThatWasNotWhole_AreMaskedWhole()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = Cisco(time);
		AnswerPartially(transport);
		await using DeviceSession session = await RedactedSessionAsync(time, transport, ConfigRedaction.Default);

		// Act
		_ = await session.SendCommandAsync("show part", new CommandOptions { ReadUntilQuiet = true }, Ct);
		string config = await session.GetConfigAsync(ConfigSource.Running, new ConfigRetrievalOptions { Command = "show host" }, Ct);
		_ = await session.SendCommandAsync("show part", new CommandOptions { ReadUntilQuiet = true }, Ct);
		string entered = await session.EnterConfigModeAsync(cancellationToken: Ct);

		// Assert
		AssertAllMasked(config);
		AssertAllMasked(entered);
		Assert.False(session.IsReplyOpen);
	}

	/// <summary>
	/// Verifies that an open reply masks every text of a reply that the context hands out, and that only a reply that holds something closes it.
	/// </summary>
	[Fact]
	public async Task AnOpenReply_MasksEveryReplyTextAndIsClosedByAReplyOnly()
	{
		// Arrange
		ManualTimeProvider time = new();
		await using ScriptedDeviceTransport transport = new(time);
		SessionContext context = NewContext(transport, time);
		context.LeaveReplyOpen();
		bool openWithoutRedaction = context.ReplyOpen;
		context.OutputRedaction = ConfigRedaction.Default;
		context.LeaveReplyOpen();

		// Act
		string nothing = context.TakeReply(string.Empty);
		bool stillOpen = context.ReplyOpen;
		string exceptionOutput = context.ScrubReply("hostname r1");
		string? partial = context.TimeoutOf("hostname r1\n", TimeSpan.FromSeconds(1)).PartialOutput;
		string reply = context.TakeReply("hostname r1");
		string next = context.TakeReply("hostname r1");

		// Assert
		Assert.False(openWithoutRedaction);
		Assert.Equal(string.Empty, nothing);
		Assert.True(stillOpen);
		Assert.Equal("<redacted>", exceptionOutput);
		Assert.Equal("<redacted>\n", partial);
		Assert.Equal("<redacted>", reply);
		Assert.Equal("hostname r1", next);
	}

	/// <summary>
	/// Verifies that a raw write leaves the reply open, and that the line written is remembered, so a later repetition of it behind a prompt is masked.
	/// </summary>
	[Fact]
	public async Task WriteAsync_LeavesTheReplyOpenAndRemembersTheLine()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = Cisco(time, static script => script.ShowOutputs["show history"] = ["  1 router#acme-badge WRITESECRET"]);
		await using DeviceSession session = await RedactedSessionAsync(time, transport, new ConfigRedaction(expressions: [new Regex(@"^acme-badge (?<secret>\S+)", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1))]));

		// Act
		await session.WriteAsync("acme-badge WRITESECRET\n", Ct);
		bool open = session.IsReplyOpen;
		CommandResult first = await session.SendCommandAsync("show host", cancellationToken: Ct);
		CommandResult history = await session.SendCommandAsync("show history", cancellationToken: Ct);

		// Assert
		Assert.True(open);
		AssertAllMasked(first.Output);
		Assert.Equal("  1 router#acme-badge <redacted>", Normalized(history.Output));
	}

	/// <summary>
	/// Verifies that a failure that can leave a reply unread leaves it open, and that one that leaves the shell at its prompt does not.
	/// </summary>
	[Fact]
	public async Task AFailedOperation_LeavesTheReplyOpenUnlessTheShellIsAtItsPrompt()
	{
		// Arrange
		ManualTimeProvider time = new();
		await using DeviceSession session = await RedactedSessionAsync(time, Cisco(time), ConfigRedaction.Default);

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await session.RunDriverAsync<string>(static (_, _) => throw new DeviceUnsupportedException("not here"), Ct));
		bool afterARefusal = session.IsReplyOpen;
		_ = await Assert.ThrowsAsync<IOException>(async () => await session.RunDriverAsync<string>(static (_, _) => throw new IOException("gone"), Ct));

		// Assert
		Assert.False(afterARefusal);
		Assert.True(session.IsReplyOpen);
	}

	#endregion

	#region Redaction that fails

	/// <summary>
	/// Verifies that a rule that throws after a configuration was written masks the output instead of failing the send, so the change is not reported as not made.
	/// </summary>
	[Fact]
	public async Task AThrowingRuleAfterASend_MasksTheOutput()
	{
		// Arrange
		ManualTimeProvider time = new();
		await using DeviceSession session = await RedactedSessionAsync(time, Cisco(time), Throwing());

		// Act
		ConfigResult result = await session.SendConfigAsync(["snmp-server location lab"], cancellationToken: Ct);

		// Assert
		AssertAllMasked(result.Output);
		Assert.Equal(1, session.ConfigLinesSent);
	}

	/// <summary>
	/// Verifies that a rule that throws while a timeout is reported leaves the timeout what it is, with a masked partial output.
	/// </summary>
	[Fact]
	public async Task AThrowingRuleDuringATimeout_KeepsTheTimeout()
	{
		// Arrange
		ManualTimeProvider time = new();
		await using ScriptedDeviceTransport transport = new(time);
		SessionContext context = NewContext(transport, time);
		context.OutputRedaction = Throwing();

		// Act
		DeviceReadTimeoutException timeout = context.TimeoutOf("hostname r1\r\nmore", TimeSpan.FromSeconds(1));

		// Assert
		Assert.Equal("<redacted>\r\n<redacted>", timeout.PartialOutput);
	}

	#endregion

	#region Driver operations, refusals and bounds

	/// <summary>
	/// Verifies that the text that a commit, an operation that a driver built and a save return is redacted, and that an operation whose result is not text is refused.
	/// </summary>
	[Fact]
	public async Task DriverOperationsAndSave_AreRedactedOrRefused()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = Cisco(time);
		_ = transport.OnRegex("^(?:write memory|copy running-config startup-config)", static match => [new ScriptChunk(match.Value + "\r\nenable secret 5 SAVEDSECRET\r\n[OK]\r\nrouter#")]);
		await using DeviceSession session = await RedactedSessionAsync(time, transport, ConfigRedaction.Default);

		// Act
		string commit = await session.CommitWithAsync(static (_, _) => ValueTask.FromResult("enable secret 5 DRIVERSECRET"), null, null, Ct);
		string ran = await session.RunDriverAsync(static (_, _) => ValueTask.FromResult("enable secret 5 DRIVERSECRET"), Ct);
		string saved = await session.SaveConfigAsync(cancellationToken: Ct);
		DeviceUnsupportedException refused = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await session.RunDriverAsync(static (_, _) => ValueTask.FromResult(1), Ct));

		// Assert
		Assert.Equal("enable secret 5 <redacted>", commit);
		Assert.Equal("enable secret 5 <redacted>", ran);
		Assert.Contains("enable secret 5 <redacted>", saved, StringComparison.Ordinal);
		Assert.DoesNotContain("SAVEDSECRET", saved, StringComparison.Ordinal);
		Assert.Equal("This driver operation is not available while the output is redacted (NetTillerOptions.RedactCommandOutput): its result is not text, so what it takes from the device cannot be redacted.", refused.Message);
	}

	/// <summary>
	/// Verifies that the matched text of a save that the device refuses is the whole line that holds the match, redacted.
	/// </summary>
	[Fact]
	public async Task ARefusedSave_GivesTheWholeRedactedLineAsTheMatch()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = Cisco(time);
		_ = transport.OnRegex("^(?:write memory|copy running-config startup-config)", static match => [new ScriptChunk(match.Value + "\r\n% Error: token SAVEVALUE rejected\r\nrouter#")]);
		await using DeviceSession session = await RedactedSessionAsync(time, transport, new ConfigRedaction(expressions: [new Regex(@"token (?<secret>\S+)", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1))]));

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(async () => await session.SaveConfigAsync(cancellationToken: Ct));

		// Assert
		Assert.Equal("% Error: token <redacted> rejected", failure.MatchedError);
	}

	/// <summary>
	/// Verifies that the matched text of a commit that the device refuses is the whole line that holds the match, redacted.
	/// </summary>
	[Fact]
	public async Task ARefusedCommit_GivesTheWholeRedactedLineAsTheMatch()
	{
		// Arrange
		ManualTimeProvider time = new();
		CandidateDevice device = new(time) { CommitRefusal = "Commit failed: interface eth9 does not exist" };
		PlatformDescriptor descriptor = CandidateDescriptors.Base() with
		{
			ErrorPatterns = [.. CandidateDescriptors.Base().ErrorPatterns, new ErrorPattern { Pattern = "Commit failed", Scope = ErrorScope.Commit, Origin = PatternOrigin.Capture, Source = "the scripted test device" }],
		};
		await using DeviceSession session = await CandidateDescriptors.OpenAsync(descriptor, device, time);
		session.RedactOutputWith(new ConfigRedaction(expressions: [new Regex(@"interface (?<secret>\S+) does", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1))]));

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(async () => await session.CommitAsync(cancellationToken: Ct));

		// Assert
		Assert.Equal("Commit failed: interface <redacted> does not exist", failure.MatchedError);
	}

	/// <summary>
	/// Verifies that the match that is given is the one at the place that matched, not a later line that holds the same text.
	/// </summary>
	[Fact]
	public async Task ScrubMatched_OfATextThatOccursTwice_GivesTheLineAtThePlace()
	{
		// Arrange
		ManualTimeProvider time = new();
		await using ScriptedDeviceTransport transport = new(time);
		SessionContext context = NewContext(transport, time);
		context.OutputRedaction = ConfigRedaction.Default;
		const string OUTPUT = "enable secret 5 hunter2 BOOM\r\nBOOM later\r\n";

		// Act
		string matched = context.ScrubMatched("BOOM", OUTPUT, OUTPUT.IndexOf("BOOM", StringComparison.Ordinal));

		// Assert
		Assert.Equal("enable secret 5 <redacted> BOOM", matched);
	}

	/// <summary>
	/// Verifies that the redaction that a session is given when it is opened covers the setup of the session, before the client could set it.
	/// </summary>
	[Fact]
	public async Task ASetupThatTimesOut_HasARedactedPartialOutput()
	{
		// Arrange
		ManualTimeProvider time = new();
		await using ScriptedDeviceTransport transport = new(time) { Responder = static _ => [] };
		_ = transport.Emit("enable secret 5 SETUPSECRET\r\npartial");
		DeviceConnectionOptions options = new()
		{
			Host = "device.example.com",
			Port = 22,
			DeviceType = "cisco_ios",
			Username = "netops",
			Password = TestSessions.PASSWORD,
			TimeProvider = time,
			DriverRegistry = AllDrivers.Registry,
			Transport = TransportDescriptor.ForSshLike(),
			OutputRedaction = ConfigRedaction.Default,
		};

		// Act
		DeviceReadTimeoutException timeout = await Assert.ThrowsAsync<DeviceReadTimeoutException>(async () => await DeviceSession.CreateAsync(transport, options, Ct));

		// Assert
		Assert.Contains("enable secret 5 <redacted>", timeout.PartialOutput, StringComparison.Ordinal);
		Assert.DoesNotContain("SETUPSECRET", timeout.PartialOutput, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the parse error of a parser, which can quote what it was given, is made from the redacted text.
	/// </summary>
	[Fact]
	public async Task SendCommand_WithAParseError_QuotesTheRedactedTextOnly()
	{
		// Arrange
		ServiceProvider provider = Container(redact: true, before: static services => services.AddSingleton<ICliOutputParser>(new QuotingFailureParser()));

		// Act
		CommandResult result = await Client(provider).SendCommandAsync(Target, SHOW, new CommandOptions { ParseOutput = true }, Ct);

		// Assert
		Assert.Contains("acme-badge <redacted>", result.ParseError, StringComparison.Ordinal);
		Assert.DoesNotContain("BADGEVALUE1", result.ParseError, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the snapshot switch is read when the client is made.
	/// </summary>
	/// <param name="atFirst">The value when the client is made.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task TheSnapshotSwitch_IsReadWhenTheClientIsMade(bool atFirst)
	{
		// Arrange
		ServiceProvider provider = Container(redact: false, options => options.RedactConfigSecrets = atFirst);
		INetTillerClient client = Client(provider);

		// Act
		provider.GetRequiredService<IOptions<NetTillerOptions>>().Value.RedactConfigSecrets = !atFirst;
		ConfigSnapshot snapshot = await client.GetConfigAsync(Target, ConfigSource.Running, new ConfigRetrievalOptions { Command = SHOW }, Ct);

		// Assert
		Assert.Equal(atFirst ? MASKED : RAW, Normalized(snapshot.Text));
	}

	/// <summary>
	/// Verifies that a configuration line that holds the mask is refused before anything is written, a dry run included, while the output is redacted.
	/// </summary>
	/// <param name="dryRun">Whether the send is a dry run.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ALineThatHoldsTheMask_IsRefusedWhileTheOutputIsRedacted(bool dryRun)
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = Cisco(time);
		await using DeviceSession session = await RedactedSessionAsync(time, transport, ConfigRedaction.Default);
		int written = transport.Writes.Count;

		// Act
		ArgumentException refused = await Assert.ThrowsAsync<ArgumentException>(async () => await session.SendConfigAsync(["snmp-server community <redacted> RO"], new ConfigOptions { DryRun = dryRun }, Ct));

		// Assert
		Assert.StartsWith("A configuration line holds the mask of the redaction, so it is a redacted copy and not the line the device had; nothing was sent.", refused.Message, StringComparison.Ordinal);
		Assert.Equal("commands", refused.ParamName);
		Assert.Equal(written, transport.Writes.Count);
	}

	/// <summary>
	/// Verifies that without redaction a line that holds the mask is sent as any other.
	/// </summary>
	[Fact]
	public async Task ALineThatHoldsTheMask_IsSentWhileTheOutputIsNotRedacted()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = Cisco(time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, time);

		// Act
		_ = await session.SendConfigAsync(["snmp-server community <redacted> RO"], cancellationToken: Ct);

		// Assert
		Assert.Contains(transport.Writes, static write => write.StartsWith("snmp-server community <redacted> RO", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a session remembers at most the stated number of sent lines that hold a secret, refuses more, and counts a line once.
	/// </summary>
	[Fact]
	public async Task NoteSentLines_BeyondTheCountItCanRemember_IsRefused()
	{
		// Arrange
		ManualTimeProvider time = new();
		await using ScriptedDeviceTransport transport = new(time);
		SessionContext context = NewContext(transport, time);
		context.OutputRedaction = new ConfigRedaction(expressions: [new Regex(@"^kk (?<secret>\S+)", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1))]);
		context.NoteSentLines(Enumerable.Range(0, 1024).Select(static index => "kk " + index.ToString(CultureInfo.InvariantCulture)));
		context.NoteSentLines(["kk 1"]);

		// Act
		DeviceUnsupportedException refused = Assert.Throws<DeviceUnsupportedException>(() => context.NoteSentLines(["kk more"]));

		// Assert
		Assert.Equal("The session already remembers as many sent lines that hold a secret as it can mask in later replies, so nothing was sent. Open a new session, or send fewer lines at once.", refused.Message);
		Assert.Equal(1024, context.RememberedLineCount);
	}

	/// <summary>
	/// Verifies that the characters that are remembered are bounded too.
	/// </summary>
	[Fact]
	public async Task NoteSentLines_BeyondTheCharactersItCanRemember_IsRefused()
	{
		// Arrange
		ManualTimeProvider time = new();
		await using ScriptedDeviceTransport transport = new(time);
		SessionContext context = NewContext(transport, time);
		context.OutputRedaction = new ConfigRedaction(expressions: [new Regex(@"^kk(?<secret>\d)", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1))]);
		context.NoteSentLines(["kk1" + new string('x', 130000), "kk2" + new string('x', 130000)]);

		// Act
		_ = Assert.Throws<DeviceUnsupportedException>(() => context.NoteSentLines(["kk3" + new string('x', 5000)]));

		// Assert
		Assert.Equal(2, context.RememberedLineCount);
	}

	/// <summary>
	/// Verifies that a configuration send that the session cannot remember is refused before its first line, and that a closed session remembers nothing.
	/// </summary>
	[Fact]
	public async Task ASendThatCannotBeRemembered_WritesNothing_AndACloseForgetsTheLines()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = Cisco(time);
		DeviceSession session = await RedactedSessionAsync(time, transport, new ConfigRedaction(expressions: [new Regex(@"^kk (?<secret>\S+)", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1))]));
		string[] tooMany = [.. Enumerable.Range(0, 1025).Select(static index => "kk " + index.ToString(CultureInfo.InvariantCulture))];

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await session.SendConfigAsync(tooMany, cancellationToken: Ct));
		bool wroteALine = transport.Writes.Any(static write => write.StartsWith("kk ", StringComparison.Ordinal) || write.StartsWith("configure", StringComparison.Ordinal));
		_ = await session.SendCommandAsync("kk 1", cancellationToken: Ct);
		int remembered = session.RememberedLineCount;
		await session.DisposeAsync();

		// Assert
		Assert.False(wroteALine);
		Assert.Equal(1, remembered);
		Assert.Equal(0, session.RememberedLineCount);
	}

	#endregion

	#region Terminal control characters

	/// <summary>
	/// Verifies that the echo of a sent line is found when control characters split it behind a prompt.
	/// </summary>
	[Fact]
	public async Task AnEchoThatControlCharactersSplit_IsMaskedWhole()
	{
		// Arrange
		ManualTimeProvider time = new();
		await using ScriptedDeviceTransport transport = new(time);
		SessionContext context = NewContext(transport, time);
		context.OutputRedaction = new ConfigRedaction(expressions: [new Regex(@"^kk (?<secret>\S+)", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1))]);
		context.NoteSentLines(["kk abc"]);

		// Act
		string echoed = context.Emit("r#k\u001b[0mk abc\r\n");

		// Assert
		Assert.Equal("<redacted>\r\n", echoed);
	}

	/// <summary>
	/// Verifies what the tracker of raw lines takes for a line that a lone carriage return splits: every part of it, across chunks, and nothing of a line that only line ends end.
	/// </summary>
	[Fact]
	public void RawLineTracker_HidesWhatFollowsALoneReturn()
	{
		// Arrange
		RawLineTracker tracker = new();

		// Act
		tracker.Scan("password \rhun");
		tracker.Scan("ter2\r\nhostname r1\r\r\n\n\rafter line end\r");
		tracker.Scan("\nend\rtail");

		// Assert
		Assert.True(Hidden(tracker, "hunter2"));
		Assert.True(Hidden(tracker, "tail"));
		Assert.False(Hidden(tracker, "hostname r1"));
		Assert.False(Hidden(tracker, "after line end"));
		Assert.True(Hidden(tracker, "password"));
		Assert.True(Hidden(tracker, "end"));
		Assert.False(Hidden(tracker, "   "));
		tracker.Forget();
		Assert.False(tracker.Any);
	}

	/// <summary>
	/// Verifies that every part of a split line is hidden, that a line with a sequence that can rewrite it is hidden in whatever form a part of it is handed out, and that the parts of a split line are not recognised in another order, while a line that only changes colours is not hidden.
	/// </summary>
	[Fact]
	public void RawLineTracker_HidesEveryPartOfALineThatIsSplitOrCanBeRewritten()
	{
		// Arrange
		RawLineTracker tracker = new();

		// Act
		tracker.Scan("split one\rsplit two\r\nabc\u001b[5Gdef ghi\r\n\u001b[1mcoloured\u001b[0m\r\n");

		// Assert
		Assert.True(Hidden(tracker, "split one"));
		Assert.True(Hidden(tracker, "split two"));
		Assert.False(Hidden(tracker, "two split"));
		Assert.True(Hidden(tracker, "abcdef"));
		Assert.True(Hidden(tracker, "ghi"));
		Assert.True(Hidden(tracker, "def\u001b[0m ghi\r"));
		Assert.False(Hidden(tracker, "coloured"));
		Assert.False(Hidden(tracker, "hi abc"));
	}

	/// <summary>
	/// Verifies that the tracker says it no longer knows what was rewritten when a piece of a split line is longer than it keeps: a cut piece would match no line, so every line has to count.
	/// </summary>
	/// <param name="length">The length of the piece that follows the lone return.</param>
	/// <param name="overflows">Whether the tracker has to give up.</param>
	[Theory]
	[InlineData(65536, false)]
	[InlineData(65537, true)]
	public void RawLineTracker_APieceLongerThanItKeeps_Overflows(int length, bool overflows)
	{
		// Arrange
		RawLineTracker tracker = new();

		// Act
		tracker.Scan("password \r" + new string('v', length));
		bool whileOpen = tracker.Overflowed;
		tracker.Scan("\n");

		// Assert
		Assert.Equal(overflows, whileOpen);
		Assert.Equal(overflows, tracker.Overflowed);
	}

	/// <summary>
	/// Verifies that a line that is too long to keep matters only when something in it can rewrite it.
	/// </summary>
	[Fact]
	public void RawLineTracker_ALongLine_OverflowsOnlyWhenItCanBeRewritten()
	{
		// Arrange
		RawLineTracker plain = new();
		RawLineTracker rewritten = new();

		// Act
		plain.Scan(new string('v', 70000) + "\r\n");
		rewritten.Scan(new string('v', 70000) + "\b\r\n");

		// Assert
		Assert.False(plain.Overflowed);
		Assert.False(plain.Any);
		Assert.True(rewritten.Overflowed);
	}

	/// <summary>
	/// Verifies that the tracker gives up when more lines were rewritten, or more text, than it keeps, and starts afresh once it is told to forget.
	/// </summary>
	/// <param name="lines">The number of rewritten lines.</param>
	/// <param name="width">The number of characters of each line.</param>
	/// <param name="overflows">Whether the tracker has to give up.</param>
	[Theory]
	[InlineData(4096, 4, false)]
	[InlineData(4097, 4, true)]
	[InlineData(16, 65000, false)]
	[InlineData(17, 65000, true)]
	public void RawLineTracker_MoreThanItKeeps_Overflows(int lines, int width, bool overflows)
	{
		// Arrange
		RawLineTracker tracker = new();
		string line = new string('v', width) + "\b\r\n";

		// Act
		for (int index = 0; index < lines; index++)
		{
			tracker.Scan(line);
		}

		bool overflowed = tracker.Overflowed;
		tracker.Forget();

		// Assert
		Assert.Equal(overflows, overflowed);
		Assert.False(tracker.Any);
	}

	/// <summary>
	/// Verifies that a secret of the session that the engine masks in what it hands out does not stop a rewritten line from being recognised.
	/// </summary>
	[Fact]
	public void RawLineTracker_ARewrittenLineWithASecretOfTheSession_IsRecognisedMasked()
	{
		// Arrange
		RawLineTracker tracker = new();
		tracker.Scan("one s3cret two\u001b[1G\r\nthr s3\u001b[0mcret four\b\r\n");

		// Act
		IReadOnlyList<string> hidden = tracker.HiddenKeys(static text => text.Replace("s3cret", "********", StringComparison.Ordinal));

		// Assert
		Assert.True(RawLineTracker.Shows(hidden, "one ******** two"));
		Assert.True(RawLineTracker.Shows(hidden, "thr ******** four"));
	}

	private static bool Hidden(RawLineTracker tracker, string line) =>
		RawLineTracker.Shows(tracker.HiddenKeys(static text => text), line);

	/// <summary>
	/// Verifies that a value that the device split from its keyword with a carriage return that ends no line is masked, and that the next operation does not remember it.
	/// </summary>
	[Fact]
	public async Task ALineThatALoneReturnSplitOff_IsMaskedForThatOperation()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = Cisco(time, static script =>
		{
			script.ShowOutputs["show pw"] = ["password: \rLONEVALUE", "hostname r1"];
			script.ShowOutputs["show again"] = ["LONEVALUE"];
		});
		await using DeviceSession session = await RedactedSessionAsync(time, transport, ConfigRedaction.Default);

		// Act
		CommandResult split = await session.SendCommandAsync("show pw", cancellationToken: Ct);
		CommandResult again = await session.SendCommandAsync("show again", cancellationToken: Ct);

		// Assert
		Assert.DoesNotContain("LONEVALUE", split.Output, StringComparison.Ordinal);
		Assert.Contains("hostname r1", split.Output, StringComparison.Ordinal);
		Assert.Equal("LONEVALUE", Normalized(again.Output));
	}

	/// <summary>
	/// Verifies that a line that the device rewrites with a carriage return, a backspace or a terminal sequence hands out none of the value it hides, while the other lines of the output are kept.
	/// </summary>
	/// <param name="line">The line as the device writes it.</param>
	[Theory]
	[InlineData("zzzz-server community HIDDENVALUE RO\rsnmp")]
	[InlineData("snmp-server comm\u001b7x\u001b8unity HIDDENVALUE RO")]
	[InlineData("snmp-server commux\bnity HIDDENVALUE RO")]
	[InlineData("password \u001b[5G HIDDENVALUE")]
	public async Task ARewrittenLine_HandsOutNothingOfTheValueItHides(string line)
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = Cisco(time, script => script.ShowOutputs["show rewritten"] = [line, "hostname r1"]);
		await using DeviceSession session = await RedactedSessionAsync(time, transport, ConfigRedaction.Default);

		// Act
		CommandResult result = await session.SendCommandAsync("show rewritten", cancellationToken: Ct);

		// Assert
		Assert.DoesNotContain("HIDDENVALUE", result.Output, StringComparison.Ordinal);
		Assert.Contains("hostname r1", result.Output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that on a platform whose escape sequences are taken out of what it prints, a line that a sequence rewrites, splits or shortens is judged as the device wrote it.
	/// </summary>
	/// <param name="line">The line as the device writes it.</param>
	/// <param name="value">The value that must not be handed out.</param>
	[Theory]
	[InlineData("Xite-token HIDDENVALUE\u001b[1Gs", "HIDDENVALUE")]
	[InlineData("snmp-server community\u001bEHIDDENVALUE", "HIDDENVALUE")]
	[InlineData("snmp-server community\u001b[1LHIDDENVALUE", "HIDDENVALUE")]
	[InlineData("zz s3cret TOKENVALUE\u001b[1G", "TOKENVALUE")]
	public async Task ARewrittenLineOfAPlatformThatStripsSequences_HandsOutNothingOfTheValue(string line, string value)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(line);
		ManualTimeProvider time = new();
		LinuxShellScript shell = new();
		shell.Outputs["show-rewritten"] = [line, "hostname r1"];
		ScriptedDeviceTransport transport = shell.Attach(time);
		await using DeviceSession session = await TestSessions.OpenAsync("linux", transport, time);
		session.RedactOutputWith(new ConfigRedaction(expressions: [new Regex(@"^site-token (?<secret>\S+)", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1))]));

		// Act
		CommandResult result = await session.SendCommandAsync("show-rewritten", cancellationToken: Ct);

		// Assert
		Assert.DoesNotContain(value, result.Output, StringComparison.Ordinal);
		Assert.Contains("hostname r1", result.Output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a carriage return with nothing shown before it on its line, as a shell writes one after it turns bracketed paste off, masks nothing of the line that follows it.
	/// </summary>
	/// <param name="line">The line as the device writes it.</param>
	[Theory]
	[InlineData("\u001b[?2004l\rlab-host")]
	[InlineData("\u001b[1m\u001b[0m\rlab-host")]
	[InlineData("  \t\rlab-host")]
	[InlineData("\u001b[?2004l \r\u001b[0m\rlab-host")]
	public async Task AReturnWithNothingShownBeforeIt_MasksNothing(string line)
	{
		// Arrange
		ManualTimeProvider time = new();
		LinuxShellScript shell = new();
		shell.Outputs["hostname"] = [line];
		ScriptedDeviceTransport transport = shell.Attach(time);
		await using DeviceSession session = await TestSessions.OpenAsync("linux", transport, time);
		session.RedactOutputWith(ConfigRedaction.Default);

		// Act
		CommandResult result = await session.SendCommandAsync("hostname", cancellationToken: Ct);

		// Assert
		Assert.Contains("lab-host", result.Output, StringComparison.Ordinal);
		Assert.DoesNotContain("<redacted>", result.Output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a carriage return after shown text still masks what follows it, that a sequence that can rewrite the line still masks it, and that a secret that follows a return with nothing before it is masked by the rules.
	/// </summary>
	/// <param name="line">The line as the device writes it.</param>
	[Theory]
	[InlineData("visible\rHIDDENVALUE")]
	[InlineData("\u001b[?2004lx\rHIDDENVALUE")]
	[InlineData("\u001b[K\rHIDDENVALUE")]
	[InlineData("\u001b[?2004l\renable secret 5 HIDDENVALUE")]
	public async Task AReturnThatCanHideSomething_StillMasks(string line)
	{
		// Arrange
		ManualTimeProvider time = new();
		LinuxShellScript shell = new();
		shell.Outputs["hostname"] = [line, "hostname r1"];
		ScriptedDeviceTransport transport = shell.Attach(time);
		await using DeviceSession session = await TestSessions.OpenAsync("linux", transport, time);
		session.RedactOutputWith(ConfigRedaction.Default);

		// Act
		CommandResult result = await session.SendCommandAsync("hostname", cancellationToken: Ct);

		// Assert
		Assert.DoesNotContain("HIDDENVALUE", result.Output, StringComparison.Ordinal);
		Assert.Contains("hostname r1", result.Output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a line that showed text before what the tracker was told to forget still splits at a return that comes later, and that the next line starts with nothing shown.
	/// </summary>
	[Fact]
	public void RawLineTracker_ALineThatShowedText_StaysShownAcrossForgettingUntilItEnds()
	{
		// Arrange
		RawLineTracker tracker = new();
		tracker.Scan("lab-host:~$ ");
		tracker.Forget();

		// Act
		tracker.Scan("\rafter\r\n\u001b[?2004l\rfresh\r\n");

		// Assert
		Assert.True(Hidden(tracker, "after"));
		Assert.False(Hidden(tracker, "fresh"));
	}

	/// <summary>
	/// Verifies that a line that was too long to keep counts as one that showed text: what the tracker cut can have held a keyword.
	/// </summary>
	[Fact]
	public void RawLineTracker_AReturnAfterALineThatWasCut_IsNotTakenForOneWithNothingShownBeforeIt()
	{
		// Arrange
		RawLineTracker tracker = new();
		RawLineTracker forgotten = new();

		// Act
		tracker.Scan(new string(' ', 70000) + "password \rVALUE\r\n");
		forgotten.Scan(new string(' ', 70000) + "password ");
		forgotten.Forget();
		forgotten.Scan("\rVALUE\r\n");

		// Assert
		Assert.True(tracker.Overflowed);
		Assert.True(Hidden(forgotten, "VALUE"));
	}

	/// <summary>
	/// Verifies that when a device rewrites more than the session can keep track of, every line of the output is masked.
	/// </summary>
	[Fact]
	public async Task MoreRewritingThanTheSessionKeeps_MasksEveryLine()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = Cisco(time, static script => script.ShowOutputs["show long"] = [new string('v', 70000) + "\b", "hostname r1"]);
		await using DeviceSession session = await RedactedSessionAsync(time, transport, ConfigRedaction.Default);

		// Act
		CommandResult result = await session.SendCommandAsync("show long", cancellationToken: Ct);

		// Assert
		AssertAllMasked(result.Output);
	}

	/// <summary>
	/// Verifies that what was learned about a line stays while the line is still buffered: text that arrived behind a prompt is handed out by the next operation, and is masked there too.
	/// </summary>
	[Fact]
	public async Task ARewrittenLineThatTheNextOperationHandsOut_IsStillMasked()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = Cisco(time);
		await using DeviceSession session = await RedactedSessionAsync(time, transport, ConfigRedaction.Default);
		string prompt = session.BasePrompt + "#";
		_ = transport.OnRegex("^show retain", _ => [new ScriptChunk("show retain\r\nhostname r1\r\n" + prompt + "\r\nLOG: \rRETAINEDVALUE\r\n")]);

		// Act
		CommandResult first = await session.SendCommandAsync("show retain", new CommandOptions { ReplyEndPattern = Regex.Escape(prompt) }, Ct);
		CommandResult next = await session.SendCommandAsync("show host", new CommandOptions { RefreshPrompt = false, VerifyCommandEcho = false }, Ct);

		// Assert
		Assert.Contains("hostname r1", first.Output, StringComparison.Ordinal);
		Assert.Contains("hostname r3", next.Output, StringComparison.Ordinal);
		Assert.Contains("<redacted>", next.Output, StringComparison.Ordinal);
		Assert.DoesNotContain("RETAINEDVALUE", first.Output + next.Output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a line that its raw text and what the engine makes of it can read differently hands out nothing of the value it hides, while the other lines of the output are kept: a value behind a sequence that is never ended,
	/// behind the tabs of a line that a carriage return writes over, or around a sequence that stands in another or that a backspace completes.
	/// </summary>
	/// <param name="deviceType">A platform that keeps escape sequences, or one that takes them out.</param>
	/// <param name="line">The line as the device writes it, with the value written as HIDDEN and VALUE.</param>
	[Theory]
	[InlineData("cisco_ios", "snmp-server community \u001b]\rHIDDENVALUE")]
	[InlineData("linux", "snmp-server community \u001b]\rHIDDENVALUE")]
	[InlineData("cisco_ios", "snmp-server community \u001b]0;\rHIDDENVALUE\r\u0007")]
	[InlineData("linux", "snmp-server community \u001b]0;\rHIDDENVALUE\r\u0007")]
	[InlineData("cisco_ios", "password \rHIDDEN\u001b[\u001b[0mmVALUE")]
	[InlineData("linux", "password \rHIDDEN\u001b[\u001b[0mmVALUE")]
	[InlineData("cisco_ios", "\t\t HIDDENVALUE\renable password")]
	[InlineData("linux", "\t\t HIDDENVALUE\renable password")]
	[InlineData("cisco_ios", "password \rHIDDEN\u001b[\bmVALUE")]
	[InlineData("linux", "password \rHIDDEN\u001b[\bmVALUE")]
	[InlineData("linux", "x\u001b] \u001bEHIDDEN\u001b[\u001b[0mmVALUE")]
	[InlineData("cisco_ios", "password \u001b]0;HIDDENVALUE")]
	[InlineData("linux", "password \u001b]0;HIDDENVALUE")]
	public async Task ALineThatCanBeReadTwoWays_HandsOutNothingOfTheValue(string deviceType, string line)
	{
		// Arrange
		ManualTimeProvider time = new();
		string[] lines = [line, "hostname r1"];
		LinuxShellScript shell = new();
		shell.Outputs["show-two-ways"] = lines;
		ScriptedDeviceTransport transport = string.Equals(deviceType, "linux", StringComparison.Ordinal) ? shell.Attach(time) : Cisco(time, script => script.ShowOutputs["show-two-ways"] = lines);
		await using DeviceSession session = await TestSessions.OpenAsync(deviceType, transport, time);
		session.RedactOutputWith(ConfigRedaction.Default);

		// Act
		CommandResult result = await session.SendCommandAsync("show-two-ways", cancellationToken: Ct);

		// Assert
		Assert.DoesNotContain("HIDDEN", result.Output, StringComparison.Ordinal);
		Assert.DoesNotContain("VALUE", result.Output, StringComparison.Ordinal);
		Assert.Contains("hostname r1", result.Output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a line stays masked where the engine splits it and joins it again for a reader: the line end that a sequence brings with it is the Enter key of the session, which can be a carriage return.
	/// </summary>
	[Fact]
	public async Task ALineThatASequenceSplitsWithACarriageReturn_IsStillMasked()
	{
		// Arrange
		ManualTimeProvider time = new();
		LinuxShellScript shell = new();
		shell.Outputs["show-joined"] = ["zz HID\u001bEDENVALUE", "hostname r1"];
		ScriptedDeviceTransport transport = shell.Attach(time);
		await using DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("linux", time, enterSequence: "\r"));
		session.RedactOutputWith(ConfigRedaction.Default);

		// Act
		CommandResult result = await session.SendCommandAsync("show-joined", cancellationToken: Ct);

		// Assert
		Assert.DoesNotContain("DENVALUE", result.Output, StringComparison.Ordinal);
		Assert.Contains("hostname r1", result.Output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a line stays masked where the engine makes no line end of a carriage return that ends none, so that the pieces of the line are handed out as one.
	/// </summary>
	[Fact]
	public async Task ARewrittenLineThatIsHandedOutAsOneLine_IsStillMasked()
	{
		// Arrange
		ManualTimeProvider time = new();
		LinuxShellScript shell = new();
		shell.Outputs["show-whole"] = ["zz\rHID\u001b[1GDENVALUE", "hostname r1"];
		ScriptedDeviceTransport transport = shell.Attach(time);
		await using DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("linux", time, normalizeLineEndings: false));
		session.RedactOutputWith(ConfigRedaction.Default);

		// Act
		CommandResult result = await session.SendCommandAsync("show-whole", cancellationToken: Ct);

		// Assert
		Assert.DoesNotContain("DENVALUE", result.Output, StringComparison.Ordinal);
		Assert.Contains("hostname r1", result.Output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that wherever a device puts control sequences, strings with or without their ends, carriage returns, backspaces or tabs into a line that holds a secret, no run of four characters of the secret is handed out in what the
	/// engine delivers, no control character that can rewrite a line is handed out, and the lines without a secret are kept.
	/// </summary>
	/// <param name="deviceType">A platform that keeps escape sequences, or one that takes them out.</param>
	/// <param name="seed">The seed of the positions, the parameters and the secrets.</param>
	[Theory]
	[InlineData("cisco_ios", 20261126)]
	[InlineData("linux", 20261126)]
	[InlineData("cisco_ios", 7)]
	[InlineData("linux", 7)]
	public async Task ARandomlyRewrittenSecretLine_IsNeverHandedOut(string deviceType, int seed)
	{
		// Arrange
		(string[] lines, string[] secrets, string[] markers) = RewrittenSecretLines(seed);
		ManualTimeProvider time = new();
		LinuxShellScript shell = new();
		shell.Outputs["show-random"] = lines;
		ScriptedDeviceTransport transport = string.Equals(deviceType, "linux", StringComparison.Ordinal) ? shell.Attach(time) : Cisco(time, script => script.ShowOutputs["show-random"] = lines);
		await using DeviceSession session = await TestSessions.OpenAsync(deviceType, transport, time);
		session.RedactOutputWith(ConfigRedaction.Default);

		// Act
		CommandResult result = await session.SendCommandAsync("show-random", cancellationToken: Ct);

		// Assert
		string[] delivered = result.Output.Split('\n');
		Assert.DoesNotContain(delivered, static line => TerminalForms.HoldsUnsafe(line));
		string shown = string.Concat(delivered.Select(ReadByAPerson));
		string[] handedOut = [.. secrets.SelectMany(secret => Enumerable.Range(0, secret.Length - 3).Select(start => secret.Substring(start, 4)).Where(run => shown.Contains(run, StringComparison.Ordinal)).Select(run => $"seed {seed}: {run} of secret {Array.IndexOf(secrets, secret)}"))];
		Assert.Empty(handedOut);
		Assert.DoesNotContain(markers, marker => !result.Output.Contains(marker, StringComparison.Ordinal));
	}

	// What a person can make of a line: its control sequences taken out until none is left (one can stand in another), then its control characters and white space.
	private static string ReadByAPerson(string line)
	{
		string left = line;
		for (string next = WithoutControlSequences(left); next.Length < left.Length; next = WithoutControlSequences(left))
		{
			left = next;
		}

		return string.Concat(left.Where(static character => !char.IsControl(character) && !char.IsWhiteSpace(character)));
	}

	private static string WithoutControlSequences(string text) => Regex.Replace(text, @"\x1B\[[0-?]*[ -/]*[@-~]", string.Empty, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

	// First one line per kind of rewriting and place: every final character of a control sequence, the saves, restores and reverse line feed of the cursor, a carriage return and a backspace, put into the keyword, in front of the
	// value, inside the value and at the end of a line that holds a secret. Then lines with up to three of these, of strings of the operating system command and device control kinds with and without their ends, and of sequences
	// that are broken or stand in one another, at random places; some have the value in front of its keyword, where a return writes the keyword over it, and some begin with tabs and spaces. A line without a secret follows each.
	// The secrets are made of capitals that nothing else of the output uses.
	[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "A seeded generator makes the generated lines repeatable; nothing here is secret.")]
	private static (string[] Lines, string[] Secrets, string[] Markers) RewrittenSecretLines(int seed)
	{
		Random random = new(seed);
		string[] parameters = ["", "1", "5", "2;3", "?25", "?7", "?2004"];
		List<string> inserted = [.. Enumerable.Range(0x40, 0x7F - 0x40).Select(final => "\u001b[" + parameters[random.Next(parameters.Length)] + (char)final), "\u001b7", "\u001b8", "\u001bM", "\r", "\b"];
		(string Before, string After)[] templates = [("snmp-server community ", " RO"), ("enable secret 5 ", ""), ("username bob password ", "")];
		List<string> lines = [];
		List<string> secrets = [];
		List<string> markers = [];
		foreach (string insert in inserted)
		{
			for (int place = 0; place < 4; place++)
			{
				(string before, string after) = templates[random.Next(templates.Length)];
				string secret = NextSecret();
				string line = before + secret + after;
				int position = place switch
				{
					0 => random.Next(1, before.Length - 1),
					1 => before.Length,
					2 => before.Length + random.Next(1, secret.Length),
					_ => line.Length,
				};

				Add(line.Insert(position, insert), secret);
			}
		}

		string[] introducers = ["\u001b]", "\u001b]0;", "\u001b]0;title", "\u001bP", "\u001bP1;2|"];
		string[] terminators = ["", "\u0007", "\u001b\\"];
		string[] broken = ["\u001b", "\u001b[", "\u001b[\u001b[0mm", "\u001b[\u001b[0m1m", "\u001b[\bm", "\u001b\b[0m", "\u001bE", "\u001b[1L", "\u001b] \u001bE", "\u0007"];
		string[] pool =
		[
			.. inserted,
			.. introducers.SelectMany(introducer => terminators.SelectMany(terminator => (string[])[introducer + terminator, introducer + terminator + "\r", introducer + "\r" + terminator])),
			.. broken,
			.. broken.Select(static text => "\r" + text),
		];
		(string Before, string After)[] overwritten = [("\t\t ", "\renable password"), ("\t", "\rusername bob password"), ("  ", " \rsnmp-server community")];
		string[] paddings = ["\t", "\t\t ", "    "];
		for (int index = 0; index < 600; index++)
		{
			(string Before, string After)[] kind = random.Next(4) == 0 ? overwritten : templates;
			(string before, string after) = kind[random.Next(kind.Length)];
			string secret = NextSecret();
			string line = before + secret + after;
			for (int count = random.Next(1, 4); count > 0; count--)
			{
				line = line.Insert(random.Next(line.Length + 1), pool[random.Next(pool.Length)]);
			}

			// A bare introducer in front of a letter can make a colour sequence of it, which takes that letter out of the keyword for a reader too: what is left to the rules then is no line with a secret.
			string coloured = Regex.Replace(line, @"\x1B\[[0-9;:]*m", string.Empty, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
			if (!coloured.Any(static character => char.IsControl(character) && character != '\t') && !coloured.Contains(before, StringComparison.Ordinal))
			{
				continue;
			}

			Add(random.Next(4) == 0 ? paddings[random.Next(paddings.Length)] + line : line, secret);
		}

		return ([.. lines], [.. secrets], [.. markers]);

		string NextSecret() => string.Concat(Enumerable.Range(0, 12).Select(_ => "QZXVWKJYGF"[random.Next(10)]));

		void Add(string line, string secret)
		{
			string marker = $"marker-{markers.Count}-end";
			lines.Add(line);
			lines.Add(marker);
			secrets.Add(secret);
			markers.Add(marker);
		}
	}

	#endregion

	#region Recordings

	/// <summary>
	/// Verifies that options that redact command output and name a session log directory fail their validation, so no client is made.
	/// </summary>
	[Fact]
	public void ASessionLogDirectory_WithTheSwitchOn_FailsTheValidationOfTheOptions()
	{
		// Arrange
		ServiceProvider provider = Container(redact: true, static options => options.SessionLogDirectory = NeverWrittenDirectory);

		// Act
		OptionsValidationException refused = Assert.Throws<OptionsValidationException>(() => Client(provider));

		// Assert
		Assert.Contains(RECORDING_REFUSAL, refused.Failures);
	}

	/// <summary>
	/// Verifies that a client that is made from options nobody validated refuses a session log directory too.
	/// </summary>
	[Fact]
	public void ASessionLogDirectory_WithTheSwitchOn_IsRefusedByTheClient()
	{
		// Act
		InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() =>
		{
			using ClientRig rig = new(static options =>
			{
				options.RedactCommandOutput = true;
				options.SessionLogDirectory = NeverWrittenDirectory;
			});
		});

		// Assert
		Assert.Equal(RECORDING_REFUSAL, refused.Message);
	}

	/// <summary>
	/// Verifies that a transcript sink, however it was registered, refuses the client of a domain that redacts its command output.
	/// </summary>
	/// <param name="way">How the sink is registered.</param>
	[Theory]
	[InlineData("type")]
	[InlineData("instance")]
	[InlineData("container")]
	public void ATranscriptSink_WithTheSwitchOn_RefusesTheClient(string way)
	{
		// Arrange
		ServiceProvider provider = Container(redact: true, before: RegisterSink(way), build: AddSink(way));

		// Act
		InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() => Client(provider));

		// Assert
		Assert.Equal(RECORDING_REFUSAL, refused.Message);
	}

	/// <summary>
	/// Verifies that a transcript sink of one credential domain refuses that domain and not another one.
	/// </summary>
	[Fact]
	public void ATranscriptSinkOfOneDomain_RefusesThatDomainOnly()
	{
		// Arrange
		ManualTimeProvider time = new();
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(time);
		_ = services.AddSingleton<IDeviceSessionFactory>(new ScriptedDeviceFarm(time).Factory);
		_ = services.AddNetTillerWithDefaultDrivers(static options => options.RedactCommandOutput = true, "lab")
			.UseSshLikeProtocol()
			.ConfigureObservability(static observability => observability.AddTranscriptSink(new SilentSink()));
		_ = services.AddNetTillerWithDefaultDrivers(static options => options.RedactCommandOutput = true, "prod").UseSshLikeProtocol();
		ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
		_providers.Add(provider);

		// Act
		InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() => provider.GetRequiredKeyedService<INetTillerClient>("lab"));
		INetTillerClient other = provider.GetRequiredKeyedService<INetTillerClient>("prod");

		// Assert
		Assert.Equal(RECORDING_REFUSAL, refused.Message);
		Assert.NotNull(other);
	}

	/// <summary>
	/// Verifies that without redaction a session log directory and a transcript sink are taken as before.
	/// </summary>
	/// <param name="way">How the recording is switched on.</param>
	[Theory]
	[InlineData("directory")]
	[InlineData("type")]
	[InlineData("instance")]
	[InlineData("container")]
	public void ARecording_WithTheSwitchOff_IsTaken(string way)
	{
		// Arrange
		ServiceProvider provider = Container(redact: false, way == "directory" ? static options => options.SessionLogDirectory = NeverWrittenDirectory : null, before: RegisterSink(way), build: AddSink(way));

		// Act
		INetTillerClient client = Client(provider);

		// Assert
		Assert.NotNull(client);
	}

	/// <summary>
	/// Verifies that a session that redacts its output is not opened with a session log or a transcript sink: nothing is written to the device or to the recording, and the transport is closed.
	/// </summary>
	/// <param name="textLog">Whether the recording is the plain text log; otherwise it is the sink.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task CreateAsync_OfARedactedSessionWithARecording_ClosesTheTransportAndThrows(bool textLog)
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = Cisco(time);
		using StringWriter log = new();
		SilentSink sink = new();
		DeviceConnectionOptions options = DirectOptions(time, textLog ? log : null, textLog ? null : sink, ConfigRedaction.Default);

		// Act
		ArgumentException refused = await Assert.ThrowsAsync<ArgumentException>(async () => await DeviceSession.CreateAsync(transport, options, Ct));

		// Assert
		Assert.StartsWith(RECORDING_REFUSAL, refused.Message, StringComparison.Ordinal);
		Assert.Equal("options", refused.ParamName);
		Assert.Empty(transport.Writes);
		Assert.True(transport.Disposed);
		Assert.Equal(string.Empty, log.ToString());
		Assert.Equal(0, sink.Opened);
	}

	/// <summary>
	/// Verifies that a session that does not redact its output keeps its session log.
	/// </summary>
	[Fact]
	public async Task CreateAsync_OfASessionThatDoesNotRedact_KeepsItsTranscriptWriter()
	{
		// Arrange
		ManualTimeProvider time = new();
		using StringWriter log = new();

		// Act
		await using (DeviceSession session = await DeviceSession.CreateAsync(Cisco(time), DirectOptions(time, log, sink: null, redaction: null), Ct))
		{
			_ = await session.SendCommandAsync("show host", cancellationToken: Ct);
		}

		// Assert
		Assert.Contains("hostname r3", log.ToString(), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a session to which a factory with options of its own gave a recording is closed and not handed out.
	/// </summary>
	[Fact]
	public async Task ASessionThatAFactoryGivesARecording_IsClosedAndNotHandedOut()
	{
		// Arrange
		using StringWriter log = new();
		RebuildingSessionFactory? factory = null;
		ServiceProvider provider = Container(redact: true, wrap: (inner, time) => factory = new RebuildingSessionFactory(inner, time, log));

		// Act
		DeviceUnsupportedException refused = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await Client(provider).SendCommandAsync(Target, SHOW, cancellationToken: Ct));

		// Assert
		Assert.Equal(RECORDING_REFUSAL, refused.Message);
		_ = await Assert.ThrowsAsync<ObjectDisposedException>(async () => await factory!.Last!.SendCommandAsync(SHOW, cancellationToken: Ct));
	}

	/// <summary>
	/// Verifies that without redaction such a factory serves the command as before.
	/// </summary>
	[Fact]
	public async Task ASessionThatAFactoryGivesARecording_IsUsedWhileTheSwitchIsOff()
	{
		// Arrange
		using StringWriter log = new();
		ServiceProvider provider = Container(redact: false, wrap: (inner, time) => new RebuildingSessionFactory(inner, time, log));

		// Act
		CommandResult result = await Client(provider).SendCommandAsync(Target, SHOW, cancellationToken: Ct);

		// Assert
		Assert.Equal(RAW, Normalized(result.Output));
		Assert.NotEmpty(log.ToString());
	}

	#endregion

	private static string NeverWrittenDirectory => Path.Combine(Path.GetTempPath(), "nettiller-redaction-never-written");

	private static Action<IServiceCollection>? RegisterSink(string way) =>
		way == "container" ? static services => services.AddSingleton<ISessionTranscriptSink>(new SilentSink()) : null;

	private static Action<INetTillerBuilder>? AddSink(string way) => way switch
	{
		"type" => static builder => builder.ConfigureObservability(static observability => observability.AddTranscriptSink<SilentSink>()),
		"instance" => static builder => builder.ConfigureObservability(static observability => observability.AddTranscriptSink(new SilentSink())),
		_ => null,
	};

	private static DeviceConnectionOptions DirectOptions(ManualTimeProvider time, TextWriter? log, ISessionTranscriptSink? sink, ConfigRedaction? redaction) => new()
	{
		Host = HOST,
		Port = 22,
		DeviceType = "cisco_ios",
		Username = "netops",
		Password = TestSessions.PASSWORD,
		TimeProvider = time,
		DriverRegistry = AllDrivers.Registry,
		Transport = TransportDescriptor.ForSshLike(),
		TranscriptWriter = log,
		TranscriptSink = sink,
		OutputRedaction = redaction,
	};

	private static ScriptedDeviceTransport Cisco(ManualTimeProvider time, Action<CiscoIosScript>? configure = null)
	{
		CiscoIosScript script = new(startPrivileged: true);
		script.ShowOutputs["show host"] = ["hostname r3"];
		configure?.Invoke(script);
		return script.Attach(time);
	}

	// A reply that stops inside a line: no line end and no prompt follow.
	private static void AnswerPartially(ScriptedDeviceTransport transport) =>
		_ = transport.OnRegex("^show part", static _ => [new ScriptChunk("show part\r\nhostname r1\r\ntoken-value PARTIAL4")]);

	private static async Task<DeviceSession> RedactedSessionAsync(ManualTimeProvider time, ScriptedDeviceTransport transport, ConfigRedaction redaction)
	{
		DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, time);
		session.RedactOutputWith(redaction);
		return session;
	}

	private static ConfigRedaction Throwing() => new(statefulRules: [new StatefulSecretLineRule("probe-throws", static () => new ThrowingScan())]);

	private static void AssertAllMasked(string text)
	{
		string[] lines = [.. Normalized(text).Split('\n').Where(static line => line.Trim().Length > 0)];
		Assert.NotEmpty(lines);
		Assert.All(lines, static line => Assert.Equal("<redacted>", line.Trim()));
	}

	private static SessionContext NewContext(ScriptedDeviceTransport transport, ManualTimeProvider time)
	{
		DeviceConnectionOptions options = TestSessions.Options("cisco_ios", time);
		return new SessionContext(transport, options, AllDrivers.Registry.Resolve("cisco_ios").Platform, new SecretSet(TestSessions.PASSWORD, TestSessions.SECRET), new PatternCache());
	}

	private sealed class ThrowingScan : IStatefulSecretLineScan
	{
		public void Observe(string line, int indent) => throw new InvalidOperationException("plugin failure");

		public string Redact(string line, int indent) => throw new InvalidOperationException("plugin failure");
	}

	private sealed class QuotingFailureParser : ICliOutputParser
	{
		public ParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default) =>
			new(ParseStatus.Failed, [], "cannot parse: " + rawOutput);
	}

	private sealed class VaultScan : IStatefulSecretLineScan
	{
		private bool _inVault;

		public void Observe(string line, int indent)
		{
			if (indent == 0)
			{
				_inVault = line == "section vault";
			}
		}

		public string Redact(string line, int indent) =>
			_inVault && indent > 0 && line.AsSpan(indent).StartsWith("entry ", StringComparison.Ordinal) && !line.EndsWith(ConfigRedactor.MASK, StringComparison.Ordinal)
				? line[..(indent + 6)] + ConfigRedactor.MASK
				: line;
	}

	private sealed class CapturingParser : ICliOutputParser
	{
		public string? Seen { get; private set; }

		public ParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default)
		{
			Seen = rawOutput;
			return new ParseOutcome(ParseStatus.Parsed, [new ParsedRecord(new Dictionary<string, string>(), new Dictionary<string, IReadOnlyList<string>>())]);
		}
	}

	private sealed class CapturingSessionFactory(IDeviceSessionFactory inner) : IDeviceSessionFactory
	{
		public DeviceConnectionOptions? Seen { get; private set; }

		public Task<DeviceSession> ConnectAsync(DeviceConnectionOptions options, CancellationToken cancellationToken = default)
		{
			Seen = options;
			return inner.ConnectAsync(options, cancellationToken);
		}
	}

	// A factory that makes its own options for the session it opens and so drops whatever the client put on the options it was given.
	private sealed class RebuildingSessionFactory(IDeviceSessionFactory inner, ManualTimeProvider time, TextWriter? transcriptWriter = null) : IDeviceSessionFactory
	{
		public DeviceSession? Last { get; private set; }

		public async Task<DeviceSession> ConnectAsync(DeviceConnectionOptions options, CancellationToken cancellationToken = default)
		{
			Last = await inner.ConnectAsync(TestSessions.Options("cisco_ios", time, transcriptWriter: transcriptWriter), cancellationToken);
			return Last;
		}
	}

	private sealed class SilentSink : ISessionTranscriptSink
	{
		private int _opened;

		public int Opened => Volatile.Read(ref _opened);

		public ValueTask<ISessionTranscript> OpenAsync(TranscriptSessionInfo session, CancellationToken cancellationToken = default)
		{
			_ = Interlocked.Increment(ref _opened);
			return ValueTask.FromException<ISessionTranscript>(new NotSupportedException());
		}
	}
}
