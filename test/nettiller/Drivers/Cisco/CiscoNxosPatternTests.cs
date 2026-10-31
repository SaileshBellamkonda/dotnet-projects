// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Tests of the bounds of the text patterns of the NX-OS description: the question of the basic configuration dialog, and the prompts the platform takes from the shared description.
/// </summary>
/// <remarks>
/// Every row is a text the device prints and whether the pattern matches it; the expectation is what the pattern does today. The question is evaluated with the option of the question (without regard to case), the prompt
/// rules with the options of the rule.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoNxosPatternTests
{
	private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(2);

	/// <summary>
	/// Verifies the question of the basic configuration dialog: the sentence with the answer in round brackets and a colon, at most spaces or tabs after the colon, at the very end of the text, in any case; a line end, a
	/// character or an answer after the colon, a missing colon, a space in front of it, and the words of the dialog of IOS are not the question.
	/// </summary>
	/// <param name="text">The text the device prints.</param>
	/// <param name="expected">Whether the pattern matches it.</param>
	[Theory]
	[InlineData("Would you like to enter the basic configuration dialog (yes/no):", true)]
	[InlineData("Would you like to enter the basic configuration dialog (yes/no): ", true)]
	[InlineData("Would you like to enter the basic configuration dialog (yes/no):\t", true)]
	[InlineData("Would you like to enter the basic configuration dialog (yes/no): \t ", true)]
	[InlineData("\r\nWould you like to enter the basic configuration dialog (yes/no):", true)]
	[InlineData("---- Basic Configuration Dialog ----\r\nWould you like to enter the basic configuration dialog (yes/no): ", true)]
	[InlineData("WOULD YOU LIKE TO ENTER THE BASIC CONFIGURATION DIALOG (YES/NO):\t", true)]
	[InlineData("Would you like to enter the basic configuration dialog (yes/no):\r\n", false)]
	[InlineData("Would you like to enter the basic configuration dialog (yes/no):\n", false)]
	[InlineData("Would you like to enter the basic configuration dialog (yes/no): \r\n", false)]
	[InlineData("Would you like to enter the basic configuration dialog (yes/no):x", false)]
	[InlineData("Would you like to enter the basic configuration dialog (yes/no): no", false)]
	[InlineData("Would you like to enter the basic configuration dialog (yes/no):\r\nswitch#", false)]
	[InlineData("Would you like to enter the basic configuration dialog (yes/no)", false)]
	[InlineData("Would you like to enter the basic configuration dialog (yes/no) :", false)]
	[InlineData("Would you like to enter the basic configuration dialog [yes/no]:", false)]
	[InlineData("Would you like to enter the initial configuration dialog (yes/no):", false)]
	public void DialogQuestionPattern_WithBlanksAndOtherText_MatchesTheQuestionAtTheVeryEndOfTheText(string text, bool expected)
	{
		// Arrange
		StartupQuestion question = Assert.Single(CiscoNxosPlatform.Descriptor.Prompt.StartupQuestions);

		// Act
		bool matched = Regex.IsMatch(text, question.Pattern, question.Options, _timeout);

		// Assert
		Assert.Equal(expected, matched);
	}

	/// <summary>
	/// Verifies, through the mode rules of the NX-OS prompt in their order, that a prompt that ends in a tab is the mode of its rule and that a prompt with another character or a line end after it is no mode at all.
	/// </summary>
	/// <param name="prompt">The prompt text.</param>
	/// <param name="expected">The mode of the first rule that matches, or <see langword="null"/> when no rule does.</param>
	[Theory]
	[InlineData("switch>\t", PlatformMode.User)]
	[InlineData("switch#\t", PlatformMode.Enable)]
	[InlineData("switch# \t ", PlatformMode.Enable)]
	[InlineData("switch(config)#\t", PlatformMode.Config)]
	[InlineData("switch(config-if-range)# \t", PlatformMode.Config)]
	[InlineData("switch>x", null)]
	[InlineData("switch#x", null)]
	[InlineData("switch>\n", null)]
	[InlineData("switch#\n", null)]
	[InlineData("switch(config)#\n", null)]
	[InlineData("switch(config)#x", null)]
	public void Prompt_WithATabOrOtherTextAfterThePrompt_IsTheModeOfTheFirstRuleThatMatches(string prompt, PlatformMode? expected)
	{
		// Arrange
		IReadOnlyList<ModeRule> rules = CiscoNxosPlatform.Descriptor.Prompt.Modes;

		// Act
		PlatformMode? mode = rules
			.Where(rule => Regex.IsMatch(prompt, rule.Pattern, rule.Options, _timeout))
			.Select(static rule => (PlatformMode?)rule.Mode)
			.FirstOrDefault();

		// Assert
		Assert.Equal(expected, mode);
	}
}
