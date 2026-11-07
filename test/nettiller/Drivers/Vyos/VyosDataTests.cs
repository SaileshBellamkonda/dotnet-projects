// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Vyos;

/// <summary>
/// Tests of the data of the VyOS platform with fixed literals: the description of the platform (name and aliases, config family, prompt, mode rule, session setup, retrieval, configuration mode and the refusal to leave it, rejection patterns, commit and save), the two
/// fingerprints that detect VyOS and their priority against the Linux shell that VyOS also is, the port-state profile, and what the config family switches of the aliases do to the text of a configuration.
/// </summary>
/// <remarks>
/// <para>
/// Every expected value is a literal written out here and never a constant of the package, so a change of the package is a deliberate change of a test. The patterns are exercised with text rows that take the shapes the pattern must take and the look-alikes it must
/// refuse: the bound at the end of the text or the start of a line, a blank at the end, text after the pattern in the same chunk, the letter case, and the gaps made of tabs. A registry without the driver is a plain <c>AddNetTiller()</c> registry; the helpers of the test kit add
/// the default drivers, which include this package and the Linux and Frr packages, and are used where the other drivers matter.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class VyosDataTests
{
	private const string KEY = "vyos";

	private const string HOST_PROMPT = "\r\nuser@host:~$ ";

	// The family of the rule that the hosts of these tests add for "another family": no platform has it, so the rule applies to a device type that resolves to every family only.
	private const string OTHER_FAMILY = "probe_rule_family";

	// The line that the rule of another family drops.
	private const string OTHER_FAMILY_LINE = "# probe 5";

	// A configuration that holds a line only another family drops and two lines of the VyOS text, which no family drops.
	private const string MIXED_CONFIG = OTHER_FAMILY_LINE + "\nhostname n1\nend";

	// What a device type that applies every family makes of it.
	private const string MIXED_CONFIG_EVERY_FAMILY = "hostname n1\nend";

	// What a device type without a family of its own makes of it: only the patterns that every platform shares apply, so the line stays.
	private const string MIXED_CONFIG_NO_FAMILY = OTHER_FAMILY_LINE + "\nhostname n1\nend";

	// The three flag-list patterns of ip link, as the Linux platform holds them: fixed literals, written out so that a change of one character in the package is a change of a test.
	private const string LINK_OPER_UP = @"^(?:\d+:\s+)?\S+:\s+<(?:[^>]*,)?LOWER_UP(?:,[^>]*)?>";

	private const string LINK_ADMIN_DOWN = @"^(?:\d+:\s+)?\S+:\s+<(?:(?:[^,<>\sU][^,<>\s]*|U[^,<>\sP][^,<>\s]*|U|UP[^,<>\s]+)(?:,(?:[^,<>\sU][^,<>\s]*|U[^,<>\sP][^,<>\s]*|U|UP[^,<>\s]+))*)?>";

	private const string LINK_OPER_DOWN = @"^(?:\d+:\s+)?\S+:\s+<(?:(?:[^,<>\sL][^,<>\s]*|L[^,<>\sO][^,<>\s]*|L|LO[^,<>\sW][^,<>\s]*|LO|LOW[^,<>\sE][^,<>\s]*|LOW|LOWE[^,<>\sR][^,<>\s]*|LOWE|LOWER[^,<>\s\u005F][^,<>\s]*|LOWER|LOWER_[^,<>\sU][^,<>\s]*|LOWER_|LOWER_U[^,<>\sP][^,<>\s]*|LOWER_U|LOWER_UP[^,<>\s]+),)*UP(?:,(?:[^,<>\sL][^,<>\s]*|L[^,<>\sO][^,<>\s]*|L|LO[^,<>\sW][^,<>\s]*|LO|LOW[^,<>\sE][^,<>\s]*|LOW|LOWE[^,<>\sR][^,<>\s]*|LOWE|LOWER[^,<>\s\u005F][^,<>\s]*|LOWER|LOWER_[^,<>\sU][^,<>\s]*|LOWER_|LOWER_U[^,<>\sP][^,<>\s]*|LOWER_U|LOWER_UP[^,<>\s]+))*>";

	private const string KERNEL_LINE = "Linux vyos 6.6.31-amd64-vyos #1 SMP PREEMPT_DYNAMIC Fri May 31 2024 x86_64 GNU/Linux";

	private const string VYOS_VERSION = "Version:          VyOS 1.4.0\nRelease train:    sagitta";

	private static readonly string[] _threeKeys = ["brocade_vyos", "vyatta_vyos", "vyos"];

	private readonly ManualTimeProvider _time = new();

	/// <summary>
	/// Verifies the fingerprints of the platform with fixed literals: the greeting that the login shell prints, read from the login text with the default options, and the product line of <c>show version</c>, read line by line without regard to letter case, both at the priority
	/// of a fingerprint that only the platform prints.
	/// </summary>
	[Fact]
	public void Detection_OfThePlatform_HoldsTheGreetingAndTheProductLineAtTheSpecificPriority()
	{
		// Arrange
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddVyosDriver());

		// Act
		bool described = registry.TryGetPlatform(KEY, out PlatformDescriptor? platform);

		// Assert
		Assert.True(described);
		Assert.Equal(2, platform!.Detection.Count);

		DetectionSignature greeting = platform.Detection[0];
		Assert.Equal(DetectionSource.LoginText, greeting.Source);
		Assert.Equal(string.Empty, greeting.Command);
		Assert.Equal("Welcome to VyOS!", greeting.Pattern);
		Assert.Equal(RegexOptions.IgnoreCase, greeting.Options);
		Assert.Equal(90, greeting.Priority);

		DetectionSignature version = platform.Detection[1];
		Assert.Equal(DetectionSource.Command, version.Source);
		Assert.Equal("show version", version.Command);
		Assert.Equal(@"^Version:[ \t]+VyOS\b", version.Pattern);
		Assert.Equal(RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Multiline, version.Options);
		Assert.Equal(90, version.Priority);
		Assert.Equal(90, DetectionSignature.SPECIFIC_PRIORITY);
		Assert.Same(VyosPlatform.Fingerprints[0], greeting);
		Assert.Same(VyosPlatform.Fingerprints[1], version);
	}

	/// <summary>
	/// Verifies, for each text, whether the pattern of the greeting takes it: the sentence that VyOS prints at login, without regard to letter case and anywhere in the text; never a sentence that is cut, has no exclamation mark, has another gap or another product.
	/// </summary>
	/// <param name="text">The login text.</param>
	/// <param name="isGreeting">Whether the fingerprint takes the text.</param>
	[Theory]
	[InlineData("Welcome to VyOS!", true)]
	[InlineData("welcome to vyos!", true)]
	[InlineData("WELCOME TO VYOS!", true)]
	[InlineData("Welcome to VyOS!\r\n\r\n   ┌── ┐\r\n   . VyOS 2026.03\r\n", true)]
	[InlineData("\r\nWelcome to VyOS!\r\n", true)]
	[InlineData("Last login: Fri Oct  9 12:51:13 2026 from 192.168.127.1\r\r\nWelcome to VyOS!", true)]
	[InlineData("Welcome to VyOS", false)]
	[InlineData("Welcome to VyOS.", false)]
	[InlineData("Welcome to  VyOS!", false)]
	[InlineData("Welcome  to VyOS!", false)]
	[InlineData("Welcome to Vyatta!", false)]
	[InlineData("Welcome to the Nokia SR Linux CLI.", false)]
	[InlineData("Hello, this is FRRouting (version 10.7.1_git).", false)]
	[InlineData("", false)]
	public void Detection_PatternOfTheGreeting_TakesOnlyTheSentenceOfTheLoginShell(string text, bool isGreeting)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		DetectionSignature greeting = VyosPlatform.Descriptor.Detection[0];

		// Act
		bool matched = Regex.IsMatch(text, greeting.Pattern, greeting.Options);

		// Assert
		Assert.Equal(isGreeting, matched);
	}

	/// <summary>
	/// Verifies, for each text, whether the pattern of the product line takes it: the word <c>Version</c> and a colon at the start of a line, blanks, and the product name as a whole word, without regard to letter case, in a reply of one line or of several; never a blank or text
	/// before the word, no blank after the colon, a name that runs into more letters or digits, or another product.
	/// </summary>
	/// <param name="text">The reply to <c>show version</c>.</param>
	/// <param name="isProductLine">Whether the fingerprint takes the text.</param>
	[Theory]
	[InlineData("Version:          VyOS 1.3.3", true)]
	[InlineData("version: vyos 1.4", true)]
	[InlineData("VERSION: VYOS", true)]
	[InlineData("Version:\tVyOS 2026.03", true)]
	[InlineData("Version: \t VyOS 2026.03", true)]
	[InlineData("Version:          VyOS 1.3.3\nRelease train:    equuleus", true)]
	[InlineData("Version:          VyOS 2026.03\r\nRelease train:    circinus\r\n", true)]
	[InlineData("show version\r\nVersion:          VyOS 2026.03\r\nRelease train:    circinus", true)]
	[InlineData("Version: VyOS-1.3", true)]
	[InlineData("Version: VyOS", true)]
	[InlineData(" Version: VyOS 1.3.3", false)]
	[InlineData("\tVersion: VyOS 1.3.3", false)]
	[InlineData("x Version: VyOS 1.3.3", false)]
	[InlineData("Version:VyOS 1.3.3", false)]
	[InlineData("Version: VyOSx", false)]
	[InlineData("Version: VyOS1", false)]
	[InlineData("Version: VyOS_2", false)]
	[InlineData("Version: Vyatta 6.6", false)]
	[InlineData("Release train: VyOS", false)]
	[InlineData("Version: Cisco IOS Software", false)]
	[InlineData("FRRouting 10.7.1_git (n1) on Linux(6.8.0-generic).", false)]
	[InlineData("", false)]
	public void Detection_PatternOfTheProductLine_TakesOnlyTheVersionLineThatNamesTheProduct(string text, bool isProductLine)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		DetectionSignature version = VyosPlatform.Descriptor.Detection[1];

		// Act
		bool matched = Regex.IsMatch(text, version.Pattern, version.Options);

		// Assert
		Assert.Equal(isProductLine, matched);
	}

	/// <summary>
	/// Verifies the detection end to end, with the greeting of the login and with the reply to <c>show version</c> alone: the registry of a host that added the driver reports VyOS for the device at the accuracy of a fingerprint that only the platform prints, and the registry of a host
	/// that did not add it reports no such platform, because the detector reads the fingerprints from the descriptions of the registry only.
	/// </summary>
	/// <param name="banner">The text the device prints at login.</param>
	/// <param name="versionReply">The reply of the device to <c>show version</c>.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData("Welcome to VyOS!\r\n", "% Unknown command")]
	[InlineData("", VYOS_VERSION)]
	[InlineData("Welcome to VyOS!\r\n", VYOS_VERSION)]
	public async Task Detect_AVyosDevice_IsReportedOnlyByAHostThatAddedTheDriver(string banner, string versionReply)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(banner);
		ArgumentNullException.ThrowIfNull(versionReply);
		DeviceDriverRegistry with = RegistryOf(static drivers => drivers.AddVyosDriver());
		DeviceDriverRegistry without = RegistryOf(null);

		// Act
		DeviceTypeDetectionResult found = await DetectAsync(with, banner, string.Empty, versionReply);
		DeviceTypeDetectionResult missed = await DetectAsync(without, banner, string.Empty, versionReply);

		// Assert
		Assert.Equal("vyos", found.BestMatch);
		Assert.Equal(90, found.BestAccuracy);
		Assert.Equal(["vyos:90"], found.Candidates.Select(static candidate => $"{candidate.DeviceType}:{candidate.Accuracy}"));
		Assert.NotEqual("vyos", missed.BestMatch);
		Assert.DoesNotContain(missed.Candidates, static candidate => candidate.DeviceType == "vyos");
	}

	/// <summary>
	/// Verifies that a device that prints neither the greeting nor the product line is not reported as VyOS by a host that added the driver: a banner that mentions the product only inside a sentence, and a version reply of another product or with a blank before the word, give no
	/// candidate, so the two fingerprints are exact and are not fooled by the echo of a command.
	/// </summary>
	/// <param name="banner">The text the device prints at login.</param>
	/// <param name="reply">The reply of the device to <c>show version</c>.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData("Welcome to a router that runs something other than VyOS.\r\n", "% Unknown command: show version")]
	[InlineData("\r\n", "Version: Cisco IOS Software, Version 15.1")]
	[InlineData("\r\n", "  Version:          VyOS 1.4.0")]
	[InlineData("\r\n", "% Unknown command: show version")]
	public async Task Detect_ADeviceThatIsNotVyos_IsNotReportedAsVyosEvenWhenTheDriverIsAdded(string banner, string reply)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(banner);
		ArgumentNullException.ThrowIfNull(reply);
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddVyosDriver());

		// Act
		DeviceTypeDetectionResult result = await DetectAsync(registry, banner, string.Empty, reply);

		// Assert
		Assert.NotEqual("vyos", result.BestMatch);
		Assert.DoesNotContain(result.Candidates, static candidate => candidate.DeviceType == "vyos");
	}

	/// <summary>
	/// Verifies the priority against the Linux shell that VyOS also is: a VyOS login shell answers <c>uname -a</c> with a Linux kernel line as well, but the router platform is reported at the specific accuracy and the Linux platform, whose accuracy is the shared one, is not
	/// reported next to it; a plain Linux host that does not know the VyOS command is reported as Linux alone; and a host that did not add the VyOS driver reports the same VyOS shell as Linux. The registry holds the default drivers, so the Linux driver is registered in all three.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task Detect_AVyosShellThatAnswersUnameA_IsReportedAsVyosAndNotAsLinux()
	{
		// Arrange
		DeviceDriverRegistry withVyos = TestRegistries.Build(static drivers => drivers.AddVyosDriver());
		DeviceDriverRegistry withoutVyos = TestRegistries.Build(static drivers => drivers.RemoveVyosDriver());

		// Act
		DeviceTypeDetectionResult vyos = await DetectAsync(withVyos, "Welcome to VyOS!\r\n", KERNEL_LINE, VYOS_VERSION);
		DeviceTypeDetectionResult vyosByCommands = await DetectAsync(withVyos, string.Empty, KERNEL_LINE, VYOS_VERSION);
		DeviceTypeDetectionResult plain = await DetectAsync(withVyos, string.Empty, "Linux host 6.8.0-generic #1 SMP x86_64 GNU/Linux", "bash: show: command not found");
		DeviceTypeDetectionResult vyosWithoutTheDriver = await DetectAsync(withoutVyos, "Welcome to VyOS!\r\n", KERNEL_LINE, VYOS_VERSION);

		// Assert
		Assert.Equal(["vyos:90"], vyos.Candidates.Select(static candidate => $"{candidate.DeviceType}:{candidate.Accuracy}"));
		Assert.Equal("vyos", vyos.BestMatch);
		Assert.Equal(["vyos:90"], vyosByCommands.Candidates.Select(static candidate => $"{candidate.DeviceType}:{candidate.Accuracy}"));
		Assert.Equal(["linux:75"], plain.Candidates.Select(static candidate => $"{candidate.DeviceType}:{candidate.Accuracy}"));
		Assert.Equal("linux", plain.BestMatch);
		Assert.Equal(["linux:75"], vyosWithoutTheDriver.Candidates.Select(static candidate => $"{candidate.DeviceType}:{candidate.Accuracy}"));
		Assert.Equal("linux", vyosWithoutTheDriver.BestMatch);
	}

	/// <summary>
	/// Verifies the description of the platform with fixed literals: the name <c>vyos</c> and its two aliases in order, the config family that has no patterns of its own, the login of the transport only, no fallback platform of templates, no file-transfer platform, no
	/// privilege elevation, no dialog login, the log-out command and the return character, and that the description validates clean and is the one the registry holds under the name and under both aliases.
	/// </summary>
	[Fact]
	public void Descriptor_OfVyos_HasTheNameTheTwoAliasesTheFamilyOfNoPlatformAndNoElevation()
	{
		// Arrange
		PlatformDescriptor platform = VyosPlatform.Descriptor;
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddVyosDriver());

		// Assert
		Assert.Equal("vyos", platform.Name);
		Assert.Equal(["vyatta_vyos", "brocade_vyos"], platform.Aliases);
		Assert.Equal(ConfigFamilyId.None, platform.ConfigFamily);
		Assert.Equal([TransportLoginStyle.TransportAuthenticated], platform.AcceptedLogins);
		Assert.Empty(platform.TemplateFallbackPlatforms);
		Assert.Null(platform.FileTransferPlatform);
		Assert.Null(platform.Enable);
		Assert.Null(platform.DialogLogin);
		Assert.Equal("exit", platform.Terminal.LogoutCommand);
		Assert.Equal("\n", platform.Terminal.EnterSequence);
		Assert.Empty(platform.Validate());
		Assert.All(_threeKeys, key =>
		{
			Assert.True(registry.TryGetPlatform(key, out PlatformDescriptor? registered));
			Assert.Same(platform, registered);
		});
	}

	/// <summary>
	/// Verifies the template platforms of the driver: the platform of a device type is the device type itself, so the three names of the platform are the three template platforms, and the template platforms that the driver lists for its three keys are exactly the three names of the
	/// pack of the package.
	/// </summary>
	[Fact]
	public void TemplatePlatforms_OfTheDriver_AreTheThreeNamesOfTheDriver()
	{
		// Arrange
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddVyosDriver());

		// Act
		string[] platforms = [.. _threeKeys.Select(key => registry.Resolve(key).GetTemplatePlatform(key))];
		string[] listed = [.. _threeKeys.SelectMany(key => registry.Resolve(key).GetTemplatePlatforms(key)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(["brocade_vyos", "vyatta_vyos", "vyos"], platforms);
		Assert.Equal(["brocade_vyos", "vyatta_vyos", "vyos"], listed);
	}

	/// <summary>
	/// Verifies the span that the prompt pattern takes: the <c>[edit]</c> context line is part of the match when it stands in front of the prompt (with the line end it prints, a lone line feed, a carriage return and line feed, or a doubled carriage return), the match starts at the beginning of that
	/// context line and not earlier, and the match of a plain prompt is that prompt line alone, whatever lines stand above it.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="span">What the pattern matches in it.</param>
	[Theory]
	[InlineData("[edit]\r\nvyos@vyos# ", "[edit]\r\nvyos@vyos# ")]
	[InlineData("[edit]\r\r\nvyos@vyos# ", "[edit]\r\r\nvyos@vyos# ")]
	[InlineData("[edit]\nvyos@vyos# ", "[edit]\nvyos@vyos# ")]
	[InlineData("show configuration\r\n[edit]\r\nvyos@vyos# ", "[edit]\r\nvyos@vyos# ")]
	[InlineData("show version\r\nVersion:          VyOS 2026.03\r\nadmin@n1:~$ ", "admin@n1:~$ ")]
	[InlineData("vyos@vyos# ", "vyos@vyos# ")]
	public void Prompt_PatternOfTheDescription_MatchesThePromptWithTheEditLineInFrontAndNothingAbove(string text, string span)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		ArgumentNullException.ThrowIfNull(span);
		PromptSpec prompt = VyosPlatform.Descriptor.Prompt;

		// Act
		Match match = Regex.Match(text, prompt.Pattern!, prompt.PatternOptions | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));

		// Assert
		Assert.True(match.Success);
		Assert.Equal(span, match.Value);
	}

	/// <summary>
	/// Verifies, for each text, whether the prompt pattern takes it for a prompt: an operational or configuration prompt that ends the text with at most blanks after it, with the <c>[edit]</c> context line in front of it (its line end may be <c>\r\r\n</c>) or without, and never
	/// a text that goes on after the terminator, a text that ends at a line end, a line of the banner or the echo of a command.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="isPrompt">Whether the text ends in a prompt.</param>
	[Theory]
	[InlineData("vyos@vyos:~$ ", true)]
	[InlineData("vyos@vyos:~$", true)]
	[InlineData("admin@n1:~$ \t", true)]
	[InlineData("vyos@vyos# ", true)]
	[InlineData("[edit]\r\r\nvyos@vyos# ", true)]
	[InlineData("[edit]\r\nvyos@vyos# ", true)]
	[InlineData("[edit]\nvyos@vyos# ", true)]
	[InlineData("show version\r\nVersion:          VyOS 2026.03\r\nadmin@n1:~$ ", true)]
	[InlineData("n1>", true)]
	[InlineData("vyos@vyos:~$ show version", false)]
	[InlineData("vyos@vyos:~$ \n", false)]
	[InlineData("vyos@vyos:~$ \r\n", false)]
	[InlineData("vyos@vyos# set system host-name edge", false)]
	[InlineData("Last login: Fri Oct  9 12:51:13 2026 from 192.168.127.1\r\r\n", false)]
	[InlineData("WARNING: This is a technology preview for future LTS release and may contain\r\n", false)]
	[InlineData("Welcome to VyOS!\r\n", false)]
	[InlineData("[edit]\r\r\n", false)]
	[InlineData("", false)]
	public void Prompt_PatternOfTheDescription_TakesOnlyATerminatorAtTheEndOfTheTextForAPrompt(string text, bool isPrompt)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		PromptSpec prompt = VyosPlatform.Descriptor.Prompt;

		// Act
		bool matched = Regex.IsMatch(text, prompt.Pattern!, prompt.PatternOptions | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));

		// Assert
		Assert.Equal(isPrompt, matched);
	}

	/// <summary>
	/// Verifies, for each text, whether the rule of the configuration mode takes it: a <c>#</c> that ends the text with at most blanks after it, and never the operational prompt, a prompt that goes on after the terminator, or a line end after it.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="isConfig">Whether the rule takes the text.</param>
	[Theory]
	[InlineData("vyos@vyos# ", true)]
	[InlineData("vyos@vyos#", true)]
	[InlineData("vyos@vyos# \t", true)]
	[InlineData("[edit]\r\r\nvyos@vyos# ", true)]
	[InlineData("#", true)]
	[InlineData("vyos@vyos:~$ ", false)]
	[InlineData("vyos@vyos>", false)]
	[InlineData("vyos@vyos# x", false)]
	[InlineData("vyos@vyos#\n", false)]
	[InlineData("vyos@vyos# \r\n", false)]
	[InlineData("", false)]
	public void Modes_RuleOfTheConfigurationMode_TakesAHashAtTheEndOfTheTextOnly(string text, bool isConfig)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		ModeRule mode = VyosPlatform.Descriptor.Prompt.Modes.Single();

		// Act
		bool matched = Regex.IsMatch(text, mode.Pattern, mode.Options | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));

		// Assert
		Assert.Equal(isConfig, matched);
	}

	/// <summary>
	/// Verifies the retrieval and the configuration mode of the description with fixed literals: the command that reads the running configuration (and none for the startup configuration), the command that enters the configuration mode and the text that proves it, the command that
	/// leaves it and the prompt that proves it, the refusal pattern, the command that answers a refusal and that a reply to the exit that never reaches the operational prompt is left to the check of the mode.
	/// </summary>
	[Fact]
	public void Descriptor_OfVyos_HasTheRetrievalAndTheConfigurationModeWithTheRefusalAnswer()
	{
		// Arrange
		PlatformDescriptor platform = VyosPlatform.Descriptor;
		DeviceDriver driver = RegistryOf(static drivers => drivers.AddVyosDriver()).Resolve(KEY);

		// Assert
		Assert.Equal("show configuration", platform.Retrieval.RunningCommand);
		Assert.Equal("show configuration", driver.GetConfigCommand(ConfigSource.Running));
		Assert.Null(driver.GetConfigCommand(ConfigSource.Startup));
		ConfigSpec config = platform.Config!;
		Assert.Equal("configure", config.EnterCommand);
		Assert.Equal(@"\[edit\]", config.EnterExpect);
		Assert.Equal("exit", config.ExitCommand);
		Assert.Equal(@"\$[ \t]*\z", config.ExitExpect);
		Assert.Equal(@"Cannot exit: configuration modified[\s\S]*#[ \t]*\z", config.ExitRefusalPattern);
		Assert.Equal("exit discard", config.ExitRefusalCommand);
		Assert.True(config.ExitTimeoutDefersToModeCheck);
		Assert.False(config.IsEnableMode);
		Assert.Equal(PlatformMode.Config, config.TargetMode);
	}

	/// <summary>
	/// Verifies, for each text, whether the expectation of the entering command and the expectation of the leaving command take it: the context line <c>[edit]</c> proves the configuration mode, the operational prompt that ends the text proves that the mode was left, and never a
	/// look-alike or a configuration prompt.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="entered">Whether the expectation of the entering command takes it.</param>
	/// <param name="left">Whether the expectation of the leaving command takes it.</param>
	[Theory]
	[InlineData("configure\r\n[edit]\r\r\nvyos@vyos# ", true, false)]
	[InlineData("[edit]", true, false)]
	[InlineData("exit\r\nvyos@vyos:~$ ", false, true)]
	[InlineData("vyos@vyos:~$", false, true)]
	[InlineData("vyos@vyos:~$ \t", false, true)]
	[InlineData("vyos@vyos:~$ x", false, false)]
	[InlineData("vyos@vyos:~$\n", false, false)]
	[InlineData("[ edit ]", false, false)]
	[InlineData("edit", false, false)]
	[InlineData("vyos@vyos# ", false, false)]
	[InlineData("", false, false)]
	public void Config_ExpectationsOfTheDescription_TakeTheContextLineAndTheOperationalPromptOnly(string text, bool entered, bool left)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		ConfigSpec config = VyosPlatform.Descriptor.Config!;

		// Act
		bool enteredMatched = Regex.IsMatch(text, config.EnterExpect!, config.EnterExpectOptions | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));
		bool leftMatched = Regex.IsMatch(text, config.ExitExpect!, config.ExitExpectOptions | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));

		// Assert
		Assert.Equal(entered, enteredMatched);
		Assert.Equal(left, leftMatched);
	}

	/// <summary>
	/// Verifies, for each text, whether the pattern of the refusal to leave the configuration mode takes it: the refusal text and then any text up to a configuration prompt that ends the text with at most blanks after it, so the read waits for the prompt that follows the
	/// refusal, and never the refusal without its prompt, a refusal that ends at the operational prompt, a prompt that goes on, or another text.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="isRefusal">Whether the pattern takes the text.</param>
	[Theory]
	[InlineData("exit\r\n[edit]\r\r\nadmin@n1# exit\r\nCannot exit: configuration modified.\r\nUse 'exit discard' to discard the changes and exit.\r\n[edit]\r\r\nadmin@n1# ", true)]
	[InlineData("Cannot exit: configuration modified.\r\nUse 'exit discard' to discard the changes and exit.\r\nvyos@vyos# ", true)]
	[InlineData("Cannot exit: configuration modified\nvyos@vyos#", true)]
	[InlineData("Cannot exit: configuration modified.\r\nvyos@vyos# \t", true)]
	[InlineData("Cannot exit: configuration modified.\r\nUse 'exit discard' to discard the changes and exit.\r\n", false)]
	[InlineData("Cannot exit: configuration modified.", false)]
	[InlineData("Cannot exit: configuration modified.\r\nvyos@vyos:~$ ", false)]
	[InlineData("Cannot exit: configuration modified.\r\nvyos@vyos# x", false)]
	[InlineData("Cannot exit: configuration modified.\r\nvyos@vyos#\n", false)]
	[InlineData("Cannot exit: configuration  modified.\r\nvyos@vyos# ", false)]
	[InlineData("vyos@vyos# ", false)]
	[InlineData("", false)]
	public void Config_RefusalPatternOfTheDescription_TakesTheRefusalOnceItsConfigurationPromptHasArrived(string text, bool isRefusal)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);

		// Act
		bool matched = Regex.IsMatch(text, VyosPlatform.Descriptor.Config!.ExitRefusalPattern!, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));

		// Assert
		Assert.Equal(isRefusal, matched);
	}

	/// <summary>
	/// Verifies the commit of the description with fixed literals: the candidate model whose lines belong to the session and are dropped with it, the rejection that discards everything, the discard on exit, the commit command, the comment feature with its template and the five
	/// characters that a comment may not hold, the two success texts, the empty reply that counts as success and the bare Enter before the commit line.
	/// </summary>
	[Fact]
	public void Descriptor_OfVyos_HasTheCandidateCommitWithTheQuotedCommentAndTheFiveRejectedCharacters()
	{
		// Arrange
		CommitSpec commit = VyosPlatform.Descriptor.Commit;

		// Assert
		Assert.Equal(CommitModel.Candidate, commit.Model);
		Assert.Equal(CandidateLifetime.Session, commit.Lifetime);
		Assert.Equal(RejectModel.DiscardsAll, commit.Reject);
		Assert.True(commit.DiscardOnExit);
		Assert.False(commit.DiscardOnEntry);
		Assert.Equal("commit", commit.Command);
		Assert.Equal(CommitFeatures.Comment, commit.Features);
		Assert.Equal("commit comment \"{comment}\"", commit.CommentTemplate);
		Assert.Equal("\"\\$`!", commit.CommentRejectedCharacters);
		Assert.Equal(5, commit.CommentRejectedCharacters.Length);
		Assert.Equal([@"(?m)^[ \t]*WARNING:", @"(?m)^[ \t]*No configuration changes to commit"], commit.SuccessPatterns);
		Assert.True(commit.EmptyReplyIsSuccess);
		Assert.True(commit.ProbePromptFirst);
		Assert.False(commit.LeavesModeAfterCommit);
	}

	/// <summary>
	/// Verifies, for each reply, whether one of the two success texts of a commit takes it: a warning line that the device prints for a commit that worked, and the note that nothing was staged, each at the start of a line with at most blanks before it, and never a failure,
	/// a warning that does not start its line, or another text.
	/// </summary>
	/// <param name="text">The reply to the commit.</param>
	/// <param name="isSuccess">Whether one pattern takes it.</param>
	[Theory]
	[InlineData("WARNING: BGP neighbor \"192.0.2.9\" requires address-family!", true)]
	[InlineData("  WARNING: BGP neighbor \"192.0.2.9\" requires address-family!", true)]
	[InlineData("\tWARNING: x", true)]
	[InlineData("[ protocols bgp ]\r\n\r\nWARNING: BGP neighbor \"192.0.2.9\" requires address-family!\r\n", true)]
	[InlineData("No configuration changes to commit", true)]
	[InlineData("commit\r\nNo configuration changes to commit\r\n", true)]
	[InlineData("   No configuration changes to commit", true)]
	[InlineData("Commit failed", false)]
	[InlineData("x WARNING: y", false)]
	[InlineData("Not a WARNING: y", false)]
	[InlineData("Warning: configuration changes have not been saved.", false)]
	[InlineData("x No configuration changes to commit", false)]
	[InlineData("", false)]
	public void Commit_SuccessPatternsOfTheDescription_TakeTheWarningAndTheNoteAtTheStartOfALine(string text, bool isSuccess)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		CommitSpec commit = VyosPlatform.Descriptor.Commit;

		// Act
		bool matched = commit.SuccessPatterns.Any(pattern => Regex.IsMatch(text, pattern, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2)));

		// Assert
		Assert.Equal(isSuccess, matched);
	}

	/// <summary>
	/// Verifies the rejection patterns of the description with fixed literals: the two captured patterns of a rejected line and of a rejected commit and the pattern of a commit refused by the lock, taken from a public post, their scopes, origins and sources.
	/// </summary>
	[Fact]
	public void Descriptor_OfVyos_HasTheThreeCapturedRejectionPatternsAndTheDocumentedCommitLockOne()
	{
		// Arrange
		ErrorPattern[] patterns = [.. VyosPlatform.Descriptor.ErrorPatterns];

		// Assert
		Assert.Equal(4, patterns.Length);
		Assert.Equal(@"^[ \t]*Invalid[ \t]+command:", patterns[3].Pattern);
		Assert.Equal(RegexOptions.Multiline, patterns[3].Options);
		Assert.Equal(ErrorScope.ConfigLine, patterns[3].Scope);
		Assert.Equal(PatternOrigin.Capture, patterns[3].Origin);
		Assert.Equal(@"^[ \t]*(?:Configuration[ \t]+path:(?=[^\r\n]*\bis[ \t]+not[ \t]+valid)|Set[ \t]+failed)(?![\w-])", patterns[0].Pattern);
		Assert.Equal(RegexOptions.Multiline, patterns[0].Options);
		Assert.Equal(ErrorScope.ConfigLine, patterns[0].Scope);
		Assert.Equal(PatternOrigin.Capture, patterns[0].Origin);
		Assert.Equal("vyos-2026.03 lab: set with an invalid path", patterns[0].Source);
		Assert.Equal("Failed to generate committed config|Commit failed", patterns[1].Pattern);
		Assert.Equal(RegexOptions.None, patterns[1].Options);
		Assert.Equal(ErrorScope.Commit, patterns[1].Scope);
		Assert.Equal(PatternOrigin.Capture, patterns[1].Origin);
		Assert.Equal("vyos-2026.03 lab: commit of a candidate the device rejects", patterns[1].Source);
		Assert.Equal(@"^[ \t]*Configuration system temporarily locked due to another commit in progress", patterns[2].Pattern);
		Assert.Equal(RegexOptions.Multiline, patterns[2].Options);
		Assert.Equal(ErrorScope.Commit, patterns[2].Scope);
		Assert.Equal(PatternOrigin.Documentation, patterns[2].Origin);
		Assert.Equal("https://forum.vyos.io/t/configuration-system-temporarily-locked-due-to-another-commit-in-progress-with-container-environment/9235", patterns[2].Source);
	}

	/// <summary>
	/// Verifies, for each text, whether the default error pattern of the driver (the one of a configuration line) takes it: the two lines that VyOS prints for a rejected <c>set</c> (in the captured replies and alone), with a leading blank or tab and a colon or line end after the last
	/// word, and never the text of a line VyOS accepts silently, the note about a value that exists, the warning of a commit, the unsaved-changes warning, the refusal to exit, the first line of a configuration, a command that holds the words, a text that runs on after the words, or the
	/// failure texts of a commit, which belong to the scope of the commit.
	/// </summary>
	/// <param name="text">The text the device printed.</param>
	/// <param name="isRejection">Whether the pattern takes it.</param>
	[Theory]
	[InlineData("set bogus path\r\n\r\n  Configuration path: [bogus] is not valid\r\n  Set failed\r\n\r\n[edit]\r\r\nadmin@n1# ", true)]
	[InlineData("set system snmp community SECRETCOMM authorization ro\r\n\r\n  Configuration path: system [snmp] is not valid\r\n  Set failed\r\n\r\n[edit]\r\r\nadmin@n1# ", true)]
	[InlineData("  Set failed\r\n", true)]
	[InlineData("  Configuration path: interfaces ethernet [eth9] is not valid\r\n", true)]
	[InlineData("\tSet failed\r\n", true)]
	[InlineData("Set failed", true)]
	[InlineData("Set  failed", true)]
	[InlineData("Set failed:", true)]
	[InlineData("Configuration path: [x] is not valid", true)]
	[InlineData("Configuration path:[x]  is   not\tvalid", true)]
	[InlineData("  Configuration path: [interfaces loopback lo description nt-live-idem] already exists\r\n", false)]
	[InlineData("Configuration path: [x] is valid", false)]
	[InlineData("Configuration path [x] is not valid", false)]
	[InlineData("Cannot exit: configuration modified.\r\n", false)]
	[InlineData("Warning: configuration changes have not been saved.\r\n", false)]
	[InlineData("WARNING: BGP neighbor \"192.0.2.9\" requires address-family!\r\n", false)]
	[InlineData("No configuration changes to commit\r\n", false)]
	[InlineData("Commit failed\r\n", false)]
	[InlineData("Failed to generate committed config\r\n", false)]
	[InlineData("interfaces {\r\n", false)]
	[InlineData("set interfaces ethernet eth0 description 'Set failed'\r\n", false)]
	[InlineData("set interfaces ethernet eth0 description \"Configuration path: [x] is not valid\"\r\n", false)]
	[InlineData("x Set failed\r\n", false)]
	[InlineData("Set failedness\r\n", false)]
	[InlineData("Set failed-over\r\n", false)]
	[InlineData("Set failed_x\r\n", false)]
	[InlineData("set failed\r\n", false)]
	[InlineData("Configuration path:\r\n  [x] is not valid\r\n", false)]
	[InlineData("LLDP is not configured\r\n", false)]
	[InlineData("\r\n  Invalid command: show interfaces [ehternet]\r\n\r\n", true)]
	[InlineData("set interfaces ethernet eth0 description 'Invalid command: x'\r\n", false)]
	[InlineData("", false)]
	public void DefaultErrorPattern_OfTheDriver_TakesTheTwoLinesOfARejectedSetAndNotTheNotes(string text, bool isRejection)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		Regex pattern = new(RegistryOf(static drivers => drivers.AddVyosDriver()).Resolve(KEY).DefaultErrorPattern, RegexOptions.Multiline, TimeSpan.FromSeconds(2));

		// Act
		bool matched = pattern.IsMatch(text);

		// Assert
		Assert.Equal(isRejection, matched);
	}

	/// <summary>
	/// Verifies the default error pattern against the whole captured replies of a real VyOS: the two replies to a rejected <c>set</c> are rejections, and none of the other captured replies (a line accepted silently, the entering of the mode, a commit with a warning, a comparison
	/// that found no difference, the unsaved-changes warning, the reply of LLDP that is not configured, the note about a value that exists and the note that nothing was staged) is.
	/// </summary>
	[Fact]
	public void DefaultErrorPattern_OfTheDriver_TakesTheCapturedRejectionsAndNoOtherCapture()
	{
		// Arrange
		Regex pattern = new(RegistryOf(static drivers => drivers.AddVyosDriver()).Resolve(KEY).DefaultErrorPattern, RegexOptions.Multiline, TimeSpan.FromSeconds(2));
		string[] rejections = [VyosTranscripts.SET_BOGUS_PATH, VyosTranscripts.SET_SNMP_UNDER_SYSTEM];
		string[] others =
		[
			VyosTranscripts.SET_ACCEPTED,
			VyosTranscripts.CONFIGURE,
			VyosTranscripts.COMMIT_WITH_WARNING,
			VyosTranscripts.COMPARE_CLEAN,
			VyosTranscripts.EXIT_AFTER_COMMIT,
			VyosTranscripts.EXIT_REFUSED,
			VyosTranscripts.SHOW_LLDP_NOT_CONFIGURED,
			VyosTranscripts.SET_ALREADY_EXISTS,
			VyosTranscripts.COMMIT_NO_CHANGES,
			VyosTranscripts.SAVE,
			string.Join("\r\n", VyosTranscripts.ShowConfigurationLines),
		];

		// Assert
		Assert.All(rejections, rejection => Assert.Matches(pattern, rejection));
		Assert.All(others, other => Assert.DoesNotMatch(pattern, other));
	}

	/// <summary>
	/// Verifies the port-state profile of the platform with fixed literals: the status command, the four diagnostic commands, the command that takes an interface down and the one that brings it up, the three patterns of the flag list of <c>ip link</c> (which the Linux platform
	/// holds in the same text), the two texts that tell an interface that does not exist, and that a change needs no explicit allow.
	/// </summary>
	[Fact]
	public void PortStateProfile_OfVyos_HasTheCommandsThePatternsAndNoExplicitAllow()
	{
		// Arrange
		PortStateProfile profile = ProfileOf();

		// Assert
		Assert.Equal("show interfaces ethernet {interface}", profile.StatusCommand);
		Assert.Equal(["show interfaces ethernet {interface}", "show interfaces ethernet {interface} physical", "show lldp neighbors interface {interface}", "show log | match {interface}"], profile.DiagnosticCommands);
		Assert.Equal(["set interfaces ethernet {interface} disable"], profile.ShutdownCommands);
		Assert.Equal(["delete interfaces ethernet {interface} disable"], profile.NoShutdownCommands);
		Assert.Equal([LINK_ADMIN_DOWN], profile.AdminDownPatterns);
		Assert.Equal([LINK_OPER_UP], profile.OperUpPatterns);
		Assert.Equal([LINK_OPER_DOWN], profile.OperDownPatterns);
		Assert.Equal(["does not exist", "Cannot find device"], profile.NotFoundPatterns);
		Assert.False(profile.RequiresExplicitAllow);
	}

	/// <summary>
	/// Verifies that the three flag-list patterns of the package are the same text as the ones that the Linux platform holds for the same kernel output: the copy of the package changes together with the copy of the Linux package or a test of the profiles fails there.
	/// </summary>
	[Fact]
	public void PortStateProfile_OfVyos_HoldsTheSamePatternTextAsTheLinuxPlatform()
	{
		// Arrange
		DeviceDriverRegistry registry = TestRegistries.Build(static drivers => drivers.AddVyosDriver());
		PortStateProfile vyos = ProfileOf();

		// Act
		PortStateProfile? linux = registry.GetPortStateProfile("linux")?.Profile;

		// Assert
		Assert.NotNull(linux);
		Assert.Equal(linux.AdminDownPatterns, vyos.AdminDownPatterns);
		Assert.Equal(linux.OperUpPatterns, vyos.OperUpPatterns);
		Assert.Equal(linux.OperDownPatterns, vyos.OperDownPatterns);
	}

	/// <summary>
	/// Verifies, for each flag list that <c>show interfaces ethernet</c> prints, which of the three patterns of the profile take it: an interface without the <c>UP</c> flag is administratively down, one with <c>UP</c> and <c>LOWER_UP</c> is up, and one with <c>UP</c> and without
	/// <c>LOWER_UP</c> has no carrier; a flag that only starts like another (<c>UPLINK</c>, <c>LOWER_UPPER</c>, <c>LOWER</c>) is not that flag, a line without the number prefix is read the same, and a text that is no flag list is none of the three.
	/// </summary>
	/// <param name="line">The first line of the reply.</param>
	/// <param name="adminDown">Whether the pattern of the administratively down state takes it.</param>
	/// <param name="operUp">Whether the pattern of the up state takes it.</param>
	/// <param name="operDown">Whether the pattern of the state without carrier takes it.</param>
	[Theory]
	[InlineData("2: eth0: <BROADCAST,MULTICAST,UP,LOWER_UP> mtu 1500 qdisc fq_codel state UP", false, true, false)]
	[InlineData("eth0: <BROADCAST,MULTICAST,UP,LOWER_UP> mtu 1500", false, true, false)]
	[InlineData("2: eth0: <BROADCAST,MULTICAST> mtu 1500 qdisc noop state DOWN", true, false, false)]
	[InlineData("2: eth0: <BROADCAST,MULTICAST,UP> mtu 1500 qdisc fq_codel state DOWN", false, false, true)]
	[InlineData("2: eth0: <NO-CARRIER,BROADCAST,MULTICAST,UP> mtu 1500 qdisc fq_codel state DOWN", false, false, true)]
	[InlineData("2: eth0: <UP,BROADCAST,MULTICAST> mtu 1500", false, false, true)]
	[InlineData("3: eth1: <BROADCAST,MULTICAST,UPLINK> mtu 1500", true, false, false)]
	[InlineData("3: eth1: <BROADCAST,MULTICAST,U> mtu 1500", true, false, false)]
	[InlineData("3: eth1: <BROADCAST,MULTICAST,UP,LOWER> mtu 1500", false, false, true)]
	[InlineData("3: eth1: <BROADCAST,MULTICAST,UP,LOWER_UPPER> mtu 1500", false, false, true)]
	[InlineData("3: eth1: <BROADCAST,MULTICAST,UP,LOWER_> mtu 1500", false, false, true)]
	[InlineData("3: eth1: <BROADCAST,MULTICAST,UP,LOW> mtu 1500", false, false, true)]
	[InlineData("3: eth1: <>", true, false, false)]
	[InlineData("3: eth1: <LOWER_UP>", true, true, false)]
	[InlineData("3: eth1: <BROADCAST,MULTICAST,UP,LOWER_UP,DYNAMIC> mtu 1500", false, true, false)]
	[InlineData("Interface \"eth9\" does not exist!", false, false, false)]
	[InlineData("", false, false, false)]
	[InlineData("2: eth0 <BROADCAST,UP,LOWER_UP>", false, false, false)]
	public void PortStateProfile_PatternsOfVyos_ClassifyTheFlagListOfTheInterface(string line, bool adminDown, bool operUp, bool operDown)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(line);
		PortStateProfile profile = ProfileOf();

		// Act
		bool adminDownMatched = Regex.IsMatch(line, profile.AdminDownPatterns[0], RegexOptions.CultureInvariant | RegexOptions.Multiline, TimeSpan.FromSeconds(2));
		bool operUpMatched = Regex.IsMatch(line, profile.OperUpPatterns[0], RegexOptions.CultureInvariant | RegexOptions.Multiline, TimeSpan.FromSeconds(2));
		bool operDownMatched = Regex.IsMatch(line, profile.OperDownPatterns[0], RegexOptions.CultureInvariant | RegexOptions.Multiline, TimeSpan.FromSeconds(2));

		// Assert
		Assert.Equal(adminDown, adminDownMatched);
		Assert.Equal(operUp, operUpMatched);
		Assert.Equal(operDown, operDownMatched);
	}

	/// <summary>
	/// Verifies, for each reply, whether one of the two texts of the profile tells that the interface is not there: the sentence of the kernel and the sentence of the CLI, and never the flag list or another text.
	/// </summary>
	/// <param name="text">The text of the reply.</param>
	/// <param name="notFound">Whether one pattern takes it.</param>
	[Theory]
	[InlineData("Interface \"eth9\" does not exist!", true)]
	[InlineData("Device \"eth9\" does not exist.", true)]
	[InlineData("Cannot find device \"eth9\"", true)]
	[InlineData("show interfaces ethernet eth9\r\nCannot find device \"eth9\"\r\nadmin@n1:~$ ", true)]
	[InlineData("2: eth0: <BROADCAST,MULTICAST,UP,LOWER_UP> mtu 1500", false)]
	[InlineData("LLDP is not configured", false)]
	[InlineData("can't find device", false)]
	[InlineData("cannot find device", false)]
	[InlineData("", false)]
	public void PortStateProfile_NotFoundPatternsOfVyos_TakeTheTwoTextsOnly(string text, bool notFound)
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
	/// Verifies that the profile is one instance that the description of the platform holds as its port-state entry, that it validates clean, that a host reads it from the registry under all three keys only while the driver is registered, that a change on the platform needs a
	/// commit and the candidate is the one of the session, and that the registry does not hold it for a host that did not add the driver or removed it again.
	/// </summary>
	[Fact]
	public void PortStateProfile_OfVyos_IsTheEntryOfTheDescriptionAndInTheRegistryOfAHostThatAddedTheDriverOnly()
	{
		// Arrange
		DeviceDriverRegistry with = RegistryOf(static drivers => drivers.AddVyosDriver());
		DeviceDriverRegistry without = RegistryOf(null);
		DeviceDriverRegistry removed = RegistryOf(static drivers => drivers.AddVyosDriver().RemoveVyosDriver());

		// Act
		ResolvedPortStateProfile?[] held = [.. _threeKeys.Select(key => with.GetPortStateProfile(key))];

		// Assert
		Assert.All(held, static profile => Assert.NotNull(profile));
		Assert.All(held, static profile => Assert.Same(VyosPortStateProfile.Value, profile!.Profile));
		Assert.True(VyosPlatform.Descriptor.TryGetExtension("port-state", out PortStateProfile? entry));
		Assert.Same(VyosPortStateProfile.Value, entry);
		Assert.All(_threeKeys, key => Assert.Null(without.GetPortStateProfile(key)));
		Assert.All(_threeKeys, key => Assert.Null(removed.GetPortStateProfile(key)));
		List<PlatformViolation> violations = [];
		VyosPortStateProfile.Value.Validate("port-state", violations);
		Assert.Empty(violations);
		Assert.All(held, static profile => Assert.True(profile!.CommitAfter));
		Assert.All(held, static profile => Assert.False(profile!.SharedCandidate));
	}

	/// <summary>
	/// Verifies what the config family of the platform does to the text of a configuration, for the platform name: with the driver the device type <c>vyos</c> has no family of its own, so only the patterns that every platform shares apply and a line that only another family drops
	/// (here a rule that the host added for a family of its own) stays; with a host that never added the driver and after the driver was removed the device type names no platform, so it applies every family and the line is dropped.
	/// </summary>
	[Fact]
	public void Normalize_OfTheDeviceTypeVyos_AppliesNoFamilyWithTheDriverAndEveryFamilyWithoutIt()
	{
		// Act
		string with = NormalizerOf(static drivers => drivers.AddVyosDriver(), OTHER_FAMILY_LINE).Normalize(MIXED_CONFIG, KEY);
		string without = NormalizerOf(null, OTHER_FAMILY_LINE).Normalize(MIXED_CONFIG, KEY);
		string removed = NormalizerOf(static drivers => drivers.AddVyosDriver().RemoveVyosDriver(), OTHER_FAMILY_LINE).Normalize(MIXED_CONFIG, KEY);

		// Assert
		Assert.Equal(MIXED_CONFIG_NO_FAMILY, with);
		Assert.Equal(MIXED_CONFIG_EVERY_FAMILY, without);
		Assert.Equal(MIXED_CONFIG_EVERY_FAMILY, removed);
	}

	/// <summary>
	/// Verifies what the config family switches do to the text of a configuration, for the two aliases: with the driver, with a host that never added it and after the driver was removed the aliases apply every family and the line that only
	/// another family drops is dropped, so the text and the hash of a configuration read under an alias are those of every variant. The switches stay in force after the removal, and without any switch a name that no platform holds applies every family anyway.
	/// </summary>
	/// <param name="alias">The alias of the platform.</param>
	[Theory]
	[InlineData("vyatta_vyos")]
	[InlineData("brocade_vyos")]
	public void Normalize_OfTheAliases_AppliesEveryFamilyWithAndWithoutTheDriver(string alias)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(alias);

		// Act
		string with = NormalizerOf(static drivers => drivers.AddVyosDriver(), OTHER_FAMILY_LINE).Normalize(MIXED_CONFIG, alias);
		string withUpperCase = NormalizerOf(static drivers => drivers.AddVyosDriver(), OTHER_FAMILY_LINE).Normalize(MIXED_CONFIG, alias.ToUpperInvariant());
		string withBlanks = NormalizerOf(static drivers => drivers.AddVyosDriver(), OTHER_FAMILY_LINE).Normalize(MIXED_CONFIG, " " + alias + " ");
		string without = NormalizerOf(null, OTHER_FAMILY_LINE).Normalize(MIXED_CONFIG, alias);
		string removed = NormalizerOf(static drivers => drivers.AddVyosDriver().RemoveVyosDriver(), OTHER_FAMILY_LINE).Normalize(MIXED_CONFIG, alias);

		// Assert
		Assert.Equal(MIXED_CONFIG_EVERY_FAMILY, with);
		Assert.Equal(MIXED_CONFIG_EVERY_FAMILY, withUpperCase);
		Assert.Equal(MIXED_CONFIG_EVERY_FAMILY, withBlanks);
		Assert.Equal(MIXED_CONFIG_EVERY_FAMILY, without);
		Assert.Equal(MIXED_CONFIG_EVERY_FAMILY, removed);
	}

	/// <summary>
	/// Verifies that the name <c>vyos</c> is the only name of the platform that has no family switch: the family of the platform does the work for it while the driver is registered, so the name that the platform gets from the description and the names that the switches give differ
	/// only in the text of a configuration that another family treats differently, and the three names give three results only with the driver (one result for <c>vyos</c>, one for both aliases).
	/// </summary>
	[Fact]
	public void Normalize_OfTheThreeNames_GivesTwoDifferentResultsWithTheDriverAndOneWithout()
	{
		// Arrange
		ConfigNormalizer with = NormalizerOf(static drivers => drivers.AddVyosDriver(), OTHER_FAMILY_LINE);
		ConfigNormalizer without = NormalizerOf(null, OTHER_FAMILY_LINE);

		// Act
		string[] withDriver = [.. _threeKeys.Select(name => with.Normalize(MIXED_CONFIG, name))];
		string[] withoutDriver = [.. _threeKeys.Select(name => without.Normalize(MIXED_CONFIG, name))];

		// Assert
		Assert.Equal([MIXED_CONFIG_EVERY_FAMILY, MIXED_CONFIG_EVERY_FAMILY, MIXED_CONFIG_NO_FAMILY], withDriver);
		Assert.Equal([MIXED_CONFIG_EVERY_FAMILY, MIXED_CONFIG_EVERY_FAMILY, MIXED_CONFIG_EVERY_FAMILY], withoutDriver);
	}

	private static PortStateProfile ProfileOf()
	{
		Assert.True(RegistryOf(static drivers => drivers.AddVyosDriver()).TryGetPlatform(KEY, out PlatformDescriptor? platform));
		Assert.True(platform.TryGetExtension("port-state", out PortStateProfile? profile));
		return profile;
	}

	private async Task<DeviceTypeDetectionResult> DetectAsync(DeviceDriverRegistry registry, string banner, string unameReply, string showVersionReply)
	{
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time, HOST_PROMPT);
		_ = transport.Emit(banner + HOST_PROMPT);
		transport.Responder = write =>
		{
			string command = write.TrimEnd('\r', '\n');
			string output = command switch
			{
				"uname -a" => unameReply,
				"show version" => showVersionReply,
				_ => string.Empty,
			};
			return [new ScriptChunk(command + "\r\n" + (output.Length == 0 ? string.Empty : output + "\r\n") + HOST_PROMPT)];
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
