// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// Tests of <see cref="PromptSpec.BasePromptLead"/>: the decoration a prompt line carries in front of the base prompt is dropped from the base prompt and allowed in front of it where a prompt line is
/// recognized by the base prompt.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class BasePromptLeadTests
{
	private const string SAMPLE_LEAD = @"[<\[]";

	// A copy of the prompt description of the Huawei VRP platform, whose descriptor is internal to the Huawei package: the engine is tested here with a prompt that has a hot-standby marker in front, brackets of two kinds, a state mark and a view after the name.
	private static readonly PromptSpec _huaweiShapedPrompt = new()
	{
		TrustsReplyPrompt = true,
		Terminators = [">", "]"],
		Pattern = @"^(?:HRP_[MS])?(?:<[~*]?[A-Za-z0-9_. -]+>|\[[~*]?[A-Za-z0-9_. -]+(?:-[^\]\r\n]*)?\])[ \t]*\z",
		PatternOptions = RegexOptions.Multiline,
		BasePromptLead = @"(?:HRP_[MS])?[<\[][~*]?",
		Modes = [new ModeRule { Mode = PlatformMode.Config, Pattern = @"^(?:HRP_[MS])?\[[^\r\n]*\][ \t]*\z", Options = RegexOptions.Multiline }],
	};

	private static PromptState StateFor(PromptSpec prompt) =>
		new(new PlatformDescriptor { Name = "sample", Terminal = new TerminalSpec(), Prompt = prompt }, new PatternCache());

	private static PromptSpec Spec(string? lead) => new() { Terminators = [">", "]"], BasePromptLead = lead };

	/// <summary>
	/// Verifies, with a copy of the prompt description of the Huawei platform, the base prompt of every shape of the prompt: the hot-standby prefix, the opening bracket and the state mark are dropped, the
	/// closing bracket is the terminator, and the name may hold letters, digits, hyphens, underscores, dots and blanks.
	/// </summary>
	/// <param name="prompt">The prompt line.</param>
	/// <param name="expected">The base prompt.</param>
	[Theory]
	[InlineData("<HUAWEI>", "HUAWEI")]
	[InlineData("[HUAWEI]", "HUAWEI")]
	[InlineData("[~HUAWEI]", "HUAWEI")]
	[InlineData("[*HUAWEI]", "HUAWEI")]
	[InlineData("<~HUAWEI>", "HUAWEI")]
	[InlineData("<*HUAWEI>", "HUAWEI")]
	[InlineData("HRP_M<HUAWEI>", "HUAWEI")]
	[InlineData("HRP_S[~HUAWEI]", "HUAWEI")]
	[InlineData("HRP_M[*HUAWEI]", "HUAWEI")]
	[InlineData("<CE-6850_SW01>", "CE-6850_SW01")]
	[InlineData("<sw.example>", "sw.example")]
	[InlineData("<HUA WEI>", "HUA WEI")]
	public void Rebase_WithTheHuaweiPromptDescription_ReturnsTheNameWithoutTheDecoration(string prompt, string expected)
	{
		// Arrange
		PromptState state = StateFor(_huaweiShapedPrompt);

		// Act
		state.Rebase(prompt);

		// Assert
		Assert.Equal(expected, state.Base);
	}

	/// <summary>
	/// Verifies that without a lead pattern the base prompt is the prompt without its terminator.
	/// </summary>
	[Fact]
	public void Rebase_WithoutALeadPattern_KeepsTheDecoration()
	{
		// Arrange
		PromptState state = StateFor(Spec(null));

		// Act
		state.Rebase("<HUAWEI>");

		// Assert
		Assert.Equal("<HUAWEI", state.Base);
	}

	/// <summary>
	/// Verifies that a match that does not start the base prompt is not dropped.
	/// </summary>
	[Fact]
	public void Rebase_WhenTheMatchDoesNotStartTheBasePrompt_KeepsTheBasePrompt()
	{
		// Arrange
		PromptState state = StateFor(Spec("name"));

		// Act
		state.Rebase("my-name>");

		// Assert
		Assert.Equal("my-name", state.Base);
	}

	/// <summary>
	/// Verifies that the line pattern of the base prompt, with a copy of the prompt description of the Huawei platform, finds the prompt line in every view of the platform.
	/// </summary>
	/// <param name="line">The prompt line.</param>
	[Theory]
	[InlineData("<HUAWEI>")]
	[InlineData("[HUAWEI]")]
	[InlineData("[~HUAWEI-GigabitEthernet0/0/1]")]
	[InlineData("HRP_M[*HUAWEI-bgp]")]
	public void BaseLinePattern_WithTheHuaweiPromptDescription_MatchesThePromptLineOfEveryView(string line)
	{
		// Arrange
		PromptState state = StateFor(_huaweiShapedPrompt);
		Regex pattern = new(state.BaseLinePattern("HUAWEI"), RegexOptions.Multiline);

		// Act
		bool matches = pattern.IsMatch("description uplink\n" + line);

		// Assert
		Assert.True(matches);
	}

	/// <summary>
	/// Verifies that without a lead pattern a line that starts with the decoration is not taken for the prompt line, as before.
	/// </summary>
	[Fact]
	public void BaseLinePattern_WithoutALeadPattern_DoesNotMatchADecoratedLine()
	{
		// Arrange
		PromptState state = StateFor(Spec(null));
		Regex pattern = new(state.BaseLinePattern("HUAWEI"), RegexOptions.Multiline);

		// Act
		bool matches = pattern.IsMatch("[HUAWEI]");

		// Assert
		Assert.False(matches);
	}

	/// <summary>
	/// Verifies that a line that merely mentions the base prompt after other text is not a prompt line.
	/// </summary>
	[Fact]
	public void BaseLinePattern_WithALeadPattern_DoesNotMatchALineThatMentionsTheName()
	{
		// Arrange
		PromptState state = StateFor(Spec(SAMPLE_LEAD));
		Regex pattern = new(state.BaseLinePattern("HUAWEI"), RegexOptions.Multiline);

		// Act
		bool matches = pattern.IsMatch("see the notes of <HUAWEI>");

		// Assert
		Assert.False(matches);
	}

	/// <summary>
	/// Verifies that the lead pattern is checked like every pattern of a descriptor.
	/// </summary>
	[Fact]
	public void Validate_WithALeadPatternThatMatchesNothing_ReportsIt()
	{
		// Arrange
		PromptSpec spec = Spec("x*");
		List<PlatformViolation> violations = [];

		// Act
		spec.Validate("Prompt", violations);

		// Assert
		Assert.Contains(violations, static violation => violation.Path == "Prompt.BasePromptLead");
	}

	/// <summary>
	/// Verifies that a lead pattern that is not a regular expression is reported.
	/// </summary>
	[Fact]
	public void Validate_WithALeadPatternThatDoesNotParse_ReportsIt()
	{
		// Arrange
		PromptSpec spec = Spec("(");
		List<PlatformViolation> violations = [];

		// Act
		spec.Validate("Prompt", violations);

		// Assert
		Assert.Contains(violations, static violation => violation.Path == "Prompt.BasePromptLead");
	}
}
