// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx.Planning;

/// <summary>
/// Unit tests for the edges of the planners that the port-down orchestration relies on and the tests of their own types do not reach: the combination of the patterns of a guard, and the check of a list of interfaces
/// that is missing or empty.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PlannerEdgeCaseTests
{
	/// <summary>Verifies that one pattern is handed on unchanged, so a guard that has a single pattern keeps the text it was written with.</summary>
	[Fact]
	public void CombinePatterns_OnePattern_IsReturnedUnchanged()
	{
		// Act & Assert
		Assert.Equal(@"^Port \S+ is disabled\b", PortDownPolicy.CombinePatterns([@"^Port \S+ is disabled\b"]));
	}

	/// <summary>Verifies that several patterns become one alternation of non-capturing groups, which matches what any of them matches and nothing else, whatever anchors the patterns carry.</summary>
	[Fact]
	public void CombinePatterns_SeveralPatterns_AreAnAlternationOfGroupsThatMatchesEachOfThem()
	{
		// Arrange
		string combined = PortDownPolicy.CombinePatterns(["^up$", "^down$"]);

		// Assert
		Assert.Equal("(?:^up$)|(?:^down$)", combined);
		Assert.True(Regex.IsMatch("down", combined, RegexOptions.NonBacktracking));
		Assert.True(Regex.IsMatch("up", combined, RegexOptions.NonBacktracking));
		Assert.False(Regex.IsMatch("updown", combined, RegexOptions.NonBacktracking));
	}

	/// <summary>Verifies that no pattern at all combines to the empty text, and that a missing list is refused.</summary>
	[Fact]
	public void CombinePatterns_NoPatternsOrNoList_IsEmptyOrRefused()
	{
		// Act & Assert
		Assert.Equal(string.Empty, PortDownPolicy.CombinePatterns([]));
		Assert.Throws<ArgumentNullException>(static () => PortDownPolicy.CombinePatterns(null!));
	}

	/// <summary>Verifies that a missing list of interfaces, and an empty one, are each reported as the one problem that at least one interface is required, and nothing else.</summary>
	/// <param name="empty">Whether the list is empty rather than missing.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void CollectInterfaces_NoInterfaces_ReportsThatOneIsRequired(bool empty)
	{
		// Arrange
		ValidationProblems problems = new();

		// Act
		PortDownInputValidation.CollectInterfaces(empty ? [] : null, problems);

		// Assert
		Assert.Equal(["At least one interface is required."], problems.Messages);
	}
}
