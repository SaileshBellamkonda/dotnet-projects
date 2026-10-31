// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Tests of the exact shape of the two questions of the <c>login</c> dialogue of the <c>cisco_asa</c> driver, as the patterns of the platform judge them: the word at the start of a line, the colon, blanks and tabs after it, and nothing else up to the end
/// of the text.
/// </summary>
/// <remarks>
/// <para>
/// Every row is a text the firewall printed and whether the pattern takes its last line for the question. The patterns are evaluated the way the driver reads them, with <see cref="RegexOptions.Multiline"/>, so the word may start any line but the question must be what the
/// text ends with. A row that accepts holds the exact shape; a row that refuses differs from an accepted one by one character. The two patterns have the same shape, and the tests of the driver that run the dialogue are in <see cref="CiscoAsaLoginQuestionShapeTests"/>.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoAsaQuestionPatternTests
{
	/// <summary>
	/// Verifies which texts the question for the user name is: the word and a colon at the start of the last line, with blanks and tabs after the colon at most, and no text before the word on its line, after the colon, or after the end of the line.
	/// </summary>
	/// <param name="text">The text the firewall printed.</param>
	/// <param name="expected">Whether the text ends with the question.</param>
	[Theory]
	[InlineData("Username:", true)]
	[InlineData("Username: ", true)]
	[InlineData("Username:   ", true)]
	[InlineData("Username:\t", true)]
	[InlineData("Username: \t ", true)]
	[InlineData("login\r\nUsername: ", true)]
	[InlineData("login\nUsername:", true)]
	[InlineData("Username: x\r\nUsername: ", true)]
	[InlineData("Enter Username: ", false)]
	[InlineData("Enter Username:", false)]
	[InlineData(" Username:", false)]
	[InlineData("\tUsername: ", false)]
	[InlineData("Username: x", false)]
	[InlineData("Username: \r\nx", false)]
	[InlineData("Username:\r\n", false)]
	[InlineData("Username:\n", false)]
	[InlineData("Username:\r", false)]
	[InlineData("username:", false)]
	[InlineData("USERNAME:", false)]
	[InlineData("Username", false)]
	[InlineData("Username :", false)]
	[InlineData("Username;", false)]
	[InlineData("Password:", false)]
	[InlineData("", false)]
	public void UserNameQuestion_MatchesTheQuestionAtTheEndOfTheText(string text, bool expected)
	{
		// Arrange
		string pattern = CiscoAsaPlatform.USER_NAME_QUESTION_PATTERN;

		// Act
		bool matches = Regex.IsMatch(text, pattern, RegexOptions.Multiline, TimeSpan.FromSeconds(2));

		// Assert
		Assert.Equal(expected, matches);
	}

	/// <summary>
	/// Verifies which texts the question for the password is: the word and a colon at the start of the last line, with blanks and tabs after the colon at most, and no text before the word on its line, after the colon, or after the end of the line.
	/// </summary>
	/// <param name="text">The text the firewall printed.</param>
	/// <param name="expected">Whether the text ends with the question.</param>
	[Theory]
	[InlineData("Password:", true)]
	[InlineData("Password: ", true)]
	[InlineData("Password:   ", true)]
	[InlineData("Password:\t", true)]
	[InlineData("Password: \t ", true)]
	[InlineData("netops\r\nPassword: ", true)]
	[InlineData("netops\nPassword:", true)]
	[InlineData("Password: x\r\nPassword: ", true)]
	[InlineData("Enter Password: ", false)]
	[InlineData("Enter Password:", false)]
	[InlineData(" Password:", false)]
	[InlineData("\tPassword: ", false)]
	[InlineData("Password: x", false)]
	[InlineData("Password: \r\nx", false)]
	[InlineData("Password:\r\n", false)]
	[InlineData("Password:\n", false)]
	[InlineData("Password:\r", false)]
	[InlineData("password:", false)]
	[InlineData("PASSWORD:", false)]
	[InlineData("Password", false)]
	[InlineData("Password :", false)]
	[InlineData("Password;", false)]
	[InlineData("Username:", false)]
	[InlineData("", false)]
	public void PasswordQuestion_MatchesTheQuestionAtTheEndOfTheText(string text, bool expected)
	{
		// Arrange
		string pattern = CiscoAsaPlatform.PASSWORD_QUESTION_PATTERN;

		// Act
		bool matches = Regex.IsMatch(text, pattern, RegexOptions.Multiline, TimeSpan.FromSeconds(2));

		// Assert
		Assert.Equal(expected, matches);
	}
}
