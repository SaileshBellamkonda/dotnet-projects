// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Tests of the description of Cisco NX-OS: that it validates, that it differs from the shared pieces of the family only where the platform does, and what its driver reads from it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoNxosPlatformTests
{
	/// <summary>
	/// Verifies that the description has no validation problem and names the platform without an alias, a template platform, or a file transfer platform.
	/// </summary>
	[Fact]
	public void Descriptor_ValidatesAndNamesThePlatform()
	{
		// Arrange
		PlatformDescriptor nxos = CiscoNxosPlatform.Descriptor;

		// Act
		IReadOnlyList<PlatformViolation> violations = nxos.Validate();

		// Assert
		Assert.Empty(violations);
		Assert.Equal("cisco_nxos", nxos.Name);
		Assert.Empty(nxos.Aliases);
		Assert.Null(nxos.TemplatePlatform);
		Assert.Null(nxos.FileTransferPlatform);
		Assert.Equal([TransportLoginStyle.TransportAuthenticated, TransportLoginStyle.InBandDialog], nxos.AcceptedLogins);
		Assert.Equivalent(new DialogLoginSpec { NoPasswordPattern = "password required, but none set" }, nxos.DialogLogin);
	}

	/// <summary>
	/// Verifies the one question the platform answers before the first prompt: the dialog of a switch without a configuration is declined, and the question is anchored to the end of the text.
	/// </summary>
	[Theory]
	[InlineData("Would you like to enter the basic configuration dialog (yes/no): ", true)]
	[InlineData("\r\nWOULD YOU LIKE TO ENTER THE BASIC CONFIGURATION DIALOG (YES/NO):", true)]
	[InlineData("Would you like to enter the basic configuration dialog (yes/no): no\r\nswitch#", false)]
	[InlineData("The basic configuration dialog is not offered here.", false)]
	public void Descriptor_DeclinesTheBasicConfigurationDialog(string text, bool expected)
	{
		// Arrange
		StartupQuestion question = Assert.Single(CiscoNxosPlatform.Descriptor.Prompt.StartupQuestions);

		// Act
		bool matched = Regex.IsMatch(text, question.Pattern, question.Options, TimeSpan.FromSeconds(1));

		// Assert
		Assert.Equal(expected, matched);
		Assert.Equal("no", question.Answer);
	}

	/// <summary>
	/// Verifies that the description takes every piece of the family unchanged: the prompt with the whole host name as the base prompt, the width step before the paging step, <c>enable</c>, <c>configure terminal</c>,
	/// the rejections, the immediate commit model, and the save without a question. The prompt pattern is the one difference: the platform sets its own, for the progress bar of the save, and the family sets none.
	/// </summary>
	[Fact]
	public void Descriptor_TakesTheSharedPiecesOfTheFamily()
	{
		// Arrange
		PlatformDescriptor nxos = CiscoNxosPlatform.Descriptor;
		PlatformDescriptor family = CiscoPlatform.Common;

		// Act
		// Assert
		Assert.Equal(family.Prompt.Terminators, nxos.Prompt.Terminators);
		Assert.Equal(family.Prompt.Modes, nxos.Prompt.Modes);
		Assert.Null(family.Prompt.Pattern);
		Assert.Equal(@"(?:(?<!(?<!\x1B)\[[^\r\n]*)#|>)[ \t]*\z", nxos.Prompt.Pattern);
		Assert.Equal(family.Prompt.BasePromptAfterSetup, nxos.Prompt.BasePromptAfterSetup);
		Assert.Null(nxos.Prompt.BasePromptMaxLength);
		Assert.Equal(family.Setup, nxos.Setup);
		Assert.Equal(family.Enable, nxos.Enable);
		Assert.Equal(family.Config, nxos.Config);
		Assert.Equal(family.ErrorPatterns, nxos.ErrorPatterns.Take(family.ErrorPatterns.Count));
		ErrorPattern errorLine = Assert.Single(nxos.ErrorPatterns.Skip(family.ErrorPatterns.Count));
		Assert.Equal((@"^[ \t]*Error:", ErrorScope.ConfigLine, PatternOrigin.Capture), (errorLine.Pattern, errorLine.Scope, errorLine.Origin));
		Assert.Equal(family.Save, nxos.Save);
		Assert.False(nxos.Save?.Confirm);
		Assert.Equal(CommitModel.Immediate, nxos.Commit.Model);
		Assert.Equal("exit", nxos.Terminal.LogoutCommand);
	}

	/// <summary>
	/// Verifies how the prompt reads the mode: the privileged prompt ends in a hash, a configuration prompt of any depth is the one configuration mode, and a prompt that ends in an angle bracket is the user mode.
	/// </summary>
	/// <param name="prompt">The prompt text.</param>
	/// <param name="expected">The mode.</param>
	[Theory]
	[InlineData("switch>", PlatformMode.User)]
	[InlineData("switch#", PlatformMode.Enable)]
	[InlineData("switch# ", PlatformMode.Enable)]
	[InlineData("switch(config)#", PlatformMode.Config)]
	[InlineData("switch(config-if)# ", PlatformMode.Config)]
	[InlineData("switch(config-if-range)#", PlatformMode.Config)]
	[InlineData("switch(config-router-af)#", PlatformMode.Config)]
	[InlineData("core-distribution-sw-01(config-vlan)#", PlatformMode.Config)]
	public void Prompt_ReadsTheModeFromThePromptText(string prompt, PlatformMode expected)
	{
		// Arrange
		PromptSpec spec = CiscoNxosPlatform.Descriptor.Prompt;

		// Act
		PlatformMode mode = spec.Modes.First(rule => Regex.IsMatch(prompt, rule.Pattern, rule.Options, TimeSpan.FromSeconds(2))).Mode;

		// Assert
		Assert.Equal(expected, mode);
	}

	/// <summary>
	/// Verifies that the rejection of the platform is recognised, and that the progress bar and the success text of the save, which hold a percent sign or the word copy, are not rejections.
	/// </summary>
	/// <param name="reply">The text.</param>
	/// <param name="expected">Whether the default error pattern matches it.</param>
	[Theory]
	[InlineData("% Invalid command at '^' marker.\r\n", true)]
	[InlineData("  % Incomplete command at '^' marker.\r\n", true)]
	[InlineData("% Ambiguous command at '^' marker.\r\n", true)]
	[InlineData("[########################################] 100%\r\n", false)]
	[InlineData("Copy complete, now saving to disk (please wait)...\r\n", false)]
	[InlineData("Copy complete.\r\n", false)]
	[InlineData("Enter configuration commands, one per line. End with CNTL/Z.\r\n", false)]
	public void Driver_RecognisesTheRejectionsOfThePlatformAndNothingElse(string reply, bool expected)
	{
		// Arrange
		CiscoNxosDriver driver = new();

		// Act
		bool matched = Regex.IsMatch(reply, driver.DefaultErrorPattern, RegexOptions.Multiline, TimeSpan.FromSeconds(2));

		// Assert
		Assert.Equal(expected, matched);
	}

	/// <summary>
	/// Verifies the capabilities the engine reads from the driver: enable and configuration modes, no commit model, and the parser platform that follows the device type.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[InlineData("cisco_nxos")]
	public void Driver_ReadsItsCapabilitiesFromTheDescriptor(string deviceType)
	{
		// Arrange
		CiscoNxosDriver driver = new();

		// Act
		// Assert
		Assert.True(driver.SupportsEnableMode);
		Assert.True(driver.SupportsConfigMode);
		Assert.False(driver.SupportsCommit);
		Assert.False(driver.RequiresCommitToPersist);
		Assert.False(driver.SupportsCandidateDiscard);
		Assert.Equal("cisco_nxos", driver.GetTemplatePlatform(deviceType));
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
		CiscoNxosDriver driver = new();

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
		bool found = registry.TryResolve("cisco_nxos", out DeviceDriver? driver);
		bool described = registry.TryGetPlatform("cisco_nxos", out PlatformDescriptor? platform);

		// Assert
		Assert.True(found);
		Assert.IsType<CiscoNxosDriver>(driver);
		Assert.True(described);
		Assert.Equal([TransportLoginStyle.TransportAuthenticated, TransportLoginStyle.InBandDialog], platform!.AcceptedLogins);
		Assert.False(registry.IsSupported("cisco_nxos_ssh"));
		Assert.False(registry.IsSupported("cisco_nxos_telnet"));
	}
}
