// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the boundary values of the parts of a platform description and of the small records of a flow: a value that is missing, empty or past the end of its list.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DescriptorBoundaryTests
{
	/// <summary>
	/// Verifies that a mode rule names a mode that exists: neither the unknown mode nor a value outside the enumeration.
	/// </summary>
	/// <param name="mode">The mode of the rule.</param>
	[Theory]
	[InlineData(PlatformMode.Unknown)]
	[InlineData((PlatformMode)99)]
	public void ModeRule_WithoutAKnownMode_IsReported(PlatformMode mode)
	{
		// Arrange
		List<PlatformViolation> violations = [];

		// Act
		new ModeRule { Mode = mode, Pattern = "#$" }.Validate("Prompt.Modes[0]", violations);

		// Assert
		Assert.Equal("Prompt.Modes[0].Mode", Assert.Single(violations).Path);
	}

	/// <summary>
	/// Verifies that an empty secret question of the privileged mode is reported as a missing expression, not as one without an end anchor.
	/// </summary>
	[Fact]
	public void EnableSpec_WithAnEmptySecretPattern_IsNotAskedForAnAnchor()
	{
		// Arrange
		List<PlatformViolation> violations = [];

		// Act
		new EnableSpec { Command = "enable", ExitCommand = "disable", SecretPattern = string.Empty }.Validate("Enable", violations);

		// Assert
		Assert.DoesNotContain(violations, static violation => violation.Message.Contains("anchored", StringComparison.Ordinal));
		Assert.Contains(violations, static violation => violation.Path == "Enable.SecretPattern");
	}

	/// <summary>
	/// Verifies that an empty startup question is reported as a missing expression, not as one without an end anchor.
	/// </summary>
	[Fact]
	public void StartupQuestion_WithAnEmptyPattern_IsNotAskedForAnAnchor()
	{
		// Arrange
		List<PlatformViolation> violations = [];

		// Act
		new StartupQuestion { Pattern = string.Empty, Answer = "n" }.Validate("Prompt.StartupQuestions[0]", violations);

		// Assert
		Assert.Equal("Prompt.StartupQuestions[0].Pattern", Assert.Single(violations).Path);
	}

	/// <summary>
	/// Verifies that a prompt terminator that is missing or empty is reported at its position.
	/// </summary>
	/// <param name="terminator">The terminator.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("> ")]
	public void PromptSpec_WithAnUnusableTerminator_IsReported(string? terminator)
	{
		// Arrange
		List<PlatformViolation> violations = [];

		// Act
		new PromptSpec { Terminators = ["#", terminator!] }.Validate("Prompt", violations);

		// Assert
		Assert.Equal("Prompt.Terminators[1]", Assert.Single(violations).Path);
	}

	/// <summary>
	/// Verifies that a rejected index past the last line looks at the lines of the send and no further.
	/// </summary>
	/// <param name="first">The only line of the send.</param>
	/// <param name="expected">Whether a commit line was sent.</param>
	[Theory]
	[InlineData("set a", false)]
	[InlineData("commit", true)]
	public void RejectedSend_WithAnIndexPastTheLines_CountsTheLinesItHas(string first, bool expected)
	{
		// Act
		RejectedSend rejected = new([first], 3, DiscardConfirmed: false, DiscardFailed: false, RejectionCleanup.Left);

		// Assert
		Assert.Equal(expected, rejected.CommitLineSent);
	}

	/// <summary>
	/// Verifies that only a read that ended on a refusal pattern is a refusal; a read that matched nothing is not.
	/// </summary>
	[Fact]
	public void DriverReadResult_IsARefusalOnlyWhenARefusalPatternEndedIt()
	{
		// Arrange
		DriverReadResult unmatched = new() { Text = "text" };

		// Act
		DriverReadResult refused = unmatched with { Matched = new ReadPattern { Pattern = "no", Role = ReadPatternRole.Refusal } };

		// Assert
		Assert.False(unmatched.IsRefusal);
		Assert.True(refused.IsRefusal);
	}
}
