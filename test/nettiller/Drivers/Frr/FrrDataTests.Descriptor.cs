// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Frr;

public sealed partial class FrrDataTests
{
	/// <summary>
	/// Verifies the description of the platform with fixed literals: the name <c>frr</c>, no alias, the config family that applies every family (the platform has no family rule of its own), the login of the transport only, no template platform of its own (the driver answers with the name of the platform) and no fallback, no file-transfer
	/// platform, no privilege elevation, no dialog login, and that the description validates clean and is the one the registry holds.
	/// </summary>
	[Fact]
	public void Descriptor_OfFrr_HasTheNameNoAliasTheFamilyOfEveryPlatformAndNoElevation()
	{
		// Arrange
		PlatformDescriptor platform = FrrPlatform.Descriptor;
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddFrrDriver());

		// Assert
		Assert.Equal("frr", platform.Name);
		Assert.Empty(platform.Aliases);
		Assert.Equal(ConfigFamilyId.All, platform.ConfigFamily);
		Assert.Equal([TransportLoginStyle.TransportAuthenticated], platform.AcceptedLogins);
		Assert.Null(platform.TemplatePlatform);
		Assert.Empty(platform.TemplateFallbackPlatforms);
		Assert.Null(platform.FileTransferPlatform);
		Assert.Null(platform.Enable);
		Assert.Null(platform.DialogLogin);
		Assert.Empty(platform.Validate());
		Assert.True(registry.TryGetPlatform(KEY, out PlatformDescriptor? registered));
		Assert.Same(platform, registered);
	}

	/// <summary>
	/// Verifies the prompt and the terminal of the description with fixed literals: the single terminator <c>#</c> (the banner holds a <c>&gt;</c>), the whole-prompt pattern, the trust in the prompt of a reply, the base prompt that is taken after the setup, the one mode rule (the
	/// configuration mode) and the exit command that logs out.
	/// </summary>
	[Fact]
	public void Descriptor_OfFrr_HasThePromptTheModeRuleAndTheLogout()
	{
		// Arrange
		PlatformDescriptor platform = FrrPlatform.Descriptor;

		// Assert
		Assert.Equal(["#"], platform.Prompt.Terminators);
		Assert.Equal(@"#[ \t]*\z", platform.Prompt.Pattern);
		Assert.Equal(RegexOptions.None, platform.Prompt.PatternOptions);
		Assert.True(platform.Prompt.TrustsReplyPrompt);
		Assert.True(platform.Prompt.BasePromptAfterSetup);
		ModeRule mode = Assert.Single(platform.Prompt.Modes);
		Assert.Equal(PlatformMode.Config, mode.Mode);
		Assert.Equal(@"(?<!\(null)\)#[ \t]*\z", mode.Pattern);
		Assert.Equal(RegexOptions.None, mode.Options);
		Assert.Equal("exit", platform.Terminal.LogoutCommand);
		Assert.Equal("\n", platform.Terminal.EnterSequence);
	}

	/// <summary>
	/// Verifies, for each text, whether the prompt pattern takes it for a prompt: a <c>#</c> that ends the text with at most blanks after it, in every mode, and never a text that goes on after the terminator, a text that ends at a line end, the <c>&gt;</c> of the banner or another
	/// terminator.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="isPrompt">Whether the text ends in a prompt.</param>
	[Theory]
	[InlineData("n1# ", true)]
	[InlineData("n1#", true)]
	[InlineData("n1(config)# ", true)]
	[InlineData("n1(config-if)# ", true)]
	[InlineData("n1# \t", true)]
	[InlineData("show interface eth1\r\nn1# ", true)]
	[InlineData("#", true)]
	[InlineData("  ssh root@<node>       a Linux shell", false)]
	[InlineData("  ssh admin@<node>      vtysh, the routing CLI", false)]
	[InlineData("n1>", false)]
	[InlineData("n1> ", false)]
	[InlineData("n1$ ", false)]
	[InlineData("n1# show version", false)]
	[InlineData("n1#\n", false)]
	[InlineData("n1# \r\n", false)]
	[InlineData("n1# \nmore", false)]
	[InlineData("% Can't open configuration file /etc/frr/vtysh.conf due to 'No such file or directory'.", false)]
	[InlineData("", false)]
	public void Prompt_PatternOfTheDescription_TakesOnlyAHashAtTheEndOfTheTextForAPrompt(string text, bool isPrompt)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		PromptSpec prompt = FrrPlatform.Descriptor.Prompt;

		// Act
		bool matched = Regex.IsMatch(text, prompt.Pattern!, prompt.PatternOptions);

		// Assert
		Assert.Equal(isPrompt, matched);
	}

	/// <summary>
	/// Verifies, for each text, whether the rule of the configuration mode takes it: a <c>)#</c> that ends the text with at most blanks after it, for the configuration prompt and for the prompt of a sub-mode, and never the privileged prompt, a prompt that goes on after the
	/// terminator, a line end after it or a closing bracket that is not followed by the terminator.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="isConfig">Whether the rule takes the text.</param>
	[Theory]
	[InlineData("n1(config)# ", true)]
	[InlineData("n1(config)#", true)]
	[InlineData("n1(config-if)# ", true)]
	[InlineData("n1(config-router)#\t", true)]
	[InlineData("show\r\nn1(config)# ", true)]
	[InlineData("n1# ", false)]
	[InlineData("n1#", false)]
	[InlineData("n1(config)# x", false)]
	[InlineData("n1(config)#\n", false)]
	[InlineData("n1(config)# \r\n", false)]
	[InlineData("n1(config)> ", false)]
	[InlineData("n1(config) # ", false)]
	[InlineData("n1(config)", false)]
	[InlineData("", false)]
	public void Modes_RuleOfTheDescription_TakesOnlyAnInnerPromptAtTheEndOfTheText(string text, bool isConfig)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		ModeRule mode = FrrPlatform.Descriptor.Prompt.Modes[0];

		// Act
		bool matched = Regex.IsMatch(text, mode.Pattern, mode.Options);

		// Assert
		Assert.Equal(isConfig, matched);
	}

	/// <summary>
	/// Verifies the setup and the retrieval of the description with fixed literals: one setup step that turns paging off (every other field at its default: the echo is verified, there is no expected text, no settle, no timeout, the step is not optional and does not refresh the prompt) and none that sets a width (<c>vtysh</c> rejects it), and the running configuration as the only configuration that can be read.
	/// </summary>
	[Fact]
	public void Descriptor_OfFrr_HasThePagingStepAndTheRunningConfigurationOnly()
	{
		// Arrange
		PlatformDescriptor platform = FrrPlatform.Descriptor;

		// Assert
		SetupStep paging = Assert.Single(platform.Setup);
		Assert.Equal("terminal length 0", paging.Command);
		Assert.Equal(SetupStepRole.Paging, paging.Role);
		Assert.Null(paging.Expect);
		Assert.Equal(RegexOptions.None, paging.ExpectOptions);
		Assert.True(paging.VerifyEcho);
		Assert.Null(paging.Settle);
		Assert.Null(paging.Timeout);
		Assert.False(paging.Optional);
		Assert.False(paging.RefreshPrompt);
		Assert.Equal("show running-config", platform.Retrieval.RunningCommand);
		Assert.Null(platform.Retrieval.StartupCommand);
		Assert.Equal("show running-config", platform.Retrieval.CommandFor(ConfigSource.Running));
		Assert.Null(platform.Retrieval.CommandFor(ConfigSource.Startup));
	}

	/// <summary>
	/// Verifies the configuration mode, the commit model and the save of the description with fixed literals: <c>configure terminal</c> and <c>end</c>, an immediate commit (a line takes effect as it is typed), and <c>write memory</c> as the only save, which probes the prompt first,
	/// asks no question and counts only when the reply holds the line that reports a saved file.
	/// </summary>
	[Fact]
	public void Descriptor_OfFrr_HasTheConfigurationModeTheImmediateCommitAndTheWriteMemorySave()
	{
		// Arrange
		PlatformDescriptor platform = FrrPlatform.Descriptor;
		ConfigSpec config = Assert.IsAssignableFrom<ConfigSpec>(platform.Config);
		SaveSpec save = Assert.IsAssignableFrom<SaveSpec>(platform.Save);

		// Assert
		Assert.Equal("configure terminal", config.EnterCommand);
		Assert.Equal("end", config.ExitCommand);
		Assert.False(config.IsEnableMode);
		Assert.Equal(CommitModel.Immediate, platform.Commit.Model);
		Assert.Equal("write memory", save.Command);
		Assert.True(save.ProbePromptFirst);
		Assert.False(save.Confirm);
		Assert.Equal(["[Cc]onfiguration saved to"], save.SuccessPatterns);
		Assert.False(save.EmptyReplyIsSuccess);
	}

	/// <summary>
	/// Verifies, for each text, whether the pattern of the saved marker takes it: the line that <c>vtysh</c> prints for each daemon it wrote, with a capital or a small first letter and nothing else different, anywhere in the reply, and never a text that cuts the line, changes its
	/// letter case after the first letter, puts two blanks inside it or is another line of the reply of <c>write memory</c>.
	/// </summary>
	/// <param name="text">The reply to <c>write memory</c>.</param>
	/// <param name="isMarker">Whether the pattern takes the text.</param>
	[Theory]
	[InlineData("Configuration saved to /etc/frr/zebra.conf", true)]
	[InlineData("configuration saved to /etc/frr/zebra.conf", true)]
	[InlineData("Note: this version of vtysh never writes vtysh.conf\nBuilding Configuration...\nConfiguration saved to /etc/frr//mgmtd.conf", true)]
	[InlineData("Configuration saved to", true)]
	[InlineData("CONFIGURATION SAVED TO /etc/frr/zebra.conf", false)]
	[InlineData("Configuration Saved To /etc/frr/zebra.conf", false)]
	[InlineData("Configuration saved", false)]
	[InlineData("Configuration  saved to /etc/frr/zebra.conf", false)]
	[InlineData("Configuration saved  to /etc/frr/zebra.conf", false)]
	[InlineData("Configuration not saved to /etc/frr/zebra.conf", false)]
	[InlineData("Building Configuration...", false)]
	[InlineData("Warning: could not open /etc/frr/zebra.conf", false)]
	[InlineData("Note: this version of vtysh never writes vtysh.conf", false)]
	[InlineData("", false)]
	public void Save_MarkerOfTheDescription_TakesOnlyTheSavedFileLine(string text, bool isMarker)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		string pattern = FrrPlatform.Descriptor.Save!.SuccessPatterns[0];

		// Act
		bool matched = Regex.IsMatch(text, pattern, RegexOptions.None);

		// Assert
		Assert.Equal(isMarker, matched);
	}

	/// <summary>
	/// Verifies the rejection pattern of the description with fixed literals: one pattern, read line by line, taken from a capture, with the text that names its source.
	/// </summary>
	[Fact]
	public void ErrorPatterns_OfTheDescription_HoldTheCapturedPatternsWithTheirSources()
	{
		// Arrange
		PlatformDescriptor platform = FrrPlatform.Descriptor;

		// Assert
		Assert.Equal(
			[
				(@"^[ \t]*%[ \t]*(?:Unknown[ \t]+command|Command[ \t]+incomplete|Ambiguous[ \t]+command|Can't[ \t]+find[ \t]+interface)(?![\w-])", ErrorScope.ConfigLine, "frr-10.7.1 vtysh lab: rejected commands"),
				(@"^[ \t]*(?:%[ \t]*(?:Configuration[ \t]+failed\.|Refusing[ \t])|(?:zebra|[a-z0-9]+d)[ \t]+is[ \t]+not[ \t]+running\b|Please[ \t]+specify[ \t])", ErrorScope.ConfigLine, "frr-10.7.1 vtysh lab: refused changes and a daemon that does not run"),
				(@"^Can't[ \t][^\r\n]*", ErrorScope.Save, "frr-10.7.1 vtysh lab: write memory with a file that a daemon cannot back up or write"),
			],
			platform.ErrorPatterns.Select(static error => (error.Pattern, error.Scope, error.Source!)));
		Assert.All(
			platform.ErrorPatterns,
			static error =>
			{
				Assert.Equal(RegexOptions.Multiline, error.Options);
				Assert.Equal(PatternOrigin.Capture, error.Origin);
			});
	}

	/// <summary>
	/// Verifies, for each text, whether the rejection pattern of the platform stops a configuration set: the four texts that a rejected line prints, at the start of a line with blanks or tabs before and between the words, and never a note that vtysh prints for a line it applied, the
	/// complaint about its own configuration file, a text that goes on after the last word, a text that does not start a line, or a text of another letter case.
	/// </summary>
	/// <param name="text">The text the device prints.</param>
	/// <param name="isRejection">Whether the pattern takes the text.</param>
	[Theory]
	[InlineData("% Unknown command: bogus command", true)]
	[InlineData("% Command incomplete: ip route", true)]
	[InlineData("% Ambiguous command: ip r", true)]
	[InlineData("% Can't find interface eth9", true)]
	[InlineData("%Unknown command: x", true)]
	[InlineData("%  Unknown  command: x", true)]
	[InlineData("%\tUnknown\tcommand: x", true)]
	[InlineData("  % Unknown command: x", true)]
	[InlineData("\t% Command incomplete", true)]
	[InlineData("% Unknown command", true)]
	[InlineData("% Unknown command:", true)]
	[InlineData("bogus command\r\n% Unknown command: bogus command\r\nn1(config)# ", true)]
	[InlineData("interface eth1\r\n% Can't find interface eth9\r\nn1(config)# ", true)]
	[InlineData("% Configuration applied with notes:", false)]
	[InlineData("No changes found to be committed!", false)]
	[InlineData("% Can't open configuration file /etc/frr/vtysh.conf due to 'No such file or directory'.", false)]
	[InlineData("Configuration file[/etc/frr/frr.conf] processing failure: 11", false)]
	[InlineData("Note: this version of vtysh never writes vtysh.conf", false)]
	[InlineData("% Unknown commands", false)]
	[InlineData("% Unknown command-line", false)]
	[InlineData("% Unknown command_x", false)]
	[InlineData("% Command incompleteness", false)]
	[InlineData("% Ambiguous commands", false)]
	[InlineData("% Can't find interfaces", false)]
	[InlineData("x % Unknown command: x", false)]
	[InlineData("hostname % Unknown command", false)]
	[InlineData("% unknown command: x", false)]
	[InlineData("% UNKNOWN COMMAND: x", false)]
	[InlineData("% Unknown", false)]
	[InlineData("Unknown command: x", false)]
	[InlineData("", false)]
	public void ErrorPattern_OfTheDescription_TakesOnlyTheFourRejectionTexts(string text, bool isRejection)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		ErrorPattern error = FrrPlatform.Descriptor.ErrorPatterns[0];

		// Act
		bool matched = Regex.IsMatch(text, error.Pattern, error.Options, TimeSpan.FromSeconds(2));

		// Assert
		Assert.Equal(isRejection, matched);
	}

	/// <summary>
	/// Verifies that the driver that the registry makes applies the same decision to a configuration line as the description does, with the letter and line rules of the default pattern of the driver, so a text that the description rejects is rejected by the default pattern of the
	/// driver and a note is not.
	/// </summary>
	/// <param name="text">The text the device prints.</param>
	/// <param name="isRejection">Whether the default pattern takes the text.</param>
	[Theory]
	[InlineData("% Unknown command: bogus command\r\n", true)]
	[InlineData("% Command incomplete: ip route\r\n", true)]
	[InlineData("% Ambiguous command: ip r\r\n", true)]
	[InlineData("% Can't find interface eth9\r\n", true)]
	[InlineData("% Configuration failed.\r\n", true)]
	[InlineData("% Refusing to remove the address\r\n", true)]
	[InlineData("bgpd is not running\r\n", true)]
	[InlineData("ospf6d is not running\r\n", true)]
	[InlineData("zebra is not running\r\n", true)]
	[InlineData("Please specify the AS number\r\n", true)]
	[InlineData(" description the peer is not running\r\n", false)]
	[InlineData("% Configuration applied with notes:\r\nNo changes found to be committed!\r\n", false)]
	[InlineData("% Can't open configuration file /etc/frr/vtysh.conf due to 'No such file or directory'.\r\n", false)]
	[InlineData("Note: this version of vtysh never writes vtysh.conf\r\n", false)]
	[InlineData("Configuration file[/etc/frr/frr.conf] processing failure: 11\r\n", false)]
	public void DefaultErrorPattern_OfTheDriver_TakesTheRejectionsAndNotTheNotes(string text, bool isRejection)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddFrrDriver());
		Regex pattern = new(registry.Resolve(KEY).DefaultErrorPattern, RegexOptions.Multiline, TimeSpan.FromSeconds(2));

		// Act
		bool matched = pattern.IsMatch(text);

		// Assert
		Assert.Equal(isRejection, matched);
	}

	/// <summary>
	/// Verifies that the whole login banner of the capture holds no rejection, with the pattern of the description and with the default pattern of the driver: the banner holds a <c>%</c> line about <c>vtysh.conf</c> and a line about the configuration file, and neither is an error.
	/// </summary>
	[Fact]
	public void ErrorPatterns_OnTheWholeLoginBannerOfTheCapture_TakeNothing()
	{
		// Arrange
		ErrorPattern error = FrrPlatform.Descriptor.ErrorPatterns[0];
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddFrrDriver());
		Regex pattern = new(registry.Resolve(KEY).DefaultErrorPattern, RegexOptions.Multiline, TimeSpan.FromSeconds(2));

		// Assert
		Assert.Contains("% Can't open configuration file", FrrScript.BANNER, StringComparison.Ordinal);
		Assert.DoesNotMatch(new Regex(error.Pattern, error.Options, TimeSpan.FromSeconds(2)), FrrScript.BANNER);
		Assert.DoesNotMatch(pattern, FrrScript.BANNER);
	}
}
