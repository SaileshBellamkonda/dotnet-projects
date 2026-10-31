// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Tests of what the Cisco-style platforms share: the pieces a platform of the family is built from, and that a platform made from them validates.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoPlatformTests
{
	/// <summary>
	/// Verifies that the shared description and every piece it is made of have no validation problem.
	/// </summary>
	[Fact]
	public void Common_Validates()
	{
		// Arrange
		// Act
		IReadOnlyList<PlatformViolation> violations = CiscoPlatform.Common.Validate();

		// Assert
		Assert.Empty(violations);
		Assert.Equal("cisco", CiscoPlatform.Common.Name);
	}

	/// <summary>
	/// Verifies that a platform of the family can start from the shared description and change what differs (the name, the abbreviation of the base prompt, the save command), and still validates.
	/// </summary>
	[Fact]
	public void Common_WithThePartsOfAnotherPlatform_Validates()
	{
		// Arrange
		PlatformDescriptor other = CiscoPlatform.Common with
		{
			Name = "cisco_other",
			Prompt = CiscoPlatform.Prompt with { BasePromptMaxLength = 31 },
			Save = CiscoPlatform.Save with { Command = "write memory" },
		};

		// Act
		IReadOnlyList<PlatformViolation> violations = other.Validate();

		// Assert
		Assert.Empty(violations);
		Assert.Equal(31, other.Prompt.BasePromptMaxLength);
		Assert.Equal("write memory", other.Save?.Command);
	}

	/// <summary>
	/// Verifies that a platform without a save (the commit family) validates once it takes the save and its error pattern away.
	/// </summary>
	[Fact]
	public void Common_WithoutASave_ValidatesOnceTheSavePatternIsGone()
	{
		// Arrange
		PlatformDescriptor withoutSave = CiscoPlatform.Common with { Name = "cisco_nosave", Save = null, ErrorPatterns = [CiscoPlatform.Rejection] };

		// Act
		IReadOnlyList<PlatformViolation> violations = withoutSave.Validate();
		IReadOnlyList<PlatformViolation> leftover = (withoutSave with { ErrorPatterns = CiscoPlatform.Common.ErrorPatterns }).Validate();

		// Assert
		Assert.Empty(violations);
		Assert.NotEmpty(leftover);
	}

	/// <summary>
	/// Verifies how the shared prompt reads the mode: the configuration mode of any depth is one mode, the privileged prompt ends in a hash, and a prompt that ends in an angle bracket is the user mode.
	/// </summary>
	[Theory]
	[InlineData("router>", PlatformMode.User)]
	[InlineData("router> ", PlatformMode.User)]
	[InlineData("router#", PlatformMode.Enable)]
	[InlineData("router# ", PlatformMode.Enable)]
	[InlineData("router(config)#", PlatformMode.Config)]
	[InlineData("router(config-if)# ", PlatformMode.Config)]
	[InlineData("router(config-router-af)#", PlatformMode.Config)]
	public void Prompt_ReadsTheModeFromThePromptText(string prompt, PlatformMode expected)
	{
		// Arrange
		// Act
		PlatformMode mode = ModeOf(CiscoPlatform.Prompt, prompt);

		// Assert
		Assert.Equal(expected, mode);
	}

	/// <summary>
	/// Verifies that the question for the enable secret is recognised only when it ends the text, so that a banner which mentions a password and a colon is not taken for the question.
	/// </summary>
	[Theory]
	[InlineData("Password: ", true)]
	[InlineData("enable\r\nPassword:", true)]
	[InlineData("Enable password: ", true)]
	[InlineData("Your password: keep it secret.\r\nrouter>", false)]
	[InlineData("password policy: see the handbook\r\nmore text", false)]
	[InlineData("% Bad passwords\r\n", false)]
	public void Enable_RecognisesTheQuestionForTheSecretOnlyAtTheEndOfTheText(string text, bool expected)
	{
		// Arrange
		EnableSpec enable = CiscoPlatform.Enable;

		// Act
		bool matched = Regex.IsMatch(text, enable.SecretPattern, enable.SecretPatternOptions, TimeSpan.FromSeconds(2));

		// Assert
		Assert.Equal(expected, matched);
	}

	/// <summary>
	/// Verifies the percent-sign rejections of the family at the start of a line, with any number of spaces and no tab or line end between the percent sign and the words, and that text which only resembles a rejection is
	/// not one.
	/// </summary>
	[Theory]
	[InlineData("% Invalid input detected at '^' marker.", true)]
	[InlineData("  % Invalid input detected at '^' marker.", true)]
	[InlineData("% Incomplete command.", true)]
	[InlineData("% Ambiguous command:  \"sh\"", true)]
	[InlineData("% Invalid command at '^' marker.", true)]
	[InlineData("%  Invalid input detected at '^' marker.", true)]
	[InlineData("%     Incomplete command.", true)]
	[InlineData("%\tInvalid input detected at '^' marker.", false)]
	[InlineData("% \tInvalid command at '^' marker.", false)]
	[InlineData("%\nInvalid input detected at '^' marker.", false)]
	[InlineData("%\r\nIncomplete command.", false)]
	[InlineData("text\r\n% Invalid input detected at '^' marker.", true)]
	[InlineData("%LINK-3-UPDOWN: Interface Gi0/1, changed state to up", false)]
	[InlineData("Invalid input detected", false)]
	[InlineData("hostname invalid-input-lab", false)]
	[InlineData("% Incompleteness is a virtue", false)]
	public void Rejection_MatchesTheRejectionTextAtTheStartOfALine(string reply, bool expected)
	{
		// Arrange
		ErrorPattern rejection = CiscoPlatform.Rejection;

		// Act
		bool matched = Regex.IsMatch(reply, rejection.Pattern, rejection.Options, TimeSpan.FromSeconds(2));

		// Assert
		Assert.Equal(expected, matched);
	}

	/// <summary>
	/// Verifies that the rejection pattern applies to a configuration line and the save pattern to a save, that both carry the same expression, and that the origin of the text is a transcript.
	/// </summary>
	[Fact]
	public void Rejection_AppliesToConfigurationLines_AndTheSavePatternToTheSave()
	{
		// Arrange
		// Act
		// Assert
		Assert.Equal(ErrorScope.ConfigLine, CiscoPlatform.Rejection.Scope);
		Assert.Equal(ErrorScope.Save, CiscoPlatform.SavePattern.Scope);
		Assert.Equal(@"^[ \t]*% *(?:Invalid input|Invalid command|Incomplete\b|Ambiguous command)", CiscoPlatform.Rejection.Pattern);
		Assert.Equal(@"^[ \t]*% *(?:Invalid input|Invalid command|Incomplete\b|Ambiguous command)", CiscoPlatform.SavePattern.Pattern);
		Assert.Equal(RegexOptions.Multiline, CiscoPlatform.Rejection.Options);
		Assert.Equal(RegexOptions.Multiline, CiscoPlatform.SavePattern.Options);
		Assert.Equal(PatternOrigin.Transcript, CiscoPlatform.Rejection.Origin);
		Assert.Equal(PatternOrigin.Transcript, CiscoPlatform.SavePattern.Origin);
	}

	/// <summary>
	/// Verifies the commands that display the configurations, and that a source the family cannot display has none.
	/// </summary>
	[Theory]
	[InlineData(ConfigSource.Running, "show running-config")]
	[InlineData(ConfigSource.Startup, "show startup-config")]
	public void ConfigCommand_NamesTheCommandOfTheSource(ConfigSource source, string? expected)
	{
		// Arrange
		// Act
		string? command = CiscoPlatform.ConfigCommand(source);

		// Assert
		Assert.Equal(expected, command);
	}

	/// <summary>
	/// Verifies that a source the family cannot display has no command.
	/// </summary>
	[Fact]
	public void ConfigCommand_WithAnUnknownSource_IsNull()
	{
		// Arrange
		// Act
		string? command = CiscoPlatform.ConfigCommand((ConfigSource)99);

		// Assert
		Assert.Null(command);
	}

	private static PlatformMode ModeOf(PromptSpec prompt, string text)
	{
		foreach (ModeRule rule in prompt.Modes)
		{
			if (Regex.IsMatch(text, rule.Pattern, rule.Options, TimeSpan.FromSeconds(2)))
			{
				return rule.Mode;
			}
		}

		return PlatformMode.User;
	}
}
