// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Tests of the bounds of the text patterns that the Cisco-style platforms share: what may stand after a prompt, what may stand between the percent sign and the words of a reply, the word boundary of the save error,
/// and the whitespace that the two patterns of the port-state profiles accept.
/// </summary>
/// <remarks>
/// Every row is a text the device prints and whether the pattern matches it; the expectation is what the pattern does today, so a row that looks like a match to a reader but is refused is a deliberate record of a bound. The
/// expressions are evaluated as the descriptions declare them: the patterns of the prompts and of the save error without options (the save error with the multiline option), the patterns of the port-state profiles by the
/// linear-time engine.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoPlatformPatternTests
{
	private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(2);

	/// <summary>
	/// Verifies the end of the privileged prompt: a hash, then blanks or tabs, at the very end of the text, and nothing else, so a line end, another character or a non-breaking space after the hash is not a prompt.
	/// </summary>
	/// <param name="text">The text the device prints.</param>
	/// <param name="expected">Whether the pattern matches it.</param>
	[Theory]
	[InlineData("router#", true)]
	[InlineData("router# ", true)]
	[InlineData("router#\t", true)]
	[InlineData("router# \t ", true)]
	[InlineData("router#  \t\t", true)]
	[InlineData("router(s1)#\t", true)]
	[InlineData("router#x", false)]
	[InlineData("router# x", false)]
	[InlineData("router#\n", false)]
	[InlineData("router#\r\n", false)]
	[InlineData("router#\r", false)]
	[InlineData("router# \n", false)]
	[InlineData("router# ", false)]
	[InlineData("router", false)]
	[InlineData("router>", false)]
	public void EnablePromptPattern_WithBlanksAndOtherText_MatchesOnlyAHashFollowedByBlanksAtTheEnd(string text, bool expected)
	{
		// Arrange
		// Act
		bool matched = Regex.IsMatch(text, CiscoPlatform.ENABLE_PROMPT_PATTERN, RegexOptions.None, _timeout);

		// Assert
		Assert.Equal(expected, matched);
	}

	/// <summary>
	/// Verifies the end of the user prompt: an angle bracket, then blanks or tabs, at the very end of the text, and nothing else.
	/// </summary>
	/// <param name="text">The text the device prints.</param>
	/// <param name="expected">Whether the pattern matches it.</param>
	[Theory]
	[InlineData("router>", true)]
	[InlineData("router> ", true)]
	[InlineData("router>\t", true)]
	[InlineData("router> \t ", true)]
	[InlineData("router>  \t\t", true)]
	[InlineData("router>x", false)]
	[InlineData("router> x", false)]
	[InlineData("router>\n", false)]
	[InlineData("router>\r\n", false)]
	[InlineData("router>\r", false)]
	[InlineData("router> \n", false)]
	[InlineData("router> ", false)]
	[InlineData("router", false)]
	[InlineData("router#", false)]
	public void UserPromptPattern_WithBlanksAndOtherText_MatchesOnlyAnAngleBracketFollowedByBlanksAtTheEnd(string text, bool expected)
	{
		// Arrange
		// Act
		bool matched = Regex.IsMatch(text, CiscoPlatform.USER_PROMPT_PATTERN, RegexOptions.None, _timeout);

		// Assert
		Assert.Equal(expected, matched);
	}

	/// <summary>
	/// Verifies the end of the configuration prompt: the mode in parentheses that opens with the letters conf and holds no parenthesis or line end, a hash, then blanks or tabs, at the very end of the text, in lower case.
	/// </summary>
	/// <param name="text">The text the device prints.</param>
	/// <param name="expected">Whether the pattern matches it.</param>
	[Theory]
	[InlineData("router(config)#", true)]
	[InlineData("router(config)# ", true)]
	[InlineData("router(config)#\t", true)]
	[InlineData("router(config-if)# \t", true)]
	[InlineData("router(config-router-af)#\t ", true)]
	[InlineData("router(config)#x", false)]
	[InlineData("router(config)# x", false)]
	[InlineData("router(config)#\n", false)]
	[InlineData("router(config)#\r\n", false)]
	[InlineData("router(config)#\r", false)]
	[InlineData("router(s1)#", false)]
	[InlineData("router(config(x))#", false)]
	[InlineData("router(config\n)#", false)]
	[InlineData("router(Config)#", false)]
	[InlineData("router#", false)]
	public void ConfigPromptPattern_WithBlanksAndOtherText_MatchesOnlyAModeThatOpensWithConfAtTheEnd(string text, bool expected)
	{
		// Arrange
		// Act
		bool matched = Regex.IsMatch(text, CiscoPlatform.CONFIG_PROMPT_PATTERN, RegexOptions.None, _timeout);

		// Assert
		Assert.Equal(expected, matched);
	}

	/// <summary>
	/// Verifies, through the three mode rules of the shared prompt in their order, that a prompt that ends in a tab is the mode of its rule and that a prompt with another character or a line end after it is no mode at all: the
	/// first rule that matches decides, and the configuration prompt wins over the privileged one, which also ends in a hash.
	/// </summary>
	/// <param name="prompt">The prompt text.</param>
	/// <param name="expected">The mode of the first rule that matches, or <see langword="null"/> when no rule does.</param>
	[Theory]
	[InlineData("router>\t", PlatformMode.User)]
	[InlineData("router#\t", PlatformMode.Enable)]
	[InlineData("router# \t ", PlatformMode.Enable)]
	[InlineData("router(config)#\t", PlatformMode.Config)]
	[InlineData("router(config-if)# \t", PlatformMode.Config)]
	[InlineData("router>x", null)]
	[InlineData("router#x", null)]
	[InlineData("router>\n", null)]
	[InlineData("router#\n", null)]
	[InlineData("router(config)#\n", null)]
	[InlineData("router(config)#x", null)]
	public void Prompt_WithATabOrOtherTextAfterThePrompt_IsTheModeOfTheFirstRuleThatMatches(string prompt, PlatformMode? expected)
	{
		// Arrange
		IReadOnlyList<ModeRule> rules = CiscoPlatform.Prompt.Modes;

		// Act
		PlatformMode? mode = rules
			.Where(rule => Regex.IsMatch(prompt, rule.Pattern, rule.Options, _timeout))
			.Select(static rule => (PlatformMode?)rule.Mode)
			.FirstOrDefault();

		// Assert
		Assert.Equal(expected, mode);
	}

	/// <summary>
	/// Verifies the expression of the pattern that names a save the device could not write, its scope, its option and its origin, as fixed text.
	/// </summary>
	[Fact]
	public void SaveError_HasTheExpressionOfTheErrorWordAtTheStartOfALine()
	{
		// Arrange
		ErrorPattern pattern = CiscoPlatform.SaveError;

		// Act
		// Assert
		Assert.Equal(@"^[ \t]*% *Error\b", pattern.Pattern);
		Assert.Equal(RegexOptions.Multiline, pattern.Options);
		Assert.Equal(ErrorScope.Save, pattern.Scope);
		Assert.Equal(PatternOrigin.Transcript, pattern.Origin);
	}

	/// <summary>
	/// Verifies that the save error is the word Error as a word of its own after a percent sign and any number of spaces at the start of a line, in that case, and that a word that only starts with it, a tab or a line end
	/// after the percent sign, other text in front of the percent sign, and another percent-sign reply are not the save error.
	/// </summary>
	/// <param name="text">The text the device prints.</param>
	/// <param name="expected">Whether the pattern matches it.</param>
	[Theory]
	[InlineData("%Error opening nvram:/startup-config (Permission denied)", true)]
	[InlineData("% Error opening nvram:/startup-config", true)]
	[InlineData("%   Error opening", true)]
	[InlineData("  % Error: not saved", true)]
	[InlineData("\t%Error", true)]
	[InlineData("%Error", true)]
	[InlineData("%Error.", true)]
	[InlineData("output\n%Error opening nvram:/startup-config", true)]
	[InlineData("output\r\n% Error opening nvram:/startup-config", true)]
	[InlineData("%Errors opening nvram:/startup-config", false)]
	[InlineData("%Errored", false)]
	[InlineData("% Errorcode 5", false)]
	[InlineData("%Error_x", false)]
	[InlineData("%ErrorX", false)]
	[InlineData("% error opening nvram:/startup-config", false)]
	[InlineData("% ERROR opening nvram:/startup-config", false)]
	[InlineData("Error opening nvram:/startup-config", false)]
	[InlineData("text % Error opening", false)]
	[InlineData("%\tError opening", false)]
	[InlineData("%\nError opening", false)]
	[InlineData("output\r% Error opening", false)]
	[InlineData("% Unknown command", false)]
	[InlineData("% Invalid input detected at '^' marker.", false)]
	public void SaveError_WithTextAroundTheErrorWord_MatchesTheWordAsAWordOfItsOwnAtTheStartOfALine(string text, bool expected)
	{
		// Arrange
		ErrorPattern pattern = CiscoPlatform.SaveError;

		// Act
		bool matched = Regex.IsMatch(text, pattern.Pattern, pattern.Options, _timeout);

		// Assert
		Assert.Equal(expected, matched);
	}

	/// <summary>
	/// Verifies that the rejection of a line and the failure of a save are judged by patterns of their own: a rejection is not a failed save, a failed save is not a rejection, and a reply with both lines is both.
	/// </summary>
	/// <param name="text">The text the device prints.</param>
	/// <param name="rejected">Whether the rejection pattern matches it.</param>
	/// <param name="saveFailed">Whether the save error pattern matches it.</param>
	[Theory]
	[InlineData("% Invalid input detected at '^' marker.", true, false)]
	[InlineData("%Error opening nvram:/startup-config (Permission denied)", false, true)]
	[InlineData("% Unknown command", false, false)]
	[InlineData("% Authorization failed", false, false)]
	[InlineData("[OK]", false, false)]
	[InlineData("% Incomplete command.\r\n%Error opening nvram:/startup-config", true, true)]
	public void ErrorPatterns_WithARejectionOrASaveFailure_JudgeTheReplyEachByTheirOwnExpression(string text, bool rejected, bool saveFailed)
	{
		// Arrange
		ErrorPattern rejection = CiscoPlatform.Rejection;
		ErrorPattern saveError = CiscoPlatform.SaveError;

		// Act
		bool rejectionMatched = Regex.IsMatch(text, rejection.Pattern, rejection.Options, _timeout);
		bool saveErrorMatched = Regex.IsMatch(text, saveError.Pattern, saveError.Options, _timeout);

		// Assert
		Assert.Equal(rejected, rejectionMatched);
		Assert.Equal(saveFailed, saveErrorMatched);
	}

	/// <summary>
	/// Verifies the three error patterns of the shared description, in order, as fixed text: the rejection for a configuration line, the same expression for a save, and the save error for a save.
	/// </summary>
	[Fact]
	public void Common_ListsTheRejectionForLinesAndForTheSaveAndTheSaveError()
	{
		// Arrange
		const string REJECTION = @"^[ \t]*% *(?:Invalid input|Invalid command|Incomplete\b|Ambiguous command)";
		IReadOnlyList<ErrorPattern> patterns = CiscoPlatform.Common.ErrorPatterns;

		// Act
		// Assert
		Assert.Equal([ErrorScope.ConfigLine, ErrorScope.Save, ErrorScope.Save], patterns.Select(static pattern => pattern.Scope));
		Assert.Equal([REJECTION, REJECTION, @"^[ \t]*% *Error\b"], patterns.Select(static pattern => pattern.Pattern));
		Assert.All(patterns, static pattern => Assert.Equal(RegexOptions.Multiline, pattern.Options));
	}

	/// <summary>
	/// Verifies the pattern of the port-state profiles for a command that the device cannot resolve: a percent sign, any white space (a tab and a line end too, unlike the rejection of the family, which allows spaces only), and
	/// the word Ambiguous or Incomplete with the word command after one space, in that case, anywhere in the text.
	/// </summary>
	/// <param name="text">The text the device prints.</param>
	/// <param name="expected">Whether the pattern matches it.</param>
	[Theory]
	[InlineData("% Ambiguous command: \"sh\"", true)]
	[InlineData("% Incomplete command.", true)]
	[InlineData("%Ambiguous command", true)]
	[InlineData("%   Incomplete command", true)]
	[InlineData("%\tAmbiguous command", true)]
	[InlineData("%\nIncomplete command", true)]
	[InlineData("%\r\nAmbiguous command", true)]
	[InlineData("output\r\n% Incomplete command.\r\n", true)]
	[InlineData("% Ambiguous", false)]
	[InlineData("% ambiguous command", false)]
	[InlineData("% INCOMPLETE COMMAND", false)]
	[InlineData("Ambiguous command", false)]
	[InlineData("% Invalid command", false)]
	[InlineData("% Incompletecommand", false)]
	[InlineData("% Incomplete  command", false)]
	public void AmbiguousCommandPattern_WithWhiteSpaceAfterThePercentSign_MatchesAnyWhiteSpace(string text, bool expected)
	{
		// Arrange
		// Act
		bool matched = Regex.IsMatch(text, CiscoPortStatePatterns.AMBIGUOUS_COMMAND, RegexOptions.NonBacktracking | RegexOptions.CultureInvariant, _timeout);

		// Assert
		Assert.Equal(expected, matched);
	}

	/// <summary>
	/// Verifies the pattern of the port-state profiles for the rejection of a command by the CLI: a percent sign, any white space (a tab and a line end too), and the words Invalid input detected, in that case, anywhere in
	/// the text.
	/// </summary>
	/// <param name="text">The text the device prints.</param>
	/// <param name="expected">Whether the pattern matches it.</param>
	[Theory]
	[InlineData("% Invalid input detected at '^' marker.", true)]
	[InlineData("%Invalid input detected", true)]
	[InlineData("%   Invalid input detected", true)]
	[InlineData("%\tInvalid input detected", true)]
	[InlineData("%\nInvalid input detected", true)]
	[InlineData("%\r\nInvalid input detected", true)]
	[InlineData("output\r\n% Invalid input detected at '^' marker.\r\n", true)]
	[InlineData("router# show x % Invalid input detected", true)]
	[InlineData("% Invalid input", false)]
	[InlineData("% invalid input detected", false)]
	[InlineData("% INVALID INPUT DETECTED", false)]
	[InlineData("Invalid input detected", false)]
	[InlineData("% Invalid  input detected", false)]
	[InlineData("% Invalid command", false)]
	public void InvalidInputPattern_WithWhiteSpaceAfterThePercentSign_MatchesAnyWhiteSpace(string text, bool expected)
	{
		// Arrange
		// Act
		bool matched = Regex.IsMatch(text, CiscoPortStatePatterns.INVALID_INPUT, RegexOptions.NonBacktracking | RegexOptions.CultureInvariant, _timeout);

		// Assert
		Assert.Equal(expected, matched);
	}
}
