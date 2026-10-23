// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// Tests of <see cref="PromptSpec.LogMessagePattern"/>: the reads of a prompt and of an echo look past the log messages a device prints into the exchange, and nothing changes for a platform that names none.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LogMessagePatternTests
{
	private const string MESSAGE = @"%[A-Z]+-[0-7]-[A-Z_]+:[^\r\n]*";

	private const string LOGGED = "%SYS-5-CONFIG_I: Configured from console by console";

	private static PromptSpec Spec(string? message) => new() { Terminators = ["#"], LogMessagePattern = message };

	/// <summary>
	/// Verifies that a prompt ends a text also when nothing but whole messages follow it, and that the match stops at the prompt.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="expected">Whether a prompt is found.</param>
	[Theory]
	[InlineData("r1#", true)]
	[InlineData("r1# ", true)]
	[InlineData("r1#\n" + LOGGED, true)]
	[InlineData("r1#" + LOGGED + "\n\n" + LOGGED + "\n", true)]
	[InlineData("r1#\n", false)]
	[InlineData("r1#\noutput", false)]
	[InlineData("r1#\n" + LOGGED + "\noutput", false)]
	[InlineData("r1#\n% Invalid input", false)]
	public void PatternOf_WithAMessagePattern_LooksPastTheMessages(string text, bool expected)
	{
		// Act
		Match match = Regex.Match(text, PromptState.PatternOf(Spec(MESSAGE)), RegexOptions.None, TimeSpan.FromSeconds(1));

		// Assert
		Assert.Equal(expected, match.Success);
		Assert.Equal(expected ? "#" : string.Empty, match.Value.TrimEnd());
	}

	/// <summary>
	/// Verifies that without a message pattern the prompt pattern is the one it was.
	/// </summary>
	[Fact]
	public void PatternOf_WithoutAMessagePattern_EndsAtTheEndOfTheText() => Assert.Equal(@"(?:\#)[ \t]*\z", PromptState.PatternOf(Spec(null)));

	/// <summary>
	/// Verifies that a message pattern that is no regular expression is a problem of the description.
	/// </summary>
	[Fact]
	public void Validate_WithAMessagePatternThatIsNotValid_ReportsIt()
	{
		// Arrange
		PlatformDescriptor descriptor = new() { Name = "sample", Prompt = Spec("(") };

		// Act
		IReadOnlyList<PlatformViolation> violations = descriptor.Validate();

		// Assert
		Assert.Contains(violations, static violation => violation.Path.EndsWith(nameof(PromptSpec.LogMessagePattern), StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the echo of a line that the device drew around a message is found by the flows of a driver too.
	/// </summary>
	[Fact]
	public void EchoOf_WithAMessagePattern_FindsTheEchoAroundAMessage()
	{
		// Arrange
		DriverRead read = DescriptorFlows.EchoOf("write memory", logMessage: MESSAGE);

		// Act
		bool found = Regex.IsMatch("write mem" + LOGGED + "\nory\n", read.Patterns[0].Pattern, RegexOptions.None, TimeSpan.FromSeconds(1));

		// Assert
		Assert.True(found);
	}
}
