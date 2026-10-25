// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Arista;

/// <summary>
/// Tests of the pieces of a Cisco-style command line that the package keeps for itself: the eleven constants (the commands and the patterns), the rejection patterns, the setup steps, the enable, configuration, retrieval, save and prompt pieces, and the description that the
/// platform is built from.
/// </summary>
/// <remarks>
/// Every expectation is a fixed literal. The pieces are what the platform description is derived from with the few changes that it makes, so a change to one of them is a change to what the platform sends, reads and rejects, and must be made on purpose.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AristaCliPiecesTests
{
	/// <summary>
	/// Verifies the eleven constants of the pieces with fixed literals: the commands of the setup, the save and the retrieval, and the patterns of the three prompts, the secret question and the two rejections.
	/// </summary>
	[Fact]
	public void Constants_OfThePieces_AreTheFixedLiterals()
	{
		// Assert
		Assert.Equal("terminal width 511", ClassicCliPieces.WIDTH_COMMAND);
		Assert.Equal("terminal length 0", ClassicCliPieces.PAGING_COMMAND);
		Assert.Equal("copy running-config startup-config", ClassicCliPieces.SAVE_COMMAND);
		Assert.Equal("show running-config", ClassicCliPieces.RUNNING_CONFIG_COMMAND);
		Assert.Equal("show startup-config", ClassicCliPieces.STARTUP_CONFIG_COMMAND);
		Assert.Equal(@"\(conf[^()\r\n]*\)#[ \t]*\z", ClassicCliPieces.CONFIG_PROMPT_PATTERN);
		Assert.Equal(@"#[ \t]*\z", ClassicCliPieces.ENABLE_PROMPT_PATTERN);
		Assert.Equal(@">[ \t]*\z", ClassicCliPieces.USER_PROMPT_PATTERN);
		Assert.Equal(@"password[^\r\n]*:[ \t]*\z", ClassicCliPieces.SECRET_QUESTION_PATTERN);
		Assert.Equal(@"^[ \t]*% *(?:Invalid input|Invalid command|Incomplete\b|Ambiguous command)", ClassicCliPieces.REJECTION_PATTERN);
		Assert.Equal(@"^[ \t]*% *Error\b", ClassicCliPieces.SAVE_ERROR_PATTERN);
	}

	/// <summary>
	/// Verifies the three error patterns of the pieces with fixed literals: the rejection of a line of configuration, its copy for the save, and the failed save; the options, the origin and the source that says where the pattern was taken from.
	/// </summary>
	[Fact]
	public void ErrorPatterns_OfThePieces_AreTheRejectionItsCopyForTheSaveAndTheSaveError()
	{
		// Act
		ErrorPattern rejection = ClassicCliPieces.Rejection;
		ErrorPattern copy = ClassicCliPieces.SavePattern;
		ErrorPattern saveError = ClassicCliPieces.SaveError;

		// Assert
		Assert.Equal(@"^[ \t]*% *(?:Invalid input|Invalid command|Incomplete\b|Ambiguous command)", rejection.Pattern);
		Assert.Equal(RegexOptions.Multiline, rejection.Options);
		Assert.Equal(ErrorScope.ConfigLine, rejection.Scope);
		Assert.Equal(PatternOrigin.Transcript, rejection.Origin);
		Assert.Equal("EOS 4.37.0F session: Invalid input and Incomplete recorded. Invalid command and Ambiguous command not recorded on EOS: Cisco IOS transcript in TestKit (CiscoIosScript::RejectedConfig)", rejection.Source);
		Assert.Equal(@"^[ \t]*% *(?:Invalid input|Invalid command|Incomplete\b|Ambiguous command)", copy.Pattern);
		Assert.Equal(RegexOptions.Multiline, copy.Options);
		Assert.Equal(ErrorScope.Save, copy.Scope);
		Assert.Equal(PatternOrigin.Transcript, copy.Origin);
		Assert.Equal("EOS 4.37.0F session: Invalid input and Incomplete recorded. Invalid command and Ambiguous command not recorded on EOS: Cisco IOS transcript in TestKit (CiscoIosScript::RejectedConfig)", copy.Source);
		Assert.Equal(@"^[ \t]*% *Error\b", saveError.Pattern);
		Assert.Equal(RegexOptions.Multiline, saveError.Options);
		Assert.Equal(ErrorScope.Save, saveError.Scope);
		Assert.Equal(PatternOrigin.Transcript, saveError.Origin);
		Assert.Equal("Cisco Community reports of a failed save of the startup configuration (%Error opening nvram:/startup-config); no capture", saveError.Source);
	}

	/// <summary>
	/// Verifies the enable, the configuration mode, the retrieval and the save of the pieces with fixed literals.
	/// </summary>
	[Fact]
	public void EnableConfigRetrievalAndSave_OfThePieces_AreTheFixedLiterals()
	{
		// Act
		EnableSpec enable = ClassicCliPieces.Enable;
		ConfigSpec config = ClassicCliPieces.Config;
		ConfigRetrievalSpec retrieval = ClassicCliPieces.Retrieval;
		SaveSpec save = ClassicCliPieces.Save;

		// Assert
		Assert.Equal("enable", enable.Command);
		Assert.Equal(@"password[^\r\n]*:[ \t]*\z", enable.SecretPattern);
		Assert.Equal("disable", enable.ExitCommand);
		Assert.Equal("configure terminal", config.EnterCommand);
		Assert.Null(config.EnterExpect);
		Assert.Equal("end", config.ExitCommand);
		Assert.Equal("show running-config", retrieval.RunningCommand);
		Assert.Equal("show startup-config", retrieval.StartupCommand);
		Assert.Equal("copy running-config startup-config", save.Command);
		Assert.Equal(PlatformMode.Enable, save.RunsIn);
		Assert.True(save.ProbePromptFirst);
		Assert.False(save.Confirm);
	}

	/// <summary>
	/// Verifies the prompt of the pieces with fixed literals: the base prompt found after the setup and the three mode rules in the order the prompt is tried, with the default terminators, which the platform replaces.
	/// </summary>
	[Fact]
	public void Prompt_OfThePieces_HoldsTheThreeModeRulesAndTheDefaultTerminators()
	{
		// Act
		PromptSpec prompt = ClassicCliPieces.Prompt;

		// Assert
		Assert.True(prompt.BasePromptAfterSetup);
		Assert.False(prompt.TrustsReplyPrompt);
		Assert.Equal(["#", ">"], prompt.Terminators);
		Assert.Equal(3, prompt.Modes.Count);
		Assert.Equal(PlatformMode.Config, prompt.Modes[0].Mode);
		Assert.Equal(@"\(conf[^()\r\n]*\)#[ \t]*\z", prompt.Modes[0].Pattern);
		Assert.Equal(PlatformMode.Enable, prompt.Modes[1].Mode);
		Assert.Equal(@"#[ \t]*\z", prompt.Modes[1].Pattern);
		Assert.Equal(PlatformMode.User, prompt.Modes[2].Mode);
		Assert.Equal(@">[ \t]*\z", prompt.Modes[2].Pattern);
	}

	/// <summary>
	/// Verifies the common description with fixed literals: the name that no device type uses, the pieces it is made of, the three error patterns in order, the immediate commit model, and that it has no detection, no dialog login, no alias and the default family and logins.
	/// </summary>
	[Fact]
	public void Common_OfThePieces_HasTheNameThePiecesTheErrorPatternsAndTheCommitModel()
	{
		// Act
		PlatformDescriptor common = ClassicCliPieces.Common;

		// Assert
		Assert.Equal("classic_cli", common.Name);
		Assert.Empty(common.Aliases);
		Assert.Empty(common.Detection);
		Assert.Null(common.DialogLogin);
		Assert.True(common.Prompt.BasePromptAfterSetup);
		Assert.Equal(3, common.Prompt.Modes.Count);
		Assert.Equal(["terminal width 511", "terminal length 0"], common.Setup.Select(static step => step.Command));
		Assert.Equal("enable", common.Enable?.Command);
		Assert.Equal("configure terminal", common.Config?.EnterCommand);
		Assert.Equal("copy running-config startup-config", common.Save?.Command);
		Assert.Equal("show running-config", common.Retrieval.RunningCommand);
		Assert.Equal(3, common.ErrorPatterns.Count);
		Assert.Equal([ErrorScope.ConfigLine, ErrorScope.Save, ErrorScope.Save], common.ErrorPatterns.Select(static pattern => pattern.Scope));
		Assert.Equal(CommitModel.Immediate, common.Commit.Model);
		Assert.Empty(common.Validate());
	}
}
