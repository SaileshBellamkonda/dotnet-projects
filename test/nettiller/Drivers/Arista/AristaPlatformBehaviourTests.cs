// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Arista;

/// <summary>
/// Tests of the description of Arista EOS: that it validates, what it holds of a classic command line, and what its driver reads from it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AristaPlatformBehaviourTests
{
	private readonly ManualTimeProvider _time = new();

	/// <summary>
	/// Verifies that the description has no validation problem and names the platform without an alias, a template platform, or a file transfer platform.
	/// </summary>
	[Fact]
	public void Descriptor_ValidatesAndNamesThePlatform()
	{
		// Arrange
		PlatformDescriptor eos = AristaPlatform.Descriptor;

		// Act
		IReadOnlyList<PlatformViolation> violations = eos.Validate();

		// Assert
		Assert.Empty(violations);
		Assert.Equal("arista_eos", eos.Name);
		Assert.Empty(eos.Aliases);
		Assert.Null(eos.TemplatePlatform);
		Assert.Null(eos.FileTransferPlatform);
		Assert.Equal([TransportLoginStyle.TransportAuthenticated, TransportLoginStyle.InBandDialog], eos.AcceptedLogins);
		Assert.Equivalent(new DialogLoginSpec(), eos.DialogLogin);
		Assert.Null(eos.DialogLogin!.NoPasswordPattern);
	}

	/// <summary>
	/// Verifies what the description has of a classic command line, with fixed literals: <c>enable</c> and <c>disable</c>, the three rejections, <c>configure terminal</c> and <c>end</c>, the immediate commit model, the save without a question, and the logout.
	/// </summary>
	[Fact]
	public void Descriptor_HasTheEnableTheRejectionsTheConfigurationModeAndTheSaveOfAClassicCommandLine()
	{
		// Arrange
		PlatformDescriptor eos = AristaPlatform.Descriptor;

		// Act
		// Assert
		Assert.Equal("enable", eos.Enable?.Command);
		Assert.Equal("disable", eos.Enable?.ExitCommand);
		Assert.Equal(3, eos.ErrorPatterns.Count);
		Assert.Equal("copy running-config startup-config", eos.Save?.Command);
		Assert.False(eos.Save?.Confirm);
		Assert.Equal(CommitModel.Immediate, eos.Commit.Model);
		Assert.Equal("configure terminal", eos.Config?.EnterCommand);
		Assert.Equal("end", eos.Config?.ExitCommand);
		Assert.Equal("exit", eos.Terminal.LogoutCommand);
		Assert.True(eos.Terminal.RemovesEscapeSequences);
	}

	/// <summary>
	/// Verifies that the base prompt is the whole host name, found after the setup, and that a dollar sign ends a prompt as the hash and the angle bracket do.
	/// </summary>
	[Fact]
	public void Descriptor_KeepsTheWholeHostNameAndEndsAPromptAtADollarSign()
	{
		// Arrange
		PromptSpec prompt = AristaPlatform.Descriptor.Prompt;

		// Act
		// Assert
		Assert.Null(prompt.BasePromptMaxLength);
		Assert.True(prompt.BasePromptAfterSetup);
		Assert.Equal(["#", ">", "$"], prompt.Terminators);
	}

	/// <summary>
	/// Verifies how the prompt reads the mode. A configuration prompt, inside a configuration session too, is the configuration mode. The prompt of the privileged mode in which a session was left pending names the
	/// session in parentheses and is not a configuration prompt.
	/// </summary>
	/// <param name="prompt">The prompt text.</param>
	/// <param name="expected">The mode.</param>
	[Theory]
	[InlineData("arista1>", PlatformMode.User)]
	[InlineData("arista1#", PlatformMode.Enable)]
	[InlineData("arista1# ", PlatformMode.Enable)]
	[InlineData("arista1(s1)#", PlatformMode.Enable)]
	[InlineData("arista1(s2)# ", PlatformMode.Enable)]
	[InlineData("arista1(config)#", PlatformMode.Config)]
	[InlineData("arista1(config-if-Et1)# ", PlatformMode.Config)]
	[InlineData("arista1(config-s-s1)#", PlatformMode.Config)]
	[InlineData("arista1(config-s-s1-if-Et1)#", PlatformMode.Config)]
	[InlineData("loc1-core01-very-long-name(config-router-bgp)#", PlatformMode.Config)]
	[InlineData("[admin@arista1 ~]$ ", PlatformMode.User)]
	public void Prompt_ReadsTheModeFromThePromptText(string prompt, PlatformMode expected)
	{
		// Arrange
		PromptSpec spec = AristaPlatform.Descriptor.Prompt;

		// Act
		PlatformMode mode = spec.Modes.FirstOrDefault(rule => Regex.IsMatch(prompt, rule.Pattern, rule.Options, TimeSpan.FromSeconds(2)))?.Mode ?? PlatformMode.User;

		// Assert
		Assert.Equal(expected, mode);
	}

	/// <summary>
	/// Verifies that entering the configuration mode is read to a configuration prompt of the platform, at the end of the text, and to nothing else.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="expected">Whether the read ends there.</param>
	[Theory]
	[InlineData("configure terminal\r\narista1(config)#", true)]
	[InlineData("configure session s1\r\narista1(config-s-s1)# ", true)]
	[InlineData("configure terminal\r\nloc1-core01-very-long-name(config)#", true)]
	[InlineData("configure terminal\r\n% Invalid input\r\narista1>", false)]
	[InlineData("configure terminal\r\narista1(s1)#", false)]
	[InlineData("arista1(config)#\r\nshow version", false)]
	public void Config_ReadsTheEnterToAConfigurationPrompt(string text, bool expected)
	{
		// Arrange
		ConfigSpec config = AristaPlatform.Descriptor.Config!;

		// Act
		bool matched = Regex.IsMatch(text, config.EnterExpect!, config.EnterExpectOptions, TimeSpan.FromSeconds(2));

		// Assert
		Assert.Equal(expected, matched);
	}

	/// <summary>
	/// Verifies that the rejection of the platform is recognised, and that the success text of the save and the messages of the setup commands are not.
	/// </summary>
	[Fact]
	public void DefaultErrorPattern_RecognisesARejectionAndNotTheOtherTexts()
	{
		// Arrange
		AristaDriver driver = new();

		// Act
		// Assert
		Assert.Matches(driver.DefaultErrorPattern, "% Invalid input\r\n");
		Assert.DoesNotMatch(driver.DefaultErrorPattern, "Copy completed successfully.\r\n");
		Assert.DoesNotMatch(driver.DefaultErrorPattern, "Width set to 511 characters\r\n");
		Assert.DoesNotMatch(driver.DefaultErrorPattern, "Pagination disabled.\r\n");
		Assert.DoesNotMatch(driver.DefaultErrorPattern, "% Bad secret\r\n");
	}

	/// <summary>
	/// Verifies that a release that prints nothing for the width command does not hold the login: the prompt ends the reply.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenTheWidthCommandPrintsNothing_DoesNotWait()
	{
		// Arrange
		EosScript device = new("arista1", startPrivileged: true) { SilentTerminalWidth = true };
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time);
		TimeSpan elapsed = _time.Elapsed;
		CommandResult result = await session.SendCommandAsync("show clock", null, TestSessions.Token);

		// Assert
		Assert.True(elapsed <= TimeSpan.FromMilliseconds(800), $"Opening waited {elapsed}.");
		Assert.Equal("arista1#", result.Prompt);
	}

	/// <summary>
	/// Verifies the capabilities the engine reads from the driver: enable and configuration modes, no commit model, and the parser platform that follows the device type.
	/// </summary>
	[Fact]
	public void Driver_ReadsItsCapabilitiesFromTheDescriptor()
	{
		// Arrange
		AristaDriver driver = new();

		// Act
		// Assert
		Assert.True(driver.SupportsEnableMode);
		Assert.True(driver.SupportsConfigMode);
		Assert.False(driver.SupportsCommit);
		Assert.False(driver.RequiresCommitToPersist);
		Assert.False(driver.SupportsCandidateDiscard);
		Assert.Equal("arista_eos", driver.GetTemplatePlatform("arista_eos"));
	}

	/// <summary>
	/// Verifies the commands that display the configuration through the driver.
	/// </summary>
	/// <param name="source">The configuration.</param>
	/// <param name="expected">The command.</param>
	[Theory]
	[InlineData(ConfigSource.Running, "show running-config")]
	[InlineData(ConfigSource.Startup, "show startup-config")]
	public void Driver_NamesTheConfigCommands(ConfigSource source, string expected)
	{
		// Arrange
		AristaDriver driver = new();

		// Act
		string? command = driver.GetConfigCommand(source);

		// Assert
		Assert.Equal(expected, command);
	}

	/// <summary>
	/// Verifies that the key of the platform resolves to its driver, that its platform accepts both login styles, and that a key with a protocol suffix is not registered.
	/// </summary>
	[Fact]
	public void Registry_ResolvesTheKeyOfThePlatformAndItsPlatformAcceptsBothLoginStyles()
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;

		// Act
		bool found = registry.TryResolve("arista_eos", out DeviceDriver? driver);
		bool described = registry.TryGetPlatform("arista_eos", out PlatformDescriptor? platform);

		// Assert
		Assert.True(found);
		Assert.IsType<AristaDriver>(driver);
		Assert.True(described);
		Assert.Equal([TransportLoginStyle.TransportAuthenticated, TransportLoginStyle.InBandDialog], platform!.AcceptedLogins);
		Assert.False(registry.IsSupported("arista_eos_ssh"));
		Assert.False(registry.IsSupported("arista_eos_telnet"));
	}
}
