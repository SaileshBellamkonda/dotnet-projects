// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Huawei;

public sealed partial class HuaweiDataTests
{
	/// <summary>
	/// Verifies, for each text of the table, which texts the prompt pattern of the platforms takes for a prompt: the user view in angle brackets and every other view in square brackets, with the name of the view after the device name, the marks of two-stage configuration
	/// and the hot-standby prefix, only at the start of a line and with nothing but blanks after the closing character, so a line of output that merely ends in a bracket, a chunk that stops before the closing character and a name with a character outside the set are no prompt.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="isPrompt">Whether the text ends in a prompt.</param>
	[Theory]
	[InlineData("<HUAWEI>", true)]
	[InlineData("[HUAWEI]", true)]
	[InlineData("[~HUAWEI]", true)]
	[InlineData("[*HUAWEI]", true)]
	[InlineData("<~HUAWEI>", true)]
	[InlineData("[HUAWEI-GigabitEthernet0/0/1]", true)]
	[InlineData("[~HUAWEI-Vlanif10]  ", true)]
	[InlineData("HRP_M<HUAWEI>", true)]
	[InlineData("HRP_S[HUAWEI-GigabitEthernet0/0/1]", true)]
	[InlineData("<core-sw_01.lab 2>", true)]
	[InlineData("display version\r\n<HUAWEI>", true)]
	[InlineData("<HUAWEI", false)]
	[InlineData("HUAWEI>", false)]
	[InlineData("<>", false)]
	[InlineData("[]", false)]
	[InlineData("<HUA#WEI>", false)]
	[InlineData("HRP_X<HUAWEI>", false)]
	[InlineData("Total [3]", false)]
	[InlineData("Error: bad [3]", false)]
	[InlineData("<HUAWEI>\r\n", false)]
	[InlineData("<HUAWEI>\n", false)]
	[InlineData("<HUAWEI>\nfoo", false)]
	[InlineData("<HUAWEI> display", false)]
	public void Prompt_PatternOfTheDescription_TakesOnlyAWholePromptAtTheEndOfTheTextForAPrompt(string text, bool isPrompt)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		PlatformDescriptor platform = PlatformOf(VRP);

		// Act
		bool matched = Regex.IsMatch(text, platform.Prompt.Pattern!, platform.Prompt.PatternOptions);

