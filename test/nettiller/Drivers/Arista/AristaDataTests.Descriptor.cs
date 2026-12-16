// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Arista;

public sealed partial class AristaDataTests
{
	/// <summary>
	/// Verifies the fingerprint of the platform with fixed literals: one signature, the reply to <c>show version</c> read as a command reply, matched without regard to letter case and culture, with the two words as whole words, at the priority of a fingerprint that only the
	/// platform prints.
	/// </summary>
	[Fact]
	public void Detection_OfThePlatform_HoldsTheShowVersionSignatureAtTheSpecificPriority()
	{
		// Arrange
		PlatformDescriptor platform = PlatformOf();

		// Assert
		DetectionSignature banner = Assert.Single(platform.Detection);
		Assert.Equal(DetectionSource.Command, banner.Source);
		Assert.Equal("show version", banner.Command);
		Assert.Equal(@"\b(?:Arista|vEOS)\b", banner.Pattern);
		Assert.Equal(RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, banner.Options);
		Assert.Equal(90, banner.Priority);
		Assert.Equal(90, DetectionSignature.SPECIFIC_PRIORITY);
	}

	/// <summary>
	/// Verifies the detection end to end for each reply to <c>show version</c> of the table: the registry of a host that added the driver reports the platform at the accuracy of a fingerprint that only the platform prints for the replies that identify it and no candidate of
	/// this platform for the look-alikes, and the registry of a host that did not add the driver reports no candidate of this platform for any of them, because the detector reads the fingerprints from the descriptions of the registry only; the built-in platform of the core that
	/// fingerprints the reply of IOS is reported either way.
	/// </summary>
	/// <param name="reply">The reply of the device to <c>show version</c>.</param>
	/// <param name="candidates">The candidates of a host with the driver as "device type:accuracy", comma separated, in the order reported; empty for none.</param>
	/// <param name="withoutTheDriver">The candidates of a host without the driver in the same form.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[MemberData(nameof(ReplyRows))]
	public async Task Detect_AReplyToShowVersion_IsReportedOnlyByAHostThatAddedTheDriver(string reply, string candidates, string withoutTheDriver)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(reply);
		ArgumentNullException.ThrowIfNull(candidates);
		ArgumentNullException.ThrowIfNull(withoutTheDriver);
		DeviceDriverRegistry with = RegistryOf(static drivers => drivers.AddAristaDriver());
		DeviceDriverRegistry without = RegistryOf(null);

		// Act
		DeviceTypeDetectionResult found = await DetectAsync(with, reply);
		DeviceTypeDetectionResult missed = await DetectAsync(without, reply);

