// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Engine;

namespace GoldBull.NetTiller.Core.Contracts;

/// <summary>
/// Tests of the read currency: the internal <see cref="ReadSpec"/> and <see cref="ReadResult"/>, and the public <see cref="DriverRead"/> that a hook uses to ask for a read.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ReadSpecTests
{
	private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(10);

	private static ReadPattern Prompt(string pattern = @"#[ \t]*\z") => new() { Pattern = pattern, Role = ReadPatternRole.Prompt };

	/// <summary>
	/// Verifies that a spec with a prompt pattern and a time budget is valid and carries the documented defaults.
	/// </summary>
	[Fact]
	public void Validate_WithAPromptPatternAndATimeout_IsValidWithTheDocumentedDefaults()
	{
		// Arrange
		ReadSpec spec = new() { Patterns = [Prompt()], Timeout = _timeout };

		// Act
		IReadOnlyList<string> problems = spec.Validate();

		// Assert
		Assert.Empty(problems);
		Assert.Equal(ReadMode.Pattern, spec.Mode);
		Assert.Equal(TimeSpan.Zero, spec.Settle);
		Assert.Equal(16 * 1024 * 1024, spec.MaxLength);
		Assert.False(spec.AssemblePrompt);
	}

	/// <summary>
	/// Verifies that all problems of a spec are reported together.
	/// </summary>
	[Fact]
	public void Validate_WithManyProblems_ReportsAllOfThem()
	{
		// Arrange
		ReadSpec spec = new()
		{
			Mode = (ReadMode)7,
			Patterns = [new ReadPattern { Pattern = "(", Role = ReadPatternRole.Refusal }, new ReadPattern { Pattern = "x*", Role = (ReadPatternRole)9 }],
			Settle = TimeSpan.FromSeconds(-1),
			Timeout = TimeSpan.Zero,
			MaxLength = 0,
			AssemblePrompt = true,
		};

		// Act
		IReadOnlyList<string> problems = spec.Validate();

		// Assert
		Assert.Contains(problems, problem => problem.StartsWith("Mode:", StringComparison.Ordinal));
		Assert.Contains(problems, problem => problem.StartsWith("Timeout:", StringComparison.Ordinal));
		Assert.Contains(problems, problem => problem.StartsWith("MaxLength:", StringComparison.Ordinal));
		Assert.Contains(problems, problem => problem.StartsWith("Settle:", StringComparison.Ordinal));
		Assert.Contains(problems, problem => problem.StartsWith("Patterns[0].Pattern:", StringComparison.Ordinal));
		Assert.Contains(problems, problem => problem.StartsWith("Patterns[1].Role:", StringComparison.Ordinal));
		Assert.Contains(problems, problem => problem.StartsWith("Patterns[1].Pattern:", StringComparison.Ordinal));
		Assert.Contains(problems, problem => problem.StartsWith("Patterns:", StringComparison.Ordinal));
		Assert.Contains(problems, problem => problem.StartsWith("AssemblePrompt:", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a refusal alone cannot end a read successfully, so a spec without a prompt or an expect pattern is invalid in pattern mode.
	/// </summary>
	[Fact]
	public void Validate_WithOnlyARefusalPattern_IsInvalid()
	{
		// Arrange
		ReadSpec spec = new() { Patterns = [new ReadPattern { Pattern = "% Invalid", Role = ReadPatternRole.Refusal }], Timeout = _timeout };

		// Act
		IReadOnlyList<string> problems = spec.Validate();

		// Assert
		Assert.Single(problems);
		Assert.StartsWith("Patterns:", problems[0], StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the settle time may not exceed the time budget.
	/// </summary>
	[Fact]
	public void Validate_WithASettleLongerThanTheTimeout_IsInvalid()
	{
		// Arrange
		ReadSpec spec = new() { Patterns = [Prompt()], Timeout = TimeSpan.FromSeconds(1), Settle = TimeSpan.FromSeconds(2) };

		// Act
		IReadOnlyList<string> problems = spec.Validate();

		// Assert
		Assert.Contains(problems, problem => problem.StartsWith("Settle:", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies the rules of a quiet read: no patterns, a positive quiet period, and no prompt assembly.
	/// </summary>
	[Fact]
	public void Validate_InQuietMode_NeedsAQuietPeriodAndNoPatterns()
	{
		// Arrange
		ReadSpec valid = new() { Mode = ReadMode.Quiet, Settle = TimeSpan.FromMilliseconds(500), Timeout = _timeout };
		ReadSpec invalid = new() { Mode = ReadMode.Quiet, Patterns = [Prompt()], Timeout = _timeout, AssemblePrompt = true };

		// Act
		IReadOnlyList<string> problems = invalid.Validate();

		// Assert
		Assert.Empty(valid.Validate());
		Assert.Contains(problems, problem => problem.StartsWith("Patterns:", StringComparison.Ordinal));
		Assert.Contains(problems, problem => problem.StartsWith("Settle:", StringComparison.Ordinal));
		Assert.Contains(problems, problem => problem.StartsWith("AssemblePrompt:", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that prompt assembly needs a prompt pattern to assemble.
	/// </summary>
	[Fact]
	public void Validate_WithPromptAssemblyAndNoPromptPattern_IsInvalid()
	{
		// Arrange
		ReadSpec spec = new() { Patterns = [new ReadPattern { Pattern = "Password:" }], Timeout = _timeout, AssemblePrompt = true };

		// Act
		IReadOnlyList<string> problems = spec.Validate();

		// Assert
		Assert.Single(problems);
		Assert.StartsWith("AssemblePrompt:", problems[0], StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a null element in the pattern list is reported and not thrown on.
	/// </summary>
	[Fact]
	public void Validate_WithANullPattern_ReportsItWithoutThrowing()
	{
		// Arrange
		ReadSpec spec = new() { Patterns = [Prompt(), null!], Timeout = _timeout };

		// Act
		IReadOnlyList<string> problems = spec.Validate();

		// Assert
		Assert.Contains(problems, problem => problem.StartsWith("Patterns[1]:", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies the shape of a result: a timed-out or truncated read has no match, and a refusal match is recognized.
	/// </summary>
	[Fact]
	public void Result_DescribesWhyTheReadStopped()
	{
		// Arrange
		ReadPattern refusal = new() { Pattern = "% Invalid", Role = ReadPatternRole.Refusal };
		ReadResult matched = new() { Text = "output", Matched = Prompt() };
		ReadResult refused = new() { Text = "% Invalid input", Matched = refusal };
		ReadResult timedOut = new() { Text = "partial", TimedOut = true };
		ReadResult truncated = new() { Text = "partial", Truncated = true };

		// Assert
		Assert.False(matched.IsRefusal);
		Assert.True(refused.IsRefusal);
		Assert.Null(timedOut.Matched);
		Assert.True(timedOut.TimedOut);
		Assert.True(truncated.Truncated);
		Assert.False(truncated.TimedOut);
	}

	/// <summary>
	/// Verifies that a driver read asks for the platform prompt or for one pattern, and that the factories fill the request as documented.
	/// </summary>
	[Fact]
	public void DriverRead_Factories_FillTheRequest()
	{
		// Act
		DriverRead toPrompt = DriverRead.ToPrompt(TimeSpan.FromSeconds(3));
		DriverRead toPattern = DriverRead.ToPattern(@"\[y/n\]", RegexOptions.IgnoreCase);

		// Assert
		Assert.True(toPrompt.EndsAtPrompt);
		Assert.Empty(toPrompt.Patterns);
		Assert.Equal(TimeSpan.FromSeconds(3), toPrompt.Timeout);
		Assert.True(toPrompt.ThrowOnTimeout);
		Assert.False(toPattern.EndsAtPrompt);
		Assert.Equal(ReadPatternRole.Expect, Assert.Single(toPattern.Patterns).Role);
		Assert.Null(toPattern.Timeout);
		Assert.Empty(toPrompt.Validate());
		Assert.Empty(toPattern.Validate());
	}

	/// <summary>
	/// Verifies that a driver read reports every problem at once and copies the list of patterns it is given.
	/// </summary>
	[Fact]
	public void DriverRead_Validate_ReportsAllProblemsAndTheListIsCopied()
	{
		// Arrange
		List<ReadPattern> patterns = [new ReadPattern { Pattern = "(" }];
		DriverRead read = new() { Patterns = patterns, Timeout = TimeSpan.Zero, Settle = TimeSpan.FromSeconds(-1) };
		patterns.Clear();

		// Act
		IReadOnlyList<string> problems = read.Validate();

		// Assert
		Assert.Single(read.Patterns);
		Assert.Contains(problems, problem => problem.StartsWith("Timeout:", StringComparison.Ordinal));
		Assert.Contains(problems, problem => problem.StartsWith("Settle:", StringComparison.Ordinal));
		Assert.Contains(problems, problem => problem.StartsWith("Patterns[0].Pattern:", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a driver read with nothing to wait for is invalid.
	/// </summary>
	[Fact]
	public void DriverRead_Validate_WithNothingToWaitFor_IsInvalid()
	{
		// Arrange
		DriverRead read = new();

		// Act
		IReadOnlyList<string> problems = read.Validate();

		// Assert
		Assert.Single(problems);
		Assert.StartsWith("Patterns:", problems[0], StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a null pattern text is refused by the factory.
	/// </summary>
	[Fact]
	public void DriverRead_ToPattern_WithNull_Throws()
	{
		// Assert
		Assert.Throws<ArgumentNullException>(static () => DriverRead.ToPattern(null!));
	}

	/// <summary>
	/// Verifies that a pattern names no settle time of its own by default, and that a zero one is valid.
	/// </summary>
	[Fact]
	public void ReadPattern_Settle_IsNullByDefaultAndMayBeZero()
	{
		// Arrange
		ReadPattern question = new() { Pattern = @"Password:[ \t]*\z", Settle = TimeSpan.Zero };

		// Act
		IReadOnlyList<string> readProblems = new DriverRead { Patterns = [question] }.Validate();
		IReadOnlyList<string> specProblems = new ReadSpec { Patterns = [question], Timeout = _timeout }.Validate();

		// Assert
		Assert.Null(Prompt().Settle);
		Assert.Empty(readProblems);
		Assert.Empty(specProblems);
	}

	/// <summary>
	/// Verifies that a negative settle time of a pattern is reported by the spec, with the index of the pattern.
	/// </summary>
	[Fact]
	public void Validate_WithANegativeSettleOfAPattern_ReportsThePattern()
	{
		// Arrange
		ReadSpec spec = new() { Patterns = [Prompt(), Prompt() with { Settle = TimeSpan.FromMilliseconds(-1) }], Timeout = _timeout };

		// Act
		IReadOnlyList<string> problems = spec.Validate();

		// Assert
		Assert.Equal("Patterns[1].Settle: must not be negative.", Assert.Single(problems));
	}

	/// <summary>
	/// Verifies that a negative settle time of a pattern is reported by the driver read, with the index of the pattern.
	/// </summary>
	[Fact]
	public void DriverRead_Validate_WithANegativeSettleOfAPattern_ReportsThePattern()
	{
		// Arrange
		DriverRead read = new() { Patterns = [Prompt() with { Settle = TimeSpan.FromMilliseconds(-1) }] };

		// Act
		IReadOnlyList<string> problems = read.Validate();

		// Assert
		Assert.Equal("Patterns[0].Settle: must not be negative.", Assert.Single(problems));
	}
}
