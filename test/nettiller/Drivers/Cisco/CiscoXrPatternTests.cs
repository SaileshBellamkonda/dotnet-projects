// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Tests of the bounds of the text patterns of the IOS XR description: the three questions a commit can ask, the question that leaving the configuration mode asks, and the end of the configuration prompt.
/// </summary>
/// <remarks>
/// <para>
/// Every row is a text the device prints and whether the pattern matches it; the expectation is what the pattern does today. A question is answered only when its text is the last text received, so a row with a line end,
/// a character, or a line after the question is a text that must not be answered. The commit questions are evaluated with the options of the question, the other patterns without options.
/// </para>
/// <para>
/// The replace question has two forms, <c>Proceed? [no]:</c> and, with the words of the sentence in front of it, <c>Do you wish to proceed? [no]:</c>; the second one starts with a lower case letter after its own words,
/// so only a row that starts with <c>Do you wish to proceed</c> in lower case shows that the form is in the pattern.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoXrPatternTests
{
	private const string REPLACE_INTRO = "This commit will replace or remove the entire running configuration. This\r\noperation can be service affecting.\r\n";

	private const string OTHER_COMMITS_INTRO = "One or more commits have occurred from other configuration sessions since this session started.\r\nYou can use the 'show configuration commit changes' command to browse the changes.\r\n";

	private const string OTHER_COMMITS_QUESTION = "Do you wish to proceed with this commit anyway? [no]:";

	private const string EXIT_QUESTION = "Uncommitted changes found, commit them before exiting(yes/no/cancel)? [cancel]:";

	private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(2);

	/// <summary>
	/// Verifies the answers of the three questions as fixed text: the large configuration is confirmed with <c>y</c>, the commits of other sessions are declined with <c>n</c>, which fails the commit, and the replace is
	/// confirmed with <c>yes</c>.
	/// </summary>
	[Fact]
	public void Questions_AnswerYForALargeConfigurationNoForOtherCommitsAndYesForAReplace()
	{
		// Arrange
		CommitQuestion large = CiscoXrPlatform.LargeConfiguration;
		CommitQuestion others = CiscoXrPlatform.OtherCommits;
		CommitQuestion replace = CiscoXrPlatform.Replace;

		// Act
		// Assert
		Assert.Equal("y", large.Answer);
		Assert.False(large.Aborts);
		Assert.Equal("n", others.Answer);
		Assert.True(others.Aborts);
		Assert.Equal("yes", replace.Answer);
		Assert.False(replace.Aborts);
	}

	/// <summary>
	/// Verifies the question for a large configuration: the sentence, one or two spaces and no other gap, <c>Confirm? [y/n][confirm]</c>, and at most spaces or tabs, at the end of the text, in that case.
	/// </summary>
	/// <param name="text">The text the device prints.</param>
	/// <param name="expected">Whether the pattern matches it.</param>
	[Theory]
	[InlineData("This could be a few minutes if your config is large. Confirm? [y/n][confirm]", true)]
	[InlineData("This could be a few minutes if your config is large.  Confirm? [y/n][confirm]", true)]
	[InlineData("This could be a few minutes if your config is large. Confirm? [y/n][confirm] ", true)]
	[InlineData("This could be a few minutes if your config is large.  Confirm? [y/n][confirm]\t", true)]
	[InlineData("This could be a few minutes if your config is large.  Confirm? [y/n][confirm] \t ", true)]
	[InlineData("commit\r\nThis could be a few minutes if your config is large.  Confirm? [y/n][confirm]", true)]
	[InlineData("This could be a few minutes if your config is large.   Confirm? [y/n][confirm]", false)]
	[InlineData("This could be a few minutes if your config is large.Confirm? [y/n][confirm]", false)]
	[InlineData("This could be a few minutes if your config is large.\tConfirm? [y/n][confirm]", false)]
	[InlineData("This could be a few minutes if your config is large. \tConfirm? [y/n][confirm]", false)]
	[InlineData("This could be a few minutes if your config is large.  Confirm? [y/n][confirm]\r\n", false)]
	[InlineData("This could be a few minutes if your config is large.  Confirm? [y/n][confirm]\n", false)]
	[InlineData("This could be a few minutes if your config is large.  Confirm? [y/n][confirm]x", false)]
	[InlineData("This could be a few minutes if your config is large.  Confirm? [y/n][confirm] y", false)]
	[InlineData("this could be a few minutes if your config is large.  Confirm? [y/n][confirm]", false)]
	[InlineData("This could be a few minutes if your config is large.  confirm? [y/n][confirm]", false)]
	[InlineData("This could be a few minutes if your config is large.  Confirm? [y/n]", false)]
	[InlineData("Confirm? [y/n][confirm]", false)]
	public void LargeConfigurationPattern_WithSpacesAndTextAroundTheQuestion_MatchesOneOrTwoSpacesAndTheEndOfTheText(string text, bool expected)
	{
		// Arrange
		CommitQuestion question = CiscoXrPlatform.LargeConfiguration;

		// Act
		bool matched = Regex.IsMatch(text, question.Pattern, question.Options, _timeout);

		// Assert
		Assert.Equal(expected, matched);
	}

	/// <summary>
	/// Verifies the question for a replace: the sentence that the commit replaces or removes the running configuration, any lines after it, and <c>Proceed? [no]:</c> or <c>Do you wish to proceed? [no]:</c>, at most spaces
	/// or tabs after the colon, at the end of the text, in that case.
	/// </summary>
	/// <param name="text">The text the device prints.</param>
	/// <param name="expected">Whether the pattern matches it.</param>
	[Theory]
	[InlineData(REPLACE_INTRO + "Proceed? [no]:", true)]
	[InlineData(REPLACE_INTRO + "Do you wish to proceed? [no]:", true)]
	[InlineData(REPLACE_INTRO + "Proceed? [no]: ", true)]
	[InlineData(REPLACE_INTRO + "Do you wish to proceed? [no]:\t", true)]
	[InlineData(REPLACE_INTRO + "Do you wish to proceed? [no]: \t ", true)]
	[InlineData("This commit will replace or remove the entire running configuration. Proceed? [no]:", true)]
	[InlineData("This commit will replace or remove the entire running configuration. Do you wish to proceed? [no]:", true)]
	[InlineData(REPLACE_INTRO + "Proceed? [no]:\r\n", false)]
	[InlineData(REPLACE_INTRO + "Do you wish to proceed? [no]:\r\n", false)]
	[InlineData(REPLACE_INTRO + "Do you wish to proceed? [no]:\n", false)]
	[InlineData(REPLACE_INTRO + "Proceed? [no]: yes", false)]
	[InlineData(REPLACE_INTRO + "Do you wish to proceed? [no]: yes", false)]
	[InlineData(REPLACE_INTRO + "Do you wish to proceed? [no]:x", false)]
	[InlineData(REPLACE_INTRO + "proceed? [no]:", false)]
	[InlineData(REPLACE_INTRO + "PROCEED? [no]:", false)]
	[InlineData(REPLACE_INTRO + "Do you wish to proceed with this commit anyway? [no]:", false)]
	[InlineData(REPLACE_INTRO + "Proceed? [yes]:", false)]
	[InlineData(REPLACE_INTRO + "Proceed? [no]", false)]
	[InlineData(REPLACE_INTRO + "Proceed?[no]:", false)]
	[InlineData("Proceed? [no]:", false)]
	[InlineData("This commit will replace or remove the entire running configuration\r\nProceed? [no]:", false)]
	[InlineData("this commit will replace or remove the entire running configuration. Proceed? [no]:", false)]
	public void ReplacePattern_WithBothFormsAndTextAroundTheQuestion_MatchesEitherFormAtTheEndOfTheText(string text, bool expected)
	{
		// Arrange
		CommitQuestion question = CiscoXrPlatform.Replace;

		// Act
		bool matched = Regex.IsMatch(text, question.Pattern, question.Options, _timeout);

		// Assert
		Assert.Equal(expected, matched);
	}

	/// <summary>
	/// Verifies the question about commits of other sessions: the sentence that one or more commits occurred, any lines after it, and the last line <c>Do you wish to proceed with this commit anyway? [no]:</c>, at most
	/// spaces or tabs after the colon, at the end of the text, in that case.
	/// </summary>
	/// <param name="text">The text the device prints.</param>
	/// <param name="expected">Whether the pattern matches it.</param>
	[Theory]
	[InlineData(OTHER_COMMITS_INTRO + OTHER_COMMITS_QUESTION, true)]
	[InlineData(OTHER_COMMITS_INTRO + OTHER_COMMITS_QUESTION + " ", true)]
	[InlineData(OTHER_COMMITS_INTRO + OTHER_COMMITS_QUESTION + "\t", true)]
	[InlineData(OTHER_COMMITS_INTRO + OTHER_COMMITS_QUESTION + " \t ", true)]
	[InlineData("One or more commits have occurred. " + OTHER_COMMITS_QUESTION, true)]
	[InlineData(OTHER_COMMITS_INTRO + OTHER_COMMITS_QUESTION + "\r\n", false)]
	[InlineData(OTHER_COMMITS_INTRO + OTHER_COMMITS_QUESTION + "\n", false)]
	[InlineData(OTHER_COMMITS_INTRO + OTHER_COMMITS_QUESTION + " no", false)]
	[InlineData(OTHER_COMMITS_INTRO + OTHER_COMMITS_QUESTION + "x", false)]
	[InlineData(OTHER_COMMITS_QUESTION, false)]
	[InlineData(OTHER_COMMITS_INTRO + "Do you wish to proceed with this commit anyway? [no]", false)]
	[InlineData(OTHER_COMMITS_INTRO + "Do you wish to proceed? [no]:", false)]
	[InlineData(OTHER_COMMITS_INTRO + "do you wish to proceed with this commit anyway? [no]:", false)]
	[InlineData("one or more commits have occurred. " + OTHER_COMMITS_QUESTION, false)]
	public void OtherCommitsPattern_WithTextAroundTheQuestion_MatchesTheLastLineAtTheEndOfTheText(string text, bool expected)
	{
		// Arrange
		CommitQuestion question = CiscoXrPlatform.OtherCommits;

		// Act
		bool matched = Regex.IsMatch(text, question.Pattern, question.Options, _timeout);

		// Assert
		Assert.Equal(expected, matched);
	}

	/// <summary>
	/// Verifies that the question that leaving the configuration mode asks is the one the description names for the refusal and that it is answered <c>no</c>, as fixed text.
	/// </summary>
	[Fact]
	public void Descriptor_RefusesTheExitQuestionAndAnswersNo()
	{
		// Arrange
		ConfigSpec config = Assert.IsType<ConfigSpec>(CiscoXrPlatform.Descriptor.Config);

		// Act
		// Assert
		Assert.Equal(@"Uncommitted changes found[^\r\n]*:[ \t]*\z", config.ExitRefusalPattern);
		Assert.Equal("no", config.ExitRefusalCommand);
	}

	/// <summary>
	/// Verifies the question that leaving the configuration mode asks: the words Uncommitted changes found, anything on the same line up to a colon, and at most spaces or tabs after the colon, at the very end of the text, in
	/// that case.
	/// </summary>
	/// <param name="text">The text the device prints.</param>
	/// <param name="expected">Whether the pattern matches it.</param>
	[Theory]
	[InlineData(EXIT_QUESTION, true)]
	[InlineData(EXIT_QUESTION + " ", true)]
	[InlineData(EXIT_QUESTION + "\t", true)]
	[InlineData(EXIT_QUESTION + " \t ", true)]
	[InlineData("end\r\n" + EXIT_QUESTION, true)]
	[InlineData("Uncommitted changes found:", true)]
	[InlineData("Uncommitted changes found: commit them: ", true)]
	[InlineData(EXIT_QUESTION + "\r\n", false)]
	[InlineData(EXIT_QUESTION + "\n", false)]
	[InlineData(EXIT_QUESTION + "x", false)]
	[InlineData(EXIT_QUESTION + " yes", false)]
	[InlineData(EXIT_QUESTION + "\r\nRP/0/RP0/CPU0:router(config)#", false)]
	[InlineData(EXIT_QUESTION + "\r\nmore text", false)]
	[InlineData("Uncommitted changes found, commit them before exiting(yes/no/cancel)? [cancel]", false)]
	[InlineData("Uncommitted changes found\r\n[cancel]:", false)]
	[InlineData("Uncommitted changes found\n[cancel]:", false)]
	[InlineData("uncommitted changes found, commit them before exiting(yes/no/cancel)? [cancel]:", false)]
	[InlineData("Uncommitted changes, commit them before exiting(yes/no/cancel)? [cancel]:", false)]
	public void ExitQuestionPattern_WithTextAroundTheQuestion_MatchesTheQuestionAtTheVeryEndOfTheText(string text, bool expected)
	{
		// Arrange
		// Act
		bool matched = Regex.IsMatch(text, CiscoXrPlatform.EXIT_QUESTION_PATTERN, RegexOptions.None, _timeout);

		// Assert
		Assert.Equal(expected, matched);
	}

	/// <summary>
	/// Verifies the end of the configuration prompt of IOS XR: a mode that opens with conf or admin-conf and holds no parenthesis or line end, a hash, then spaces or tabs, at the very end of the text; the exec prompt of the
	/// administration plane and a prompt with other text after it are not the configuration mode.
	/// </summary>
	/// <param name="text">The text the device prints.</param>
	/// <param name="expected">Whether the pattern matches it.</param>
	[Theory]
	[InlineData("RP/0/RP0/CPU0:router(config)#", true)]
	[InlineData("RP/0/RP0/CPU0:router(config)# ", true)]
	[InlineData("RP/0/RP0/CPU0:router(config)#\t", true)]
	[InlineData("RP/0/RP0/CPU0:router(config-if)# \t", true)]
	[InlineData("RP/0/RP0/CPU0:router(admin-config)#\t ", true)]
	[InlineData("RP/0/RP0/CPU0:router(config)#x", false)]
	[InlineData("RP/0/RP0/CPU0:router(config)# x", false)]
	[InlineData("RP/0/RP0/CPU0:router(config)#\n", false)]
	[InlineData("RP/0/RP0/CPU0:router(config)#\r\n", false)]
	[InlineData("RP/0/RP0/CPU0:router(config(x))#", false)]
	[InlineData("RP/0/RP0/CPU0:router(config\n)#", false)]
	[InlineData("RP/0/RP0/CPU0:router(admin)#", false)]
	[InlineData("RP/0/RP0/CPU0:router(Config)#", false)]
	[InlineData("RP/0/RP0/CPU0:router#", false)]
	public void ConfigPromptPattern_WithBlanksAndOtherText_MatchesAConfigurationModeAtTheEnd(string text, bool expected)
	{
		// Arrange
		// Act
		bool matched = Regex.IsMatch(text, CiscoXrPlatform.CONFIG_PROMPT_PATTERN, RegexOptions.None, _timeout);

		// Assert
		Assert.Equal(expected, matched);
	}
}
