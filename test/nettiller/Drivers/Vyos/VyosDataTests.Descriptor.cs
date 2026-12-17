// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Vyos;

public sealed partial class VyosDataTests
{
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
}