		// Assert
		Assert.Equal(isPrompt, matched);
	}

	/// <summary>
	/// Verifies, for each text of the table, which prompts the mode rule of the platforms takes for the configuration mode: a prompt in square brackets, whatever the view, with the marks and the hot-standby prefix, and never the user view in angle brackets or a text that
	/// continues after the closing bracket.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="isConfig">Whether the text is a prompt of the configuration mode.</param>
	[Theory]
	[InlineData("[HUAWEI]", true)]
	[InlineData("[~HUAWEI]", true)]
	[InlineData("[*HUAWEI-GigabitEthernet0/0/1]", true)]
	[InlineData("HRP_M[HUAWEI]", true)]
	[InlineData("HRP_S[HUAWEI-aaa] ", true)]
	[InlineData("<HUAWEI>", false)]
	[InlineData("HRP_M<HUAWEI>", false)]
	[InlineData("[HUAWEI] x", false)]
	[InlineData("x [HUAWEI]", false)]
	public void ConfigMode_RuleOfTheDescription_TakesAPromptInSquareBracketsForTheConfigurationMode(string text, bool isConfig)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		ModeRule mode = Assert.Single(PlatformOf(VRP).Prompt.Modes);

		// Act
		bool matched = Regex.IsMatch(text, mode.Pattern, mode.Options);

		// Assert
		Assert.Equal(isConfig, matched);
	}

	/// <summary>
	/// Verifies, for each text of the table, which replies the rejection pattern of the platforms takes for a rejected line: a line that starts after any blanks with <c>Error:</c> in capitals as written, anywhere in a reply of several lines, and never a notice, a warning or
	/// an <c>Error:</c> that comes after other text, or the word in lower case.
	/// </summary>
	/// <param name="reply">The reply of the device.</param>
	/// <param name="rejected">Whether the reply holds a rejection.</param>
	[Theory]
	[InlineData("Error: Unrecognized command found at '^' position.", true)]
	[InlineData("  Error: Wrong parameter found at '^' position.", true)]
	[InlineData("\tError:", true)]
	[InlineData("Info: done\r\nError: Too many parameters found at '^' position.", true)]
	[InlineData("Info: Error: the first line is a notice", false)]
	[InlineData("Warning: Error: x", false)]
	[InlineData("error: lower case", false)]
	[InlineData("ERROR: capitals", false)]
	[InlineData("An Error: in the middle", false)]
	[InlineData("Info: Done.", false)]
	public void Rejection_PatternOfTheDescription_TakesALineThatStartsWithErrorForARejection(string reply, bool rejected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(reply);
		ErrorPattern pattern = PlatformOf(VRP).ErrorPatterns[0];

		// Act
		bool matched = Regex.IsMatch(reply, pattern.Pattern, pattern.Options);

		// Assert
		Assert.Equal(rejected, matched);
	}

	/// <summary>
	/// Verifies that the escape sequences are removed and nothing is taken out before them.
	/// </summary>
	[Fact]
	public void Terminal_OfTheDescription_RemovesEscapeSequencesAndNothingElse()
	{
		// Arrange
		TerminalSpec terminal = PlatformOf(VRP).Terminal;

		// Assert
		Assert.True(terminal.RemovesEscapeSequences);
		Assert.Null(terminal.PreStripPattern);
	}

	/// <summary>
	/// Verifies, for each text of the table, which texts the save question of the platforms is taken for: a text whose last line ends in a yes/no choice, <c>[Y/N]</c> or <c>(y/n)</c>, with at most a default answer and a
	/// colon behind it, and never a question without the choice or a choice that something else follows.
	/// </summary>
	/// <param name="text">The text the device printed.</param>
	/// <param name="isQuestion">Whether the text ends in the question of a save.</param>
	[Theory]
	[InlineData("The current configuration will be written to the device. Continue? [Y/N]:", true)]
	[InlineData("Are you sure to continue?[Y/N]", true)]
	[InlineData("continue? [y/n]", true)]
	[InlineData("Overwrite the file? (y/n)[n]:", true)]
	[InlineData("CONTINUE? [Y/N]:", true)]
	[InlineData("Continue [Y/N]:", true)]
	[InlineData("(Y/N) ", true)]
	[InlineData("Continue?", false)]
	[InlineData("Are you sure to continue?", false)]
	[InlineData("Continue? [Y/N]: later", false)]
	[InlineData("Choose [y/n] and continue? ", false)]
	[InlineData("Continue? [y/x]:", false)]
	[InlineData("Continue? [Y/N]:\r\n", false)]
	[InlineData("Continue? [Y/N]:\r\n<HUAWEI>", false)]
	[InlineData("Saving the configuration", false)]
	public void SaveQuestion_PatternOfTheDescription_TakesAYesNoChoiceAtTheEndOfTheText(string text, bool isQuestion)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		SaveSpec save = Assert.IsAssignableFrom<SaveSpec>(PlatformOf(VRP).Save);

		// Act
		bool matched = Regex.IsMatch(text, save.ConfirmPattern!, save.ConfirmPatternOptions);

		// Assert
		Assert.Equal(isQuestion, matched);
	}

	/// <summary>
	/// Verifies, for each text of the table, what the patterns of the dialog login of the platform of VRP take for the user-name question and the password question: the words with a colon at the end of the text, without regard to letter case, and never a text that goes on
	/// after it or lacks the ending.
	/// </summary>
	/// <param name="text">The text the device printed.</param>
	/// <param name="userName">Whether the text is the user-name question.</param>
	/// <param name="password">Whether the text is the password question.</param>
	[Theory]
	[InlineData("Username:", true, false)]
	[InlineData("USERNAME: ", true, false)]
	[InlineData("User name:", true, false)]
	[InlineData("login:", true, false)]
	[InlineData("Password:", false, true)]
	[InlineData("password: \t", false, true)]
	[InlineData("Username", false, false)]
	[InlineData("Username:\r\n", false, false)]
	[InlineData("Password", false, false)]
	public void DialogLogin_PatternsOfTheDescription_TakeTheTwoQuestionsAtTheEndOfTheText(string text, bool userName, bool password)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		DialogLoginSpec dialog = Assert.IsAssignableFrom<DialogLoginSpec>(PlatformOf(VRP).DialogLogin);

		// Act
		bool userNameMatched = Regex.IsMatch(text, dialog.UserNamePattern, RegexOptions.IgnoreCase);
		bool passwordMatched = Regex.IsMatch(text, dialog.PasswordPattern, RegexOptions.IgnoreCase);

		// Assert
		Assert.Equal(userName, userNameMatched);
		Assert.Equal(password, passwordMatched);
	}
}
