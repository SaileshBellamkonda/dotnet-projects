// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// Tests of <see cref="PromptSpec.BasePromptStrip"/>: the part of the base prompt that differs between the prompts of two modes is dropped.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class BasePromptStripTests
{
	private const string STRIP = @":[^:\s@]*\z";

	private static PromptState StateFor(PromptSpec prompt) =>
		new(new PlatformDescriptor { Name = "sample", Terminal = new TerminalSpec(), Prompt = prompt }, new PatternCache());

	private static PromptSpec Spec(string? strip) => new() { Terminators = ["$", "#"], BasePromptStrip = strip };

	/// <summary>
	/// Verifies that the strip pattern makes the prompts of two modes share one base prompt.
	/// </summary>
	[Theory]
	[InlineData("admin@n1:~$ ")]
	[InlineData("admin@n1# ")]
	[InlineData("admin@n1:/config$ ")]
	public void Rebase_WithAStripPattern_DropsTheSuffixThatDiffersBetweenModes(string prompt)
	{
		// Arrange
		PromptState state = StateFor(Spec(STRIP));

		// Act
		state.Rebase(prompt);

		// Assert
		Assert.Equal("admin@n1", state.Base);
	}

	/// <summary>
	/// Verifies that without a strip pattern the base prompt is the prompt without its terminator.
	/// </summary>
	[Fact]
	public void Rebase_WithoutAStripPattern_KeepsTheWholeSuffix()
	{
		// Arrange
		PromptState state = StateFor(Spec(null));

		// Act
		state.Rebase("admin@n1:~$ ");

		// Assert
		Assert.Equal("admin@n1:~", state.Base);
	}

	/// <summary>
	/// Verifies that a match that does not end the base prompt is not dropped.
	/// </summary>
	[Fact]
	public void Rebase_WhenTheMatchDoesNotEndTheBasePrompt_KeepsTheBasePrompt()
	{
		// Arrange
		PromptState state = StateFor(Spec(@":[^:\s@]*"));

		// Act
		state.Rebase("a:b:c@host$ ");

		// Assert
		Assert.Equal("a:b:c@host", state.Base);
	}

	/// <summary>
	/// Verifies that the strip pattern is checked like every pattern of a descriptor.
	/// </summary>
	[Fact]
	public void Validate_WithAStripPatternThatMatchesNothing_ReportsIt()
	{
		// Arrange
		PromptSpec spec = Spec("x*");
		List<PlatformViolation> violations = [];

		// Act
		spec.Validate("Prompt", violations);

		// Assert
		Assert.Contains(violations, static violation => violation.Path == "Prompt.BasePromptStrip");
	}
}
