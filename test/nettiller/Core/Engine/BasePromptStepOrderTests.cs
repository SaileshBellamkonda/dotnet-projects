// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// Tests of how <see cref="PromptState.Rebase"/> derives the base prompt when a platform sets several rules at once: which terminator is dropped, and in which order the decoration, the length limit and the
/// suffix rule apply.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class BasePromptStepOrderTests
{
	private static PromptState StateFor(PromptSpec prompt) =>
		new(new PlatformDescriptor { Name = "sample", Terminal = new TerminalSpec(), Prompt = prompt }, new PatternCache());

	private static string BaseOf(PromptSpec prompt, string text)
	{
		PromptState state = StateFor(prompt);
		state.Rebase(text);
		return state.Base;
	}

	/// <summary>
	/// Verifies that the name is cut to the length limit before the suffix rule looks at its end: a suffix that the cut took off is not removed.
	/// </summary>
	[Fact]
	public void Rebase_WhenTheCutTakesTheSuffixOff_DoesNotRemoveAnything()
	{
		// Arrange
		PromptSpec spec = new() { Terminators = ["#"], BasePromptMaxLength = 8, BasePromptStrip = "ef-gh" };

		// Act
		string result = BaseOf(spec, "abcdef-gh#");

		// Assert
		Assert.Equal("abcdef-g", result);
	}

	/// <summary>
	/// Verifies that a suffix which ends the name only after the cut is removed.
	/// </summary>
	[Fact]
	public void Rebase_WhenTheCutNameEndsInTheSuffix_RemovesIt()
	{
		// Arrange
		PromptSpec spec = new() { Terminators = ["#"], BasePromptMaxLength = 8, BasePromptStrip = "f-g" };

		// Act
		string result = BaseOf(spec, "abcdef-gh#");

		// Assert
		Assert.Equal("abcde", result);
	}

	/// <summary>
	/// Verifies that the suffix rule may leave nothing of the base prompt.
	/// </summary>
	[Fact]
	public void Rebase_WhenTheSuffixRuleMatchesTheWholeName_LeavesAnEmptyBasePrompt()
	{
		// Arrange
		PromptSpec spec = new() { Terminators = ["#"], BasePromptStrip = "abc" };

		// Act
		string result = BaseOf(spec, "abc#");

		// Assert
		Assert.Equal(string.Empty, result);
	}

	/// <summary>
	/// Verifies that the length limit of a base prompt counts the name only, not the decoration that leads it.
	/// </summary>
	[Fact]
	public void Rebase_WithALeadAndALengthLimit_CountsTheNameOnly()
	{
		// Arrange
		PromptSpec spec = new() { Terminators = [">"], BasePromptLead = "<", BasePromptMaxLength = 4 };

		// Act
		string result = BaseOf(spec, "<abcdef>");

		// Assert
		Assert.Equal("abcd", result);
	}

	[Fact]
	public void Rebase_WhenTheLeadRuleMatchesTheWholeName_KeepsTheName()
	{
		// Arrange
		PromptSpec spec = new() { Terminators = [">"], BasePromptLead = "<+" };

		// Act
		string result = BaseOf(spec, "<<>");

		// Assert
		Assert.Equal("<<", result);
	}

	[Theory]
	[InlineData("#", true)]
	[InlineData("#  ", true)]
	[InlineData("# a comment", false)]
	[InlineData("##", false)]
	[InlineData("text #", false)]
	[InlineData("text", false)]
	public void BaseLinePattern_OfABareTerminator_MatchesThePromptLine(string line, bool expected)
	{
		// Arrange
		PromptState state = StateFor(new PromptSpec { Terminators = ["#"] });
		state.Rebase("#");

		// Act
		bool matches = Regex.IsMatch(line, state.BaseLinePattern(state.Base), RegexOptions.None, TimeSpan.FromSeconds(1));

		// Assert
		Assert.Equal(expected, matches);
	}

	[Theory]
	[InlineData("firewall", "firewall(config)#", true)]
	[InlineData("firewall", "firewall/context#", false)]
	[InlineData("user@host:~", "user@host:~/src#", true)]
	public void BaseLinePattern_WithASlashAfterTheName_TellsAContextFromADirectory(string basePrompt, string line, bool expected)
	{
		// Arrange
		PromptState state = StateFor(new PromptSpec { Terminators = ["#"] });

		// Act
		bool matches = Regex.IsMatch(line, state.BaseLinePattern(basePrompt), RegexOptions.None, TimeSpan.FromSeconds(1));

		// Assert
		Assert.Equal(expected, matches);
	}

	[Theory]
	[InlineData(16, 15, 15)]
	[InlineData(16, 16, 16)]
	[InlineData(16, 17, 16)]
	[InlineData(31, 31, 31)]
	[InlineData(31, 32, 31)]
	public void Rebase_WithALengthLimit_CutsOnlyLongerNames(int limit, int nameLength, int expectedLength)
	{
		// Arrange
		PromptSpec spec = new() { Terminators = ["#"], BasePromptMaxLength = limit };
		string name = new('n', nameLength);

		// Act
		string result = BaseOf(spec, name + "#");

		// Assert
		Assert.Equal(new string('n', expectedLength), result);
	}
}