		// Assert
		Assert.Equal(candidates, string.Join(',', found.Candidates.Select(static candidate => $"{candidate.DeviceType}:{candidate.Accuracy}")));
		Assert.Equal(candidates.Length == 0 ? null : candidates[..candidates.IndexOf(':', StringComparison.Ordinal)], found.BestMatch);
		Assert.Equal(withoutTheDriver, string.Join(',', missed.Candidates.Select(static candidate => $"{candidate.DeviceType}:{candidate.Accuracy}")));
		Assert.NotEqual("arista_eos", missed.BestMatch);
	}

	/// <summary>
	/// Verifies the description of the platform with fixed literals: the name <c>arista_eos</c>, no alias, the config family <c>eos</c> (so the family is the one of this platform and not every family), the two logins that the platform accepts (the login of the transport and
	/// the dialog in the session), no template platform of its own (the template platform is the name), no fallback and no file transfer platform.
	/// </summary>
	[Fact]
	public void Descriptor_OfThePlatform_HasTheNameNoAliasTheFamilyTheLoginsAndTheTemplatePlatform()
	{
		// Arrange
		PlatformDescriptor platform = PlatformOf();
		DeviceDriverRegistry registry = RegistryOf(static drivers => drivers.AddAristaDriver());

		// Act
		string[] templatePlatforms = [.. registry.Resolve(DEVICE_TYPE).GetTemplatePlatforms(DEVICE_TYPE)];

		// Assert
		Assert.Equal("arista_eos", platform.Name);
		Assert.Empty(platform.Aliases);
		Assert.Equal("eos", platform.ConfigFamily.Name);
		Assert.NotEqual(ConfigFamilyId.All, platform.ConfigFamily);
		Assert.Equal([TransportLoginStyle.TransportAuthenticated, TransportLoginStyle.InBandDialog], platform.AcceptedLogins);
		Assert.Null(platform.TemplatePlatform);
		Assert.Empty(platform.TemplateFallbackPlatforms);
		Assert.Null(platform.FileTransferPlatform);
		Assert.Equal(["arista_eos"], templatePlatforms);
		Assert.Empty(platform.Validate());
	}

	/// <summary>
	/// Verifies the dialog login of the platform with fixed literals: the patterns of the user-name and password questions, no prompt pattern, the four refusals, no message of a missing password, both answers written with a carriage return, and no question that the dialog
	/// answers.
	/// </summary>
	[Fact]
	public void Descriptor_OfThePlatform_HasTheDialogLoginLiterals()
	{
		// Arrange
		DialogLoginSpec dialog = Assert.IsAssignableFrom<DialogLoginSpec>(PlatformOf().DialogLogin);

		// Assert
		Assert.Equal(@"(?:user[ \t]?name|user|(?<!last[ \t])login)[^\r\n:]{0,40}:[ \t]*\z", dialog.UserNamePattern);
		Assert.Equal(@"(?:password|passcode)[^\r\n:]{0,40}:[ \t]*\z", dialog.PasswordPattern);
		Assert.Null(dialog.PromptPattern);
		Assert.Equal(
			[
				@"login[ \t]+(?:incorrect|invalid|failed)",
				@"authentication[ \t]+(?:failed|failure|fail)",
				@"access[ \t]+denied",
				@"bad[ \t]+(?:passwords|secrets)",
			],
			dialog.RefusalPatterns);
		Assert.Null(dialog.NoPasswordPattern);
		Assert.Equal("\r", dialog.UserNameTerminator);
		Assert.Equal("\r", dialog.PasswordTerminator);
		Assert.Empty(dialog.Questions);
	}

	/// <summary>
	/// Verifies, for each text of the table, which texts the user-name question of the dialog login takes, in any letter case as the engine reads it: the word <c>login</c>, <c>user</c> or <c>user name</c>, at most forty characters that are no colon and no line end, a colon and blanks at
	/// the end of the text, and not the word of the last-login banner.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="expected">Whether the text is the question.</param>
	[Theory]
	[InlineData("login: ", true)]
	[InlineData("\r\nLogin:", true)]
	[InlineData("Username: ", true)]
	[InlineData("USERNAME:   ", true)]
	[InlineData("User name: ", true)]
	[InlineData("User\tName:", true)]
	[InlineData("user: ", true)]
	[InlineData("Username (admin): ", true)]
	[InlineData("Last login: Mon Jan  1 00:00:00 2030 from 10.0.0.1\r\nUsername: ", true)]
	[InlineData("last  login: ", true)]
	[InlineData("login", false)]
	[InlineData("login: x", false)]
	[InlineData("username\r\n:", false)]
	[InlineData("Enter your name: ", false)]
	[InlineData("Last login: ", false)]
	[InlineData("LAST\tlogin: ", false)]
	[InlineData("Username is required to continue the session for the device before the end: ", false)]
	[InlineData("Password: ", false)]
	[InlineData("", false)]
	public void DialogLogin_UserNameQuestion_TakesTheWordAndAColonAtTheEndOfTheText(string text, bool expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		DialogLoginSpec dialog = Assert.IsAssignableFrom<DialogLoginSpec>(PlatformOf().DialogLogin);

		// Act
		bool matched = Regex.IsMatch(text, dialog.UserNamePattern, RegexOptions.IgnoreCase, TimeSpan.FromSeconds(2));

		// Assert
		Assert.Equal(expected, matched);
	}

	/// <summary>
	/// Verifies, for each text of the table, which texts the password question of the dialog login takes, in any letter case as the engine reads it: the word <c>password</c> or <c>passcode</c>, at most forty characters that are no colon and no line end, a colon and blanks at
	/// the end of the text.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="expected">Whether the text is the question.</param>
	[Theory]
	[InlineData("Password: ", true)]
	[InlineData("password:", true)]
	[InlineData("PASSWORD:   ", true)]
	[InlineData("Passcode: ", true)]
	[InlineData("Password for netops: ", true)]
	[InlineData("\r\nThe password: expires in three days\r\nPassword: ", true)]
	[InlineData("Password", false)]
	[InlineData("Password: x", false)]
	[InlineData("Pass word:", false)]
	[InlineData("password\r\n:", false)]
	[InlineData("Password for a user whose name is far too long to fit in forty characters: ", false)]
	[InlineData("login: ", false)]
	[InlineData("", false)]
	public void DialogLogin_PasswordQuestion_TakesTheWordAndAColonAtTheEndOfTheText(string text, bool expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		DialogLoginSpec dialog = Assert.IsAssignableFrom<DialogLoginSpec>(PlatformOf().DialogLogin);

		// Act
		bool matched = Regex.IsMatch(text, dialog.PasswordPattern, RegexOptions.IgnoreCase, TimeSpan.FromSeconds(2));

		// Assert
		Assert.Equal(expected, matched);
	}

	/// <summary>
	/// Verifies, for each text of the table, which texts the refusals of the dialog login take, in any letter case as the engine reads it: a login that is incorrect, invalid or failed, an authentication that failed, an access that is
	/// denied, and a plural of passwords or secrets that is bad.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="refused">Whether one of the four refusals takes the text.</param>
	[Theory]
	[InlineData("Login incorrect", true)]
	[InlineData("login  invalid", true)]
	[InlineData("LOGIN FAILED", true)]
	[InlineData("% Authentication failed", true)]
	[InlineData("authentication failure", true)]
	[InlineData("Authentication fail", true)]
	[InlineData("Access denied", true)]
	[InlineData("Bad passwords", true)]
	[InlineData("Bad secrets", true)]
	[InlineData("Login successful", false)]
	[InlineData("Last login: Mon Jan  1", false)]
	[InlineData("authentication", false)]
	[InlineData("Bad password", false)]
	[InlineData("accessdenied", false)]
	[InlineData("Password required", false)]
	[InlineData("", false)]
	public void DialogLogin_Refusals_TakeTheTextsOfTheDevice(string text, bool refused)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		DialogLoginSpec dialog = Assert.IsAssignableFrom<DialogLoginSpec>(PlatformOf().DialogLogin);

		// Act
		bool refusedMatched = dialog.RefusalPatterns.Any(pattern => Regex.IsMatch(text, pattern, RegexOptions.IgnoreCase, TimeSpan.FromSeconds(2)));

		// Assert
		Assert.Equal(refused, refusedMatched);
	}

	/// <summary>
	/// Verifies the prompt and the terminal of the platform with fixed literals: the three terminators (the hash, the angle bracket and the dollar sign of a shell), no pattern of the prompt as a whole, the whole host name as the base prompt, found after the setup, the reply
	/// prompt trusted, the three mode rules in the order the prompt is tried (configuration, privileged, user), and a terminal that strips escape sequences and nothing else of its own.
	/// </summary>
	[Fact]
	public void Descriptor_OfThePlatform_HasThePromptTheModeRulesAndTheTerminal()
	{
		// Arrange
		PlatformDescriptor platform = PlatformOf();

		// Assert
		Assert.Equal(["#", ">", "$"], platform.Prompt.Terminators);
		Assert.Null(platform.Prompt.Pattern);
		Assert.Equal(RegexOptions.None, platform.Prompt.PatternOptions);
		Assert.Null(platform.Prompt.BasePromptMaxLength);
		Assert.Null(platform.Prompt.BasePromptStrip);
		Assert.Null(platform.Prompt.BasePromptLead);
		Assert.True(platform.Prompt.TrustsReplyPrompt);
		Assert.True(platform.Prompt.BasePromptAfterSetup);
		Assert.False(platform.Prompt.RebaseOnModeChange);
		Assert.False(platform.Prompt.BlankLineBeforePrompt);
		Assert.Equal(3, platform.Prompt.Modes.Count);
		Assert.Equal(PlatformMode.Config, platform.Prompt.Modes[0].Mode);
		Assert.Equal(@"\(conf[^()\r\n]*\)#[ \t]*\z", platform.Prompt.Modes[0].Pattern);
		Assert.Equal(RegexOptions.None, platform.Prompt.Modes[0].Options);
		Assert.Equal(PlatformMode.Enable, platform.Prompt.Modes[1].Mode);
		Assert.Equal(@"#[ \t]*\z", platform.Prompt.Modes[1].Pattern);
		Assert.Equal(RegexOptions.None, platform.Prompt.Modes[1].Options);
		Assert.Equal(PlatformMode.User, platform.Prompt.Modes[2].Mode);
		Assert.Equal(@">[ \t]*\z", platform.Prompt.Modes[2].Pattern);
		Assert.Equal(RegexOptions.None, platform.Prompt.Modes[2].Options);
		Assert.True(platform.Terminal.RemovesEscapeSequences);
		Assert.Null(platform.Terminal.PreStripPattern);
		Assert.Equal("vt100", platform.Terminal.TermType);
		Assert.Equal(511, platform.Terminal.PtyColumns);
		Assert.Equal(1000, platform.Terminal.PtyRows);
		Assert.Equal("\n", platform.Terminal.EnterSequence);
		Assert.Null(platform.Terminal.LinefeedPattern);
		Assert.Equal("\u0003", platform.Terminal.InterruptSequence);
		Assert.Null(platform.Terminal.LoginNameSuffix);
		Assert.Equal("exit", platform.Terminal.LogoutCommand);
	}

	/// <summary>
	/// Verifies the enable, the configuration mode, the retrieval, the save, the rejections and the commit model of the platform with fixed literals: the command that raises the privilege, the pattern of its secret question (case-insensitive), the command that lowers it, the
	/// command that enters the configuration mode and the pattern it is read to, the command that leaves it, the two commands that read the configuration, the save that is run in the privileged mode after a prompt probe, with no question and no success marker, the three
	/// patterns of a rejection and the immediate commit model.
	/// </summary>
	[Fact]
	public void Descriptor_OfThePlatform_HasTheEnableTheConfigurationModeTheRetrievalTheSaveAndTheRejections()
	{
		// Arrange
		PlatformDescriptor platform = PlatformOf();
		EnableSpec enable = Assert.IsAssignableFrom<EnableSpec>(platform.Enable);
		ConfigSpec config = Assert.IsAssignableFrom<ConfigSpec>(platform.Config);
		SaveSpec save = Assert.IsAssignableFrom<SaveSpec>(platform.Save);

		// Assert
		Assert.Equal("enable", enable.Command);
		Assert.Equal(@"password[^\r\n]*:[ \t]*\z", enable.SecretPattern);
		Assert.Equal(RegexOptions.IgnoreCase, enable.SecretPatternOptions);
		Assert.Equal("disable", enable.ExitCommand);
		Assert.Equal("configure terminal", config.EnterCommand);
		Assert.Equal(@"\(conf[^()\r\n]*\)#[ \t]*\z", config.EnterExpect);
		Assert.Equal(RegexOptions.None, config.EnterExpectOptions);
		Assert.Equal("end", config.ExitCommand);
		Assert.Null(config.ExitExpect);
		Assert.False(config.IsEnableMode);
		Assert.Equal(PlatformMode.Config, config.TargetMode);
		Assert.Equal("show running-config", platform.Retrieval.RunningCommand);
		Assert.Equal("show startup-config", platform.Retrieval.StartupCommand);
		Assert.Equal("copy running-config startup-config", save.Command);
		Assert.Equal(PlatformMode.Enable, save.RunsIn);
		Assert.True(save.ProbePromptFirst);
		Assert.False(save.LeavesMode);
		Assert.False(save.Confirm);
		Assert.Null(save.ConfirmPattern);
		Assert.Equal(string.Empty, save.ConfirmResponse);
		Assert.Empty(save.SuccessPatterns);
		Assert.False(save.EmptyReplyIsSuccess);
		Assert.Equal(CommitModel.Immediate, platform.Commit.Model);
		Assert.Null(platform.Commit.Command);
		Assert.Equal(3, platform.ErrorPatterns.Count);
		Assert.Equal(@"^[ \t]*% *(?:Invalid input|Invalid command|Incomplete\b|Ambiguous command)", platform.ErrorPatterns[0].Pattern);
		Assert.Equal(ErrorScope.ConfigLine, platform.ErrorPatterns[0].Scope);
		Assert.Equal(@"^[ \t]*% *(?:Invalid input|Invalid command|Incomplete\b|Ambiguous command)", platform.ErrorPatterns[1].Pattern);
		Assert.Equal(ErrorScope.Save, platform.ErrorPatterns[1].Scope);
		Assert.Equal(@"^[ \t]*% *Error\b", platform.ErrorPatterns[2].Pattern);
		Assert.Equal(ErrorScope.Save, platform.ErrorPatterns[2].Scope);
		Assert.All(platform.ErrorPatterns, static pattern => Assert.Equal(RegexOptions.Multiline, pattern.Options));
		Assert.All(platform.ErrorPatterns, static pattern => Assert.Equal(PatternOrigin.Transcript, pattern.Origin));
	}

	/// <summary>
	/// Verifies the remaining timing of the platform with fixed literals: nothing of the timing is set but the preparation time of twenty seconds, so every other wait is the default of the engine.
	/// </summary>
	[Fact]
	public void Descriptor_OfThePlatform_HasTheDefaultTimingButThePreparationTime()
	{
		// Arrange
		TimingSpec timing = PlatformOf().Timing;

		// Assert
		Assert.Equal(TimeSpan.FromMilliseconds(200), timing.SetupSettle);
		Assert.Equal(TimeSpan.FromMilliseconds(200), timing.ModeCheckSettle);
		Assert.Equal(TimeSpan.Zero, timing.CommandSettle);
		Assert.Equal(TimeSpan.FromSeconds(20), timing.PreparationTimeout);
		Assert.Equal(TimeSpan.FromSeconds(120), timing.CommitTimeout);
		Assert.Equal(TimeSpan.FromSeconds(100), timing.SaveTimeout);
		Assert.Equal(TimeSpan.FromSeconds(100), timing.ConfigRetrievalTimeout);
	}
}
