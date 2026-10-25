// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx.Planning;

/// <summary>
/// Unit tests for <see cref="ValidationProblems"/>: the collector that every input check of the planners adds to, so that a caller learns every fault in one pass.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ValidationProblemsTests
{
	/// <summary>Verifies that a check that found nothing (a <see langword="null"/> message) records nothing, with or without a prefix, and that a problem is kept in the order it was found.</summary>
	[Fact]
	public void Add_ANullMessage_RecordsNothingAndAProblemIsKeptInOrder()
	{
		// Arrange
		ValidationProblems problems = new();

		// Act
		problems.Add(null);
		problems.Add("Target #1: ", null);
		problems.Add("The first problem.");
		problems.Add("Target #2: ", "The second problem.");

		// Assert
		Assert.Equal(["The first problem.", "Target #2: The second problem."], problems.Messages);
		Assert.Equal(2, problems.Reported);
	}

	/// <summary>Verifies that a problem past the bound is counted but not kept, so that a badly broken input does not produce an unbounded list.</summary>
	[Fact]
	public void Add_PastTheBound_CountsTheProblemButKeepsOnlyTheBound()
	{
		// Arrange
		ValidationProblems problems = new();

		// Act
		for (int index = 0; index < NetTillerDTFxConstants.MAX_VALIDATION_MESSAGES + 5; index++)
		{
			problems.Add($"Problem #{index}.");
		}

		// Assert
		Assert.Equal(NetTillerDTFxConstants.MAX_VALIDATION_MESSAGES, problems.Messages.Count);
		Assert.Equal(NetTillerDTFxConstants.MAX_VALIDATION_MESSAGES + 5, problems.Reported);
		Assert.Equal("Problem #0.", problems.Messages[0]);
	}

	/// <summary>Verifies that the first problem of a collecting check is returned, that a check that found none returns <see langword="null"/>, and that a missing check is refused.</summary>
	[Fact]
	public void First_ReturnsTheFirstProblemOfTheCheckOrNull()
	{
		// Act & Assert
		Assert.Equal("one", ValidationProblems.First(static problems =>
		{
			problems.Add("one");
			problems.Add("two");
		}));
		Assert.Null(ValidationProblems.First(static problems => problems.Add(null)));
		Assert.Throws<ArgumentNullException>(static () => ValidationProblems.First(null!));
	}
}
