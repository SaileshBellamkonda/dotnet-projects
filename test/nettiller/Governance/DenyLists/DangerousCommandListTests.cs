// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Governance.DenyLists;

/// <summary>
/// Tests of <see cref="DangerousCommandList"/>: how a command is matched (plain text, word boundaries, white space, letter case, and what is not matched), what the check of the list reports and that it never shows a command, and the equality, the copy
/// of the commands and the copy made by a <see langword="with"/> expression.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DangerousCommandListTests
{
	private const string PATH = "Extensions[dangerous-commands]";

	private const string CANARY = "canary-4711";

	private static readonly DangerousCommandList _ios = new() { Commands = ["reload", "write erase", "delete /force", "request system zeroize"] };

	private static DangerousCommandList Same(DangerousCommandList list) => list;

	private static DangerousCommandList? Nothing() => null;

	private static List<PlatformViolation> Check(DangerousCommandList list)
	{
		List<PlatformViolation> violations = [];
		list.Validate(PATH, violations);
		return violations;
	}

	#region Matching

	/// <summary>
	/// Verifies that a command is denied when it is equal to a command of the list or begins with it followed by white space, whatever the letter case and the white space around and inside it.
	/// </summary>
	/// <param name="command">The command as it is typed.</param>
	[Theory]
	[InlineData("reload")]
	[InlineData("RELOAD")]
	[InlineData("Reload")]
	[InlineData("  reload")]
	[InlineData("reload  ")]
	[InlineData("\treload\t")]
	[InlineData("reload in 5")]
	[InlineData("reload\tin 5")]
	[InlineData("reload   in   5")]
	[InlineData("write erase")]
	[InlineData("WRITE ERASE")]
	[InlineData("write   erase")]
	[InlineData("write\terase")]
	[InlineData(" write erase ")]
	[InlineData("write erase now")]
	[InlineData("delete /force flash:image.bin")]
	[InlineData("delete  /FORCE flash:x")]
	[InlineData("request system zeroize")]
	[InlineData("request system zeroize media")]
	[InlineData("reload\n")]
	[InlineData("reload\r\n")]
	[InlineData("\nreload")]
	[InlineData("\r\nreload\r\n")]
	[InlineData("reload\u00A0in 5")]
	[InlineData("reload\u2003in 5")]
	[InlineData("reload\u00A0")]
	[InlineData("\u00A0reload")]
	[InlineData("\u2003reload\u2003")]
	[InlineData("write\u00A0erase")]
	[InlineData("write\u2003\u2003erase")]
	[InlineData("WRITE\u00A0ERASE now")]
	[InlineData("delete\u2003/force flash:x")]
	public void Denies_ACommandTheListHolds_ReturnsTrue(string command)
	{
		// Act
		bool denied = _ios.Denies(command);

		// Assert
		Assert.True(denied);
	}

	/// <summary>
	/// Verifies that a command is not denied when the text only looks like one of the list: a word that goes on, a command that has the word inside it or a word in front of it, an abbreviation, an alias, a command that stops short, and an empty one. A list judges text and is not an authorization system.
	/// </summary>
	/// <param name="command">The command as it is typed.</param>
	[Theory]
	[InlineData("reloading")]
	[InlineData("reload-cause")]
	[InlineData("reloads")]
	[InlineData("show reload")]
	[InlineData("show reload cause")]
	[InlineData("do reload")]
	[InlineData("sudo reload")]
	[InlineData("rel")]
	[InlineData("relo")]
	[InlineData("wr er")]
	[InlineData("write")]
	[InlineData("write eras")]
	[InlineData("write erased")]
	[InlineData("writeerase")]
	[InlineData("write  era")]
	[InlineData("erase")]
	[InlineData("delete flash:x /force")]
	[InlineData("del /force flash:x")]
	[InlineData("delete /forcefully")]
	[InlineData("request system zeroize-media")]
	[InlineData("request system")]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData("show clock")]
	public void Denies_ACommandThatOnlyLooksLikeOne_ReturnsFalse(string command)
	{
		// Act
		bool denied = _ios.Denies(command);

		// Assert
		Assert.False(denied);
	}

	/// <summary>
	/// Verifies that a text of several lines is denied when any of its lines is on the list, whichever way the lines are ended (a line feed, a carriage return and a line feed, or a lone carriage return) and wherever the line stands, and that it is allowed
	/// when none is: a device takes each line as a command of its own, so the text is judged as the commands it holds, and the words of a command of the list are not matched across a line break (<c>write</c> and <c>erase</c> on two lines are two commands).
	/// </summary>
	/// <param name="text">The text of several lines.</param>
	/// <param name="denied">Whether the list denies it.</param>
	[Theory]
	[InlineData("show clock\nreload", true)]
	[InlineData("show clock\r\nreload", true)]
	[InlineData("show clock\rreload", true)]
	[InlineData("show clock\r\n\r\nwrite erase now", true)]
	[InlineData("show clock\nshow version\n  WRITE   ERASE", true)]
	[InlineData("show clock\nshow version\nreload\n", true)]
	[InlineData("show clock\n\u00A0reload in 5", true)]
	[InlineData("reload\nshow clock", true)]
	[InlineData("show clock\nshow version", false)]
	[InlineData("show clock\r\nshow reload\r\n", false)]
	[InlineData("show clock\nreloading", false)]
	[InlineData("show clock\r\n\r\n", false)]
	[InlineData("\n\n", false)]
	[InlineData("write\nerase", false)]
	[InlineData("write\r\nerase now", false)]
	[InlineData("show clock\nwrite\rerase", false)]
	public void Denies_ATextOfSeveralLines_IsDeniedWhenAnyLineIsOnTheList(string text, bool denied)
	{
		// Act
		bool actual = _ios.Denies(text);

		// Assert
		Assert.Equal(denied, actual);
	}

	/// <summary>
	/// Verifies that a command of the list that is written with other white space than a space (a no-break space, an em space, a tab) is the command written with single spaces: the white space of a command is what <see cref="char.IsWhiteSpace(char)"/> says it is, in the list and in the text that is judged.
	/// </summary>
	[Fact]
	public void Denies_ACommandOfTheListWrittenWithUnicodeWhiteSpace_IsTheSameCommandAsOneWithSpaces()
	{
		// Arrange
		DangerousCommandList list = new() { Commands = ["write\u00A0erase", "\u2003delete\t/force\u2003"] };

		// Act
		bool[] denied = [list.Denies("write erase"), list.Denies("write\u2003erase now"), list.Denies("delete /force flash:x"), list.Denies("delete\u00A0/force"), list.Denies("write erased")];

		// Assert
		Assert.Equal([true, true, true, true, false], denied);
	}

	/// <summary>
	/// Verifies that a command that is empty or white space in the list matches nothing, so a list that holds one does not deny every command, and that the other commands of the list still do their work.
	/// </summary>
	[Fact]
	public void Denies_WithABlankCommandInTheList_MatchesNothingForIt()
	{
		// Arrange
		DangerousCommandList list = new() { Commands = ["", "   ", "reload"] };

		// Act
		bool[] denied = [list.Denies("show clock"), list.Denies(""), list.Denies("  "), list.Denies("reload")];

		// Assert
		Assert.Equal([false, false, false, true], denied);
	}

	/// <summary>
	/// Verifies that a command of the list is plain text and not a regular expression: its metacharacters stand for themselves.
	/// </summary>
	[Fact]
	public void Denies_ACommandOfTheList_IsTextAndNotARegularExpression()
	{
		// Arrange
		DangerousCommandList list = new() { Commands = ["re.*", "^reload", "clear bgp *"] };

		// Act
		bool[] denied = [list.Denies("reload"), list.Denies("re.* x"), list.Denies("^reload"), list.Denies("clear bgp *"), list.Denies("clear bgp all")];

		// Assert
		Assert.Equal([false, true, true, true, false], denied);
	}

	/// <summary>
	/// Verifies that a command of the list that has white space in it is matched however the command spells the white space, and that a pattern that is written with extra white space is the same pattern.
	/// </summary>
	[Fact]
	public void Denies_ACommandOfTheListWrittenWithExtraWhiteSpace_IsTheSameCommand()
	{
		// Arrange
		DangerousCommandList list = new() { Commands = ["  write    erase  "] };

		// Act
		bool[] denied = [list.Denies("write erase"), list.Denies("write\t\terase"), list.Denies("write erased"), list.Denies("writeerase")];

		// Assert
		Assert.Equal([true, true, false, false], denied);
	}

	/// <summary>
	/// Verifies that the question about a command that is missing is refused.
	/// </summary>
	[Fact]
	public void Denies_WithoutACommand_Throws()
	{
		// Act
		ArgumentNullException failure = Assert.Throws<ArgumentNullException>(() => _ios.Denies(null!));

		// Assert
		Assert.Equal("command", failure.ParamName);
	}

	#endregion

	#region The check of the list

	/// <summary>
	/// Verifies that the key of the list is the fixed key, and that a list of valid commands reports nothing, at the edges of the limits as well: a command of 1024 characters and a list of 1024 commands.
	/// </summary>
	[Fact]
	public void Validate_AValidList_ReportsNothing()
	{
		// Arrange
		DangerousCommandList edge = new() { Commands = [.. Enumerable.Range(0, 1024).Select(static index => index == 0 ? new string('a', 1024) : $"command {index}")] };

		// Act
		List<PlatformViolation> ordinary = Check(_ios);
		List<PlatformViolation> edges = Check(edge);

		// Assert
		Assert.Equal("dangerous-commands", _ios.Key);
		Assert.Equal("dangerous-commands", DangerousCommandList.KEY);
		Assert.Empty(ordinary);
		Assert.Empty(edges);
	}

	/// <summary>
	/// Verifies that a list that holds no command is reported at the commands of the list, with a fixed text.
	/// </summary>
	[Fact]
	public void Validate_AnEmptyList_IsReportedAtTheCommands()
	{
		// Act
		List<PlatformViolation> violations = Check(new DangerousCommandList { Commands = [] });

		// Assert
		Assert.Equal([new PlatformViolation("Extensions[dangerous-commands].Commands", "A list of dangerous commands holds at least one command.")], violations);
	}

	/// <summary>
	/// Verifies that a list of more than 1024 commands is reported once, at the commands of the list.
	/// </summary>
	[Fact]
	public void Validate_AListOfMoreThan1024Commands_IsReported()
	{
		// Act
		List<PlatformViolation> violations = Check(new DangerousCommandList { Commands = [.. Enumerable.Range(0, 1025).Select(static index => $"command {index}")] });

		// Assert
		Assert.Equal([new PlatformViolation("Extensions[dangerous-commands].Commands", "A list of dangerous commands holds at most 1024 commands.")], violations);
	}

	/// <summary>
	/// Verifies that a command that is empty, white space or missing is reported at its position, with a fixed text, and that the other commands of the list are not.
	/// </summary>
	[Fact]
	public void Validate_ABlankOrMissingCommand_IsReportedAtItsPosition()
	{
		// Arrange
		DangerousCommandList list = new() { Commands = ["reload", "", "  ", null!, "format"] };

		// Act
		List<PlatformViolation> violations = Check(list);

		// Assert
		Assert.Equal(
			[
				new PlatformViolation("Extensions[dangerous-commands].Commands[1]", "A dangerous command is not empty and not white space."),
				new PlatformViolation("Extensions[dangerous-commands].Commands[2]", "A dangerous command is not empty and not white space."),
				new PlatformViolation("Extensions[dangerous-commands].Commands[3]", "A dangerous command is not empty and not white space."),
			],
			violations);
	}

	/// <summary>
	/// Verifies that a command of more than 1024 characters is reported at its position and a command of 1024 is not, and that the text never shows the command.
	/// </summary>
	[Fact]
	public void Validate_ACommandOfMoreThan1024Characters_IsReportedWithoutShowingIt()
	{
		// Arrange
		DangerousCommandList list = new() { Commands = [new string('a', 1024), CANARY + new string('b', 1020)] };

		// Act
		List<PlatformViolation> violations = Check(list);

		// Assert
		PlatformViolation violation = Assert.Single(violations);
		Assert.Equal(new PlatformViolation("Extensions[dangerous-commands].Commands[1]", "A dangerous command has at most 1024 characters."), violation);
		Assert.DoesNotContain(CANARY, violation.Path + violation.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a command that is not one line of printable text (a line break, a tab, a control character) is reported at its position and never shown.
	/// </summary>
	/// <param name="command">The command, with the canary in it.</param>
	[Theory]
	[InlineData("canary-4711\nreload")]
	[InlineData("canary-4711\rreload")]
	[InlineData("canary-4711\treload")]
	[InlineData("canary-4711\0reload")]
	[InlineData("canary-4711\u001breload")]
	public void Validate_ACommandThatIsNotOneLineOfPrintableText_IsReportedWithoutShowingIt(string command)
	{
		// Arrange
		DangerousCommandList list = new() { Commands = ["reload", command] };

		// Act
		List<PlatformViolation> violations = Check(list);

		// Assert
		PlatformViolation violation = Assert.Single(violations);
		Assert.Equal(new PlatformViolation("Extensions[dangerous-commands].Commands[1]", "A dangerous command is one line of printable text."), violation);
		Assert.DoesNotContain(CANARY, violation.Path + violation.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that every problem of a list is reported at once, one for each command in the order of the list: a blank command, a command that is too long and a command with a line break.
	/// </summary>
	[Fact]
	public void Validate_AListWithSeveralFaults_ReportsEveryOneInTheOrderOfTheList()
	{
		// Arrange
		DangerousCommandList list = new() { Commands = ["", new string('a', 1025), "a\nb", "reload"] };

		// Act
		List<PlatformViolation> violations = Check(list);

		// Assert
		Assert.Equal(
			[
				new PlatformViolation("Extensions[dangerous-commands].Commands[0]", "A dangerous command is not empty and not white space."),
				new PlatformViolation("Extensions[dangerous-commands].Commands[1]", "A dangerous command has at most 1024 characters."),
				new PlatformViolation("Extensions[dangerous-commands].Commands[2]", "A dangerous command is one line of printable text."),
			],
			violations);
	}

	/// <summary>
	/// Verifies that the check refuses a missing path and a missing list of violations, and that it adds to the list it is given and does not replace what it holds.
	/// </summary>
	[Fact]
	public void Validate_WithMissingArguments_ThrowsAndAddsToTheListItIsGiven()
	{
		// Arrange
		List<PlatformViolation> violations = [new PlatformViolation("Earlier", "An earlier problem.")];

		// Act
		ArgumentNullException noPath = Assert.Throws<ArgumentNullException>(() => _ios.Validate(null!, violations));
		ArgumentNullException noList = Assert.Throws<ArgumentNullException>(() => _ios.Validate(PATH, null!));
		new DangerousCommandList { Commands = [] }.Validate(PATH, violations);

		// Assert
		Assert.Equal("path", noPath.ParamName);
		Assert.Equal("violations", noList.ParamName);
		Assert.Equal(["Earlier", "Extensions[dangerous-commands].Commands"], violations.Select(static violation => violation.Path));
	}

	#endregion

	#region Equality and copies

	/// <summary>
	/// Verifies that two lists of the same commands in the same order, and with the same flag, are equal and have the same hash code, whatever collection holds the commands, and that the order, the content and the flag tell lists apart.
	/// </summary>
	[Fact]
	public void Equals_ListsOfTheSameCommands_AreEqualAndTheOthersAreNot()
	{
		// Arrange
		DangerousCommandList one = new() { Commands = ["reload", "format"], Unverified = true };
		DangerousCommandList same = new() { Commands = new List<string> { "reload", "format" }, Unverified = true };

		// Act
		bool equal = one.Equals(same);
		bool hashes = one.GetHashCode() == same.GetHashCode();

		// Assert
		Assert.True(equal);
		Assert.True(hashes);
		Assert.True(one.Equals((object)same));
		Assert.False(one.Equals(new DangerousCommandList { Commands = ["format", "reload"], Unverified = true }));
		Assert.False(one.Equals(new DangerousCommandList { Commands = ["reload"], Unverified = true }));
		Assert.False(one.Equals(new DangerousCommandList { Commands = ["reload", "FORMAT"], Unverified = true }));
		Assert.False(one.Equals(new DangerousCommandList { Commands = ["reload", "format"] }));
		Assert.True(one.Equals(Same(one)));
		Assert.False(one.Equals(Nothing()));
	}

	/// <summary>
	/// Verifies that the commands are copied when they are assigned: a list that the creator keeps and changes afterwards does not change the list, neither what it holds nor what it denies.
	/// </summary>
	[Fact]
	public void Commands_AreCopiedWhenTheyAreAssigned()
	{
		// Arrange
		List<string> source = ["reload"];
		DangerousCommandList list = new() { Commands = source };

		// Act
		source.Add("format");
		source[0] = "halt";

		// Assert
		Assert.Equal(["reload"], list.Commands);
		Assert.True(list.Denies("reload"));
		Assert.False(list.Denies("format"));
		Assert.False(list.Denies("halt"));
	}

	/// <summary>
	/// Verifies that a list refuses a missing collection of commands, and that a copy made with a <see langword="with"/> expression is judged by its own commands, not by those of the list it was made from.
	/// </summary>
	[Fact]
	public void With_AnotherCommands_DeniesWhatTheCopyHoldsAndNotWhatTheOriginalHeld()
	{
		// Arrange
		DangerousCommandList original = new() { Commands = ["reload"], Unverified = true };

		// Act
		ArgumentNullException failure = Assert.Throws<ArgumentNullException>(() => new DangerousCommandList { Commands = null! });
		DangerousCommandList copy = original with { Commands = ["format"] };

		// Assert
		Assert.Equal("value", failure.ParamName);
		Assert.True(copy.Denies("format"));
		Assert.False(copy.Denies("reload"));
		Assert.True(original.Denies("reload"));
		Assert.False(original.Denies("format"));
		Assert.True(copy.Unverified);
	}

	#endregion
}
