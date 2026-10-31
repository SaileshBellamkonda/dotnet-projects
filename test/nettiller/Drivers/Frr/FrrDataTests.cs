// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Frr;

/// <summary>
/// Tests of the data of the FRR platform with fixed literals: the description of the platform (name, no alias, config family, prompt, mode rule, session setup, retrieval, configuration mode, rejection pattern and save), the two fingerprints that detect FRRouting and their
/// priority, the port-state profile, and the fact that the platform changes no configuration text.
/// </summary>
/// <remarks>
/// <para>
/// Every expected value is a literal written out here and never a constant of the package, so a change of the package is a deliberate change of a test. The patterns are exercised with text rows that take the shapes the pattern must take and the look-alikes it must refuse: the bound
/// at the end of the text or the start of a line, a blank at the end, text after the pattern in the same chunk, the letter case, and the gaps made of tabs.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FrrDataTests
{
	private const string KEY = "frr";

	private const string HOST_PROMPT = "\r\nn1# ";

	// The family of the rule that the hosts of these tests add for "another family": no platform has it, so the rule applies to a device type that resolves to every family only.
	private const string OTHER_FAMILY = "probe_rule_family";

	// The line that the rule of another family drops.
	private const string OTHER_FAMILY_LINE = "# probe 5";

	// A configuration that holds a line only another family drops and a line of the FRR text, which no family drops.
	private const string MIXED_CONFIG = OTHER_FAMILY_LINE + "\nfrr version 10.7.1_git\nhostname n1\nend";

	private const string MIXED_CONFIG_NORMALIZED = "frr version 10.7.1_git\nhostname n1\nend";

	private const string VERSION_REPLY = "FRRouting 10.7.1_git (n1) on Linux(6.8.0-generic).\r\nCopyright 1996-2005 Kunihiro Ishiguro, et al.";

	private const string UNKNOWN_REPLY = "% Unknown command: x";

	// The text of the answer to a command that is cut short or matches more than one command, written out here so that a change of one character in the package is a change of a test.
	private const string AMBIGUOUS_COMMAND = @"%\s*(?:Ambiguous|Incomplete) command";

	private readonly ManualTimeProvider _time = new();

	/// <summary>
	/// Verifies the fingerprints of the platform with fixed literals: the greeting that the routing shell prints at login, read from the login text with the default options, and the product line of <c>show version</c>, read line by line without regard to letter case, both at the
	/// priority of a fingerprint that only the platform prints.
	/// </summary>
	[Fact]
	public void Detection_OfThePlatform_HoldsTheGreetingAndTheProductLineAtTheSpecificPriority()
	{
		// Arrange
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddFrrDriver());

		// Act
		bool described = registry.TryGetPlatform(KEY, out PlatformDescriptor? platform);

		// Assert
		Assert.True(described);
		Assert.Equal(2, platform!.Detection.Count);

		DetectionSignature greeting = platform.Detection[0];
		Assert.Equal(DetectionSource.LoginText, greeting.Source);
		Assert.Equal(string.Empty, greeting.Command);
		Assert.Equal("Hello, this is FRRouting", greeting.Pattern);
		Assert.Equal(RegexOptions.IgnoreCase, greeting.Options);
		Assert.Equal(90, greeting.Priority);

		DetectionSignature version = platform.Detection[1];
		Assert.Equal(DetectionSource.Command, version.Source);
		Assert.Equal("show version", version.Command);
		Assert.Equal(@"^FRRouting\s+\d", version.Pattern);
		Assert.Equal(RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Multiline, version.Options);
		Assert.Equal(90, version.Priority);
		Assert.Equal(90, DetectionSignature.SPECIFIC_PRIORITY);
		Assert.Same(FrrPlatform.Fingerprints[0], greeting);
		Assert.Same(FrrPlatform.Fingerprints[1], version);
	}

	/// <summary>
	/// Verifies, for each text, whether the pattern of the greeting takes it: the sentence that <c>vtysh</c> prints at login, without regard to letter case and anywhere in the text; never a sentence that is cut, has another comma or another product, or a name with a blank inside.
	/// </summary>
	/// <param name="text">The login text.</param>
	/// <param name="isGreeting">Whether the fingerprint takes the text.</param>
	[Theory]
	[InlineData("Hello, this is FRRouting (version 10.7.1_git).", true)]
	[InlineData("hello, this is frrouting (version 10.7.1_git).", true)]
	[InlineData("HELLO, THIS IS FRROUTING", true)]
	[InlineData("\r\nHello, this is FRRouting (version 10.7.1_git).\r\nCopyright 1996-2005 Kunihiro Ishiguro, et al.\r\n", true)]
	[InlineData("% Can't open configuration file /etc/frr/vtysh.conf due to 'No such file or directory'.\r\nHello, this is FRRouting (version 10.7.1_git).", true)]
	[InlineData("Hello, this is FRRouting", true)]
	[InlineData("Hello this is FRRouting", false)]
	[InlineData("Hello, this is FRR", false)]
	[InlineData("Hello, this is FRRoutin", false)]
	[InlineData("Hello, this is  FRRouting", false)]
	[InlineData("Hello, this is Quagga (version 0.99.24).", false)]
	[InlineData("Hello, this is Zebra", false)]
	[InlineData("Welcome to the Nokia SR Linux CLI.", false)]
	[InlineData("", false)]
	public void Detection_PatternOfTheGreeting_TakesOnlyTheSentenceOfTheRoutingShell(string text, bool isGreeting)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		DetectionSignature greeting = FrrPlatform.Descriptor.Detection[0];

		// Act
		bool matched = Regex.IsMatch(text, greeting.Pattern, greeting.Options);

		// Assert
		Assert.Equal(isGreeting, matched);
	}

	/// <summary>
	/// Verifies, for each text, whether the pattern of the product line takes it: the product name at the start of a line followed by blanks and a digit, without regard to letter case, in a reply of one line or of several; never a blank or text before the name, a name that runs
	/// into the version, a version that does not begin with a digit, or another product. A line break between the name and the version counts as the gap, because the pattern uses a white-space class there (observed; whether that is intended is open, the Linux and the VyOS patterns allow blanks and tabs only).
	/// </summary>
	/// <param name="text">The reply to <c>show version</c>.</param>
	/// <param name="isProductLine">Whether the fingerprint takes the text.</param>
	[Theory]
	[InlineData("FRRouting 10.7.1_git (n1) on Linux(6.8.0-generic).", true)]
	[InlineData("frrouting 10.7.1", true)]
	[InlineData("FRROUTING 9", true)]
	[InlineData("FRRouting\t10.7.1", true)]
	[InlineData("FRRouting \t 10.7.1", true)]
	[InlineData("FRRouting\n10.7.1", true)]
	[InlineData("FRRouting\r\n10.7.1", true)]
	[InlineData("FRRouting 10.7.1_git (n1) on Linux(6.8.0-generic).\r\nCopyright 1996-2005 Kunihiro Ishiguro, et al.", true)]
	[InlineData("Last login: Mon Oct 26 09:12:44 2026\nFRRouting 10.7.1", true)]
	[InlineData("Last login: Mon Oct 26 09:12:44 2026\r\nFRRouting 10.7.1", true)]
	[InlineData(" FRRouting 10.7.1", false)]
	[InlineData("\tFRRouting 10.7.1", false)]
	[InlineData("x FRRouting 10.7.1", false)]
	[InlineData("Hello, this is FRRouting (version 10.7.1_git).", false)]
	[InlineData("The FRRouting 10.7.1", false)]
	[InlineData("FRRouting10.7.1", false)]
	[InlineData("FRRouting-10.7.1", false)]
	[InlineData("FRRouting x10.7.1", false)]
	[InlineData("FRRouting v10.7.1", false)]
	[InlineData("FRRouting (version 10.7.1)", false)]
	[InlineData("FRRouting", false)]
	[InlineData("FRRouting ", false)]
	[InlineData("Quagga 0.99.24", false)]
	[InlineData("Cisco IOS Software, Version 15.1", false)]
	[InlineData("", false)]
	public void Detection_PatternOfTheProductLine_TakesOnlyTheProductNameAtTheStartOfALine(string text, bool isProductLine)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		DetectionSignature version = FrrPlatform.Descriptor.Detection[1];

		// Act
		bool matched = Regex.IsMatch(text, version.Pattern, version.Options);

		// Assert
		Assert.Equal(isProductLine, matched);
	}

	/// <summary>
	/// Verifies the detection end to end, with the greeting of the login and with the commands alone: the registry of a host that added the driver reports FRR for the device at the accuracy of a fingerprint that only the platform prints, and the registry of a host that did not add
	/// it reports no such platform, because the detector reads the fingerprints from the descriptions of the registry only.
	/// </summary>
	/// <param name="withGreeting">Whether the device prints its banner and greeting at login.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Detect_AnFrrDevice_IsReportedOnlyByAHostThatAddedTheDriver(bool withGreeting)
	{
		// Arrange
		DeviceDriverRegistry with = RegistryOf(static drivers => drivers.AddFrrDriver());
		DeviceDriverRegistry without = RegistryOf(null);

		// Act
		DeviceTypeDetectionResult found = await DetectAsync(with, withGreeting, VERSION_REPLY);
		DeviceTypeDetectionResult missed = await DetectAsync(without, withGreeting, VERSION_REPLY);

		// Assert
		Assert.Equal("frr", found.BestMatch);
		Assert.Equal(90, found.BestAccuracy);
		Assert.Contains(found.Candidates, static candidate => candidate.DeviceType == "frr" && candidate.Accuracy == 90);
		Assert.NotEqual("frr", missed.BestMatch);
		Assert.DoesNotContain(missed.Candidates, static candidate => candidate.DeviceType == "frr");
	}

	/// <summary>
	/// Verifies that the greeting of the login alone is enough: a device that prints the greeting and rejects the <c>show version</c> command is reported as FRR at the accuracy of the specific fingerprints by a host that added the driver, and not by a host that did not.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task Detect_TheGreetingAlone_IsReportedAsFrrByAHostThatAddedTheDriverEvenWhenTheVersionCommandIsRejected()
	{
		// Arrange
		const string rejected = "% Unknown command: show version";
		DeviceDriverRegistry with = RegistryOf(static drivers => drivers.AddFrrDriver());
		DeviceDriverRegistry without = RegistryOf(null);

		// Act
		DeviceTypeDetectionResult found = await DetectAsync(with, true, rejected);
		DeviceTypeDetectionResult missed = await DetectAsync(without, true, rejected);

		// Assert
		Assert.Equal("frr", found.BestMatch);
		Assert.Equal(90, found.BestAccuracy);
		Assert.Contains(found.Candidates, static candidate => candidate.DeviceType == "frr" && candidate.Accuracy == 90);
		Assert.NotEqual("frr", missed.BestMatch);
		Assert.DoesNotContain(missed.Candidates, static candidate => candidate.DeviceType == "frr");
	}

	/// <summary>
	/// Verifies that a device that prints neither the greeting nor the product line is not reported as FRR by a host that added the driver: a banner that mentions the product only inside a sentence, and a version reply of another product, give no candidate, so the two
	/// fingerprints are exact and are not fooled by the echo of a command.
	/// </summary>
	/// <param name="banner">The text the device prints at login.</param>
	/// <param name="reply">The reply of the device to <c>show version</c>.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData("Welcome to a router that runs something other than FRRouting.\r\n", "% Unknown command: show version")]
	[InlineData("\r\n", "Quagga 0.99.24 (n1) on Linux.")]
	[InlineData("\r\n", "  FRRouting 10.7.1_git")]
	[InlineData("\r\n", "% Unknown command: show version")]
	public async Task Detect_ADeviceThatIsNotFrr_IsNotReportedAsFrrEvenWhenTheDriverIsAdded(string banner, string reply)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(banner);
		ArgumentNullException.ThrowIfNull(reply);
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddFrrDriver());

		// Act
		DeviceTypeDetectionResult result = await DetectAsync(registry, banner, reply);

		// Assert
		Assert.NotEqual("frr", result.BestMatch);
		Assert.DoesNotContain(result.Candidates, static candidate => candidate.DeviceType == "frr");
	}

	/// <summary>
	/// Verifies the priority against the other platforms that keep their fingerprints and run a routing stack (the VyOS driver is added to the registry here): a VyOS shell is reported as VyOS alone, because the reply to <c>show version</c> of VyOS holds no FRR product line, and an FRR router is reported as FRR alone, so
	/// neither fingerprint reports the other platform next to it.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task Detect_AVyosShellAndAnFrrShell_AreEachReportedAsTheirOwnPlatformOnly()
	{
		// Arrange
		const string VYOS_VERSION = "Version:          VyOS 1.4.0\nRelease train:    sagitta";
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddFrrDriver().AddVyosDriver());

		// Act
		DeviceTypeDetectionResult vyos = await DetectAsync(registry, string.Empty, VYOS_VERSION);
		DeviceTypeDetectionResult frr = await DetectAsync(registry, "Hello, this is FRRouting (version 10.7.1_git).\r\n", VERSION_REPLY);

		// Assert
		Assert.Equal(["vyos:90"], vyos.Candidates.Select(static candidate => $"{candidate.DeviceType}:{candidate.Accuracy}"));
		Assert.Equal("vyos", vyos.BestMatch);
		Assert.Equal(["frr:90"], frr.Candidates.Select(static candidate => $"{candidate.DeviceType}:{candidate.Accuracy}"));
		Assert.Equal("frr", frr.BestMatch);
	}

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

	/// <summary>
	/// Verifies that the platform changes no configuration text: the normalizer of a host that added the driver, the normalizer of a host that did not and the one of a host that removed the driver again give the same text for the device
	/// type of the platform, and each applies every family to it, so the hash of a configuration of the platform does not depend on the driver.
	/// </summary>
	[Fact]
	public void Normalize_OfTheDeviceTypeOfThePlatform_IsTheSameWithAndWithoutTheDriver()
	{
		// Act
		string with = NormalizerOf(static drivers => drivers.AddFrrDriver(), OTHER_FAMILY_LINE).Normalize(MIXED_CONFIG, KEY);
		string without = NormalizerOf(null, OTHER_FAMILY_LINE).Normalize(MIXED_CONFIG, KEY);
		string removed = NormalizerOf(static drivers => drivers.AddFrrDriver().RemoveFrrDriver(), OTHER_FAMILY_LINE).Normalize(MIXED_CONFIG, KEY);

		// Assert
		Assert.Equal(MIXED_CONFIG_NORMALIZED, with);
		Assert.Equal(MIXED_CONFIG_NORMALIZED, without);
		Assert.Equal(MIXED_CONFIG_NORMALIZED, removed);
	}

	/// <summary>
	/// Verifies that the verbs add and take out no configuration rule: the feature log of a host that added the driver holds no record on the configuration rule seam that the host without it does not hold.
	/// </summary>
	[Fact]
	public void AddFrrDriver_OnAHost_WritesNoConfigRule()
	{
		// Act
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(static drivers => drivers.AddFrrDriver());
		using ServiceProvider provider = services.BuildServiceProvider();
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		ServiceCollection plain = new();
		_ = plain.AddNetTiller();
		using ServiceProvider plainProvider = plain.BuildServiceProvider();
		FeatureCatalog plainCatalog = plainProvider.GetRequiredService<FeatureCatalog>();

		// Assert
		Assert.Contains(plainCatalog.Effective, static record => record.Seam == FeatureSeams.CONFIG_RULE);
		Assert.Equal(
			[.. plainCatalog.Effective.Where(static record => record.Seam == FeatureSeams.CONFIG_RULE).Select(static record => record.Key)],
			[.. catalog.Effective.Where(static record => record.Seam == FeatureSeams.CONFIG_RULE).Select(static record => record.Key)]);
		Assert.Equal(plainCatalog.History.Count(static record => record.Seam == FeatureSeams.CONFIG_RULE), catalog.History.Count(static record => record.Seam == FeatureSeams.CONFIG_RULE));
	}

	/// <summary>
	/// Verifies the port-state profile of the platform with fixed literals: the status command, the one diagnostic, the commands that take an interface down and bring it up, the patterns of the three states, the four texts that tell an interface or a command that is not there, the
	/// pattern that reads the name of the port and the pattern of the management interface.
	/// </summary>
	[Fact]
	public void PortStateProfile_OfFrr_HasTheCommandsThePatternsAndTheManagementInterface()
	{
		// Arrange
		PortStateProfile profile = ProfileOf();

		// Assert
		Assert.Equal("show interface {interface}", profile.StatusCommand);
		Assert.Equal(["show interface {interface}"], profile.DiagnosticCommands);
		Assert.Equal(["interface {interface}", "shutdown"], profile.ShutdownCommands);
		Assert.Equal(["interface {interface}", "no shutdown"], profile.NoShutdownCommands);
		Assert.Equal([@"^Interface \S+ is down\b"], profile.AdminDownPatterns);
		Assert.Equal(["line protocol is up"], profile.OperUpPatterns);
		Assert.Equal(["line protocol is down"], profile.OperDownPatterns);
		Assert.Equal([@"%\s*Can't find interface", @"%\s*Unknown command", @"%\s*Command incomplete", @"%\s*(?:Ambiguous|Incomplete) command"], profile.NotFoundPatterns);
		Assert.Equal(@"^Interface (?<name>\S+) is ", profile.NamePattern);
		Assert.Equal([@"^eth0(?:\.\d+)?$"], profile.ManagementInterfacePatterns);
		Assert.False(profile.RequiresExplicitAllow);
	}

	/// <summary>
	/// Verifies the text of the pattern for an ambiguous or incomplete command, which the profile of the package keeps as a copy of its own: it is pinned as a literal here, and the Cisco package pins the same literal for its own copy.
	/// </summary>
	[Fact]
	public void PortStateProfile_OfFrr_HoldsTheAmbiguousCommandText()
	{
		// Arrange
		PortStateProfile frr = ProfileOf();

		// Assert
		Assert.Equal(AMBIGUOUS_COMMAND, frr.NotFoundPatterns[^1]);
	}

	/// <summary>
	/// Verifies, for each first line of the reply to <c>show interface</c>, which of the three state patterns of the profile take it: an interface that an operator shut down is administratively down (and FRR never prints the word), one that is up with a peer is up, one that is up
	/// without a peer is down at the line protocol only, and a line that is none of them is none of the three. The administrative pattern is anchored to the header, so the line of a port whose peer is gone never matches it.
	/// </summary>
	/// <param name="text">The text of the reply.</param>
	/// <param name="adminDown">Whether the pattern of the administratively down state takes it.</param>
	/// <param name="operUp">Whether the pattern of the up state takes it.</param>
	/// <param name="operDown">Whether the pattern of the state without a peer takes it.</param>
	[Theory]
	[InlineData("Interface eth1 is up, line protocol is up", false, true, false)]
	[InlineData("Interface eth1 is up, line protocol is down", false, false, true)]
	[InlineData("Interface eth1 is down", true, false, false)]
	[InlineData("Interface eth1 is down, line protocol is down", true, false, true)]
	[InlineData("Interface eth1 is downlink", false, false, false)]
	[InlineData("Interface eth1.100 is down", true, false, false)]
	[InlineData("  Interface eth1 is down", false, false, false)]
	[InlineData("interface eth1 is down", false, false, false)]
	[InlineData("Interface  eth1 is down", false, false, false)]
	[InlineData("Interface eth1 is up, line protocol is up\n  vrf: default\nInterface eth2 is down", true, true, false)]
	[InlineData("Interface eth1 is up, line protocol is Up", false, false, false)]
	[InlineData("% Can't find interface eth9", false, false, false)]
	[InlineData("", false, false, false)]
	public void PortStateProfile_PatternsOfFrr_ClassifyTheHeaderLineOfShowInterface(string text, bool adminDown, bool operUp, bool operDown)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		PortStateProfile profile = ProfileOf();

		// Act
		bool adminDownMatched = Regex.IsMatch(text, profile.AdminDownPatterns[0], RegexOptions.CultureInvariant | RegexOptions.Multiline, TimeSpan.FromSeconds(2));
		bool operUpMatched = Regex.IsMatch(text, profile.OperUpPatterns[0], RegexOptions.CultureInvariant | RegexOptions.Multiline, TimeSpan.FromSeconds(2));
		bool operDownMatched = Regex.IsMatch(text, profile.OperDownPatterns[0], RegexOptions.CultureInvariant | RegexOptions.Multiline, TimeSpan.FromSeconds(2));

		// Assert
		Assert.Equal(adminDown, adminDownMatched);
		Assert.Equal(operUp, operUpMatched);
		Assert.Equal(operDown, operDownMatched);
	}

	/// <summary>
	/// Verifies, for each reply, whether one of the four texts of the profile tells that the interface or the command is not there: the missing interface, the unknown command (the plural <c>show interfaces</c>), the incomplete command and the ambiguous command, with any blanks after
	/// the percent sign, and never the ordinary header line, a note, or a text of another letter case.
	/// </summary>
	/// <param name="text">The text of the reply.</param>
	/// <param name="notFound">Whether one pattern takes it.</param>
	[Theory]
	[InlineData("% Can't find interface eth9", true)]
	[InlineData("%Can't find interface eth9", true)]
	[InlineData("%   Can't find interface eth9", true)]
	[InlineData("% Unknown command: show interfaces eth1", true)]
	[InlineData("% Command incomplete: show interface", true)]
	[InlineData("% Ambiguous command: show int", true)]
	[InlineData("% Incomplete command", true)]
	[InlineData("show interface eth9\r\n% Can't find interface eth9\r\nn1# ", true)]
	[InlineData("Interface eth1 is up, line protocol is up", false)]
	[InlineData("% Configuration applied with notes:", false)]
	[InlineData("Can't find interface eth9", false)]
	[InlineData("% can't find interface eth9", false)]
	[InlineData("% unknown command", false)]
	[InlineData("", false)]
	public void PortStateProfile_NotFoundPatternsOfFrr_TakeTheFourTextsOnly(string text, bool notFound)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		PortStateProfile profile = ProfileOf();

		// Act
		bool matched = profile.NotFoundPatterns.Any(pattern => Regex.IsMatch(text, pattern, RegexOptions.CultureInvariant | RegexOptions.Multiline, TimeSpan.FromSeconds(2)));

		// Assert
		Assert.Equal(notFound, matched);
	}

	/// <summary>
	/// Verifies, for each header line, what the name pattern reads: the interface name that follows the word <c>Interface</c> up to the blank before <c>is</c>, with a subinterface suffix kept, and nothing from a line that does not start with the word, has a blank before it or has no
	/// <c>is</c> after the name.
	/// </summary>
	/// <param name="text">The first line of the reply.</param>
	/// <param name="name">The name that is read, or <see langword="null"/> when the pattern takes nothing.</param>
	[Theory]
	[InlineData("Interface eth1 is up, line protocol is up", "eth1")]
	[InlineData("Interface eth0.100 is down", "eth0.100")]
	[InlineData("Interface lo is up, line protocol is up", "lo")]
	[InlineData("Interface eth1 is ", "eth1")]
	[InlineData("show interface eth1\nInterface eth1 is up, line protocol is up", "eth1")]
	[InlineData(" Interface eth1 is up", null)]
	[InlineData("interface eth1 is up", null)]
	[InlineData("Interface eth1", null)]
	[InlineData("Interface  eth1 is up", null)]
	[InlineData("% Can't find interface eth9", null)]
	[InlineData("", null)]
	public void PortStateProfile_NamePatternOfFrr_ReadsTheNameOfTheInterfaceFromTheHeader(string text, string? name)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		PortStateProfile profile = ProfileOf();

		// Act
		Match match = Regex.Match(text, profile.NamePattern!, RegexOptions.CultureInvariant | RegexOptions.Multiline, TimeSpan.FromSeconds(2));

		// Assert
		Assert.Equal(name is not null, match.Success);
		Assert.Equal(name ?? string.Empty, match.Success ? match.Groups["name"].Value : string.Empty);
	}

	/// <summary>
	/// Verifies, for each interface name, whether the pattern of the management interface protects it: <c>eth0</c>, which is the management interface of a containerlab node and the path of the SSH session, with or without a subinterface suffix of digits, and never another port, a
	/// name that merely contains it, a suffix that is not a number, an empty suffix or another letter case.
	/// </summary>
	/// <param name="name">The interface name.</param>
	/// <param name="isManagement">Whether the pattern takes it.</param>
	[Theory]
	[InlineData("eth0", true)]
	[InlineData("eth0.1", true)]
	[InlineData("eth0.100", true)]
	[InlineData("eth1", false)]
	[InlineData("eth10", false)]
	[InlineData("eth01", false)]
	[InlineData("xeth0", false)]
	[InlineData("eth0x", false)]
	[InlineData("eth0.", false)]
	[InlineData("eth0.x", false)]
	[InlineData("eth0.1x", false)]
	[InlineData("eth0.1.2", false)]
	[InlineData("Eth0", false)]
	[InlineData("ETH0", false)]
	[InlineData("mgmt0", false)]
	[InlineData("lo", false)]
	[InlineData("", false)]
	public void PortStateProfile_ManagementPatternOfFrr_ProtectsTheFirstEthernetPortOnly(string name, bool isManagement)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(name);
		PortStateProfile profile = ProfileOf();

		// Act
		bool matched = profile.ManagementInterfacePatterns.Any(pattern => Regex.IsMatch(name, pattern, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2)));

		// Assert
		Assert.Equal(isManagement, matched);
	}

	/// <summary>
	/// Verifies that the profile is one instance that the description of the platform holds as its port-state entry, that it validates clean, that a host reads it from the registry only while the driver is registered, and that the registry does not hold it for a host that did not add
	/// the driver or removed it again.
	/// </summary>
	[Fact]
	public void PortStateProfile_OfFrr_IsTheEntryOfTheDescriptionAndInTheRegistryOfAHostThatAddedTheDriverOnly()
	{
		// Arrange
		DeviceDriverRegistry with = RegistryOf(static drivers => drivers.AddFrrDriver());
		DeviceDriverRegistry without = RegistryOf(null);
		DeviceDriverRegistry removed = RegistryOf(static drivers => drivers.AddFrrDriver().RemoveFrrDriver());

		// Act
		ResolvedPortStateProfile? held = with.GetPortStateProfile(KEY);

		// Assert
		Assert.NotNull(held);
		Assert.Same(FrrPortStateProfile.Value, held.Profile);
		Assert.True(FrrPlatform.Descriptor.TryGetExtension("port-state", out PortStateProfile? entry));
		Assert.Same(FrrPortStateProfile.Value, entry);
		Assert.Null(without.GetPortStateProfile(KEY));
		Assert.Null(removed.GetPortStateProfile(KEY));
		List<PlatformViolation> violations = [];
		FrrPortStateProfile.Value.Validate("port-state", violations);
		Assert.Empty(violations);
		Assert.False(held.CommitAfter);
	}

	/// <summary>
	/// Verifies that the registry of a host that added the driver knows the profile under no other key: the alias list of the platform is empty, so the profile is read for <c>frr</c> only.
	/// </summary>
	[Fact]
	public void PortStateProfile_OfFrr_IsKnownUnderTheKeyOfThePlatformOnly()
	{
		// Arrange
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddFrrDriver());

		// Act
		string[] withProfile = [.. registry.DeviceTypes.Where(type => registry.GetPortStateProfile(type) is { } registration && registration.Profile == FrrPortStateProfile.Value).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(["frr"], withProfile);
	}

	private static PortStateProfile ProfileOf()
	{
		Assert.True(RegistryOf(static drivers => drivers.AddFrrDriver()).TryGetPlatform(KEY, out PlatformDescriptor? platform));
		Assert.True(platform.TryGetExtension("port-state", out PortStateProfile? profile));
		return profile;
	}

	private async Task<DeviceTypeDetectionResult> DetectAsync(DeviceDriverRegistry registry, bool withGreeting, string versionReply) =>
		await DetectAsync(registry, withGreeting ? FrrScript.BANNER : string.Empty, versionReply);

	private async Task<DeviceTypeDetectionResult> DetectAsync(DeviceDriverRegistry registry, string banner, string versionReply)
	{
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time, HOST_PROMPT);
		_ = transport.Emit(banner + HOST_PROMPT);
		transport.Responder = write =>
		{
			string command = write.TrimEnd('\r', '\n');
			string output = command == "show version" ? versionReply : UNKNOWN_REPLY;
			return [new ScriptChunk(command + "\r\n" + output + "\r\n" + HOST_PROMPT)];
		};

		await using DeviceSession session = await TestSessions.OpenAsync("generic", transport, _time);
		SignatureDeviceTypeDetector detector = new(registry, _time);
		return await detector.DetectAsync(session, null, new DeviceTypeDetectionOptions(), TestSessions.Token);
	}

	// The normalizer of a host with the drivers of the callback; with a line of another family, also with a rule that drops exactly that line for a family that no platform has.
	private static ConfigNormalizer NormalizerOf(Action<IDriversBuilder>? configure, string? lineOfAnotherFamily = null)
	{
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTiller();
		if (configure is not null)
		{
			_ = builder.ConfigureDrivers(configure);
		}

		if (lineOfAnotherFamily is not null)
		{
			FamilyVolatileLineRule otherFamilyRule = new(ConfigFamilyId.FromName(OTHER_FAMILY), "^" + Regex.Escape(lineOfAnotherFamily) + "$", "A line of another family.");
			_ = builder.ConfigureConfigRules(rules => rules.AddFamilyVolatileLineRule(otherFamilyRule));
		}

		using ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<ConfigNormalizer>();
	}

	private static DeviceDriverRegistry RegistryOf(Action<IDriversBuilder>? configure)
	{
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTiller();
		if (configure is not null)
		{
			_ = builder.ConfigureDrivers(configure);
		}

		using ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<DeviceDriverRegistry>();
	}
}
