// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Engine;

using Microsoft.Extensions.Configuration;

namespace GoldBull.NetTiller.Core.Sessions;

public sealed partial class CommandOutputRedactionTests
{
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
	/// Verifies that with the switch off the exception of a refused line carries the text unredacted.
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
}
