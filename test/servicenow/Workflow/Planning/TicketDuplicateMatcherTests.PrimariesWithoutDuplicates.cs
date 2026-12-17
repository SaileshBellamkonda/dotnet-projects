// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Workflow.Planning;

public sealed partial class TicketDuplicateMatcherTests
{
	#region Primaries without duplicates

	/// <summary>
	/// Verifies that across groups, and with all, the primaries without duplicates are listed and counted, in the first and in the last group, in walk order.
	/// </summary>
	/// <param name="scope">The scope.</param>
	[Theory]
	[InlineData(TicketDedupScope.CrossGroup)]
	[InlineData(TicketDedupScope.All)]
	public void Match_AcrossGroups_ListsThePrimariesWithoutDuplicates(TicketDedupScope scope)
	{
		// Arrange
		TicketMatchGroup[] groups =
		[
			Group("g1", ("A", "a"), ("B", "b")),
			Group("g2", ("C", "a")),
			Group("g3", ("E", "e")),
		];

		// Act
		TicketMatchResult result = Match(groups, scope);

		// Assert
		Assert.Equal(["g1:A>g2:C"], Lines(result));
		Assert.Equal(["A", "B", "E"], result.Primaries.Keys);
		Assert.Equal([2, 0, 1], result.PrimaryCounts);
		Assert.Equal([0, 1, 0], result.DuplicateCounts);
	}

	/// <summary>
	/// Verifies that in a complete run across groups, or with all, every ticket is counted exactly once, as a primary or as a duplicate.
	/// </summary>
	/// <param name="scope">The scope.</param>
	[Theory]
	[InlineData(TicketDedupScope.CrossGroup)]
	[InlineData(TicketDedupScope.All)]
	public void Match_AcrossGroups_CountsEveryTicketOnce(TicketDedupScope scope)
	{
		// Arrange
		TicketMatchGroup[] groups =
		[
			Group("g1", ("A", "x"), ("B", "x"), ("C", "y")),
			Group("g2", ("D", "x"), ("E", "z"), ("F", "z")),
			Group("g3", ("G", "y"), ("H", "w")),
		];

		// Act
		TicketMatchResult result = Match(groups, scope);

		// Assert
		Assert.Equal(groups.Select(static group => group.Tickets.Count), groups.Select((_, index) => result.PrimaryCounts[index] + result.DuplicateCounts[index]));
		Assert.Equal(result.PrimaryCounts.Sum(), result.Primaries.Count);
	}

	/// <summary>
	/// Verifies that at the comparison budget the tickets fully compared before the stop are listed, that the ticket being compared is not, and that a ticket with nothing to be compared
	/// with is listed even when no budget is left.
	/// </summary>
	/// <param name="budget">The comparison budget.</param>
	/// <param name="secondGroupSize">The number of tickets of the second group.</param>
	/// <param name="listed">The identifiers expected, separated by commas.</param>
	/// <param name="secondGroupPrimaries">The count expected for the second group.</param>
	/// <param name="truncated">Whether the run is expected to be truncated.</param>
	[Theory]
	[InlineData(0, 1, "A,B", 0, true)]
	[InlineData(2, 1, "A,B,C", 1, false)]
	[InlineData(3, 2, "A,B,C", 1, true)]
	public void Match_AcrossGroupsAtTheBudget_ListsTheTicketsFullyCompared(long budget, int secondGroupSize, string listed, int secondGroupPrimaries, bool truncated)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(listed);
		(string Number, string? Title)[] second = [("C", "3"), ("D", "4")];
		TicketMatchGroup[] groups =
		[
			Group("g1", ("A", "1"), ("B", "2")),
			Group("g2", second[..secondGroupSize]),
		];

		// Act
		TicketMatchResult result = Match(groups, TicketDedupScope.CrossGroup, budget: budget);

		// Assert
		Assert.Equal(listed.Split(','), result.Primaries.Keys);
		Assert.Equal([2, secondGroupPrimaries], result.PrimaryCounts);
		Assert.Equal(truncated, result.Truncated);
		Assert.Equal(budget, result.Comparisons);
	}

	/// <summary>
	/// Verifies that after a budget that is exactly used up, a later ticket with nothing to be compared with is still listed and the run is not truncated.
	/// </summary>
	[Fact]
	public void Match_AcrossGroupsWithABudgetUsedUp_ListsALaterTicketWithNothingToCompare()
	{
		// Arrange
		TicketMatchGroup group = new("g1",
		[
			Ticket("g1", "A", "x", bucket: "one"),
			Ticket("g1", "B", "y", bucket: "one"),
			Ticket("g1", "C", "z", bucket: "two"),
		]);

		// Act
		TicketMatchResult result = Match([group], TicketDedupScope.All, budget: 1);

		// Assert
		Assert.Equal(["A", "B", "C"], result.Primaries.Keys);
		Assert.False(result.Truncated);
	}

	/// <summary>
	/// Verifies that after the comparison budget stops the run, no later ticket is listed, in the same group or in a later one, even one with nothing to be compared with.
	/// </summary>
	[Fact]
	public void Match_AcrossGroupsStoppedAtTheBudget_ListsNoLaterTicket()
	{
		// Arrange
		TicketMatchGroup[] groups =
		[
			new("g1",
			[
				Ticket("g1", "A", "x", bucket: "one"),
				Ticket("g1", "B", "y", bucket: "one"),
				Ticket("g1", "C", "z", bucket: "two"),
			]),
			new("g2", [Ticket("g2", "D", "w", bucket: "three")]),
		];

		// Act
		TicketMatchResult result = Match(groups, TicketDedupScope.All, budget: 0);

		// Assert
		Assert.Equal(["A"], result.Primaries.Keys);
		Assert.Equal([1, 0], result.PrimaryCounts);
		Assert.True(result.Truncated);
		Assert.Equal(0, result.Comparisons);
	}

	/// <summary>
	/// Verifies that of two primaries with the same identifier the one that has duplicates is reported, whichever comes first, and that both are counted.
	/// </summary>
	/// <param name="withDuplicatesFirst">Whether the primary that has duplicates is walked first.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void Match_WithASharedIdentifier_ReportsThePrimaryThatHasDuplicates(bool withDuplicatesFirst)
	{
		// Arrange
		TicketMatchEntry matched = Ticket("g1", "N", "x", recordId: "matched");
		TicketMatchEntry lonely = Ticket("g1", "N", "lonely", recordId: "lonely");
		TicketMatchGroup[] groups =
		[
			new("g1", withDuplicatesFirst ? [matched, lonely] : [lonely, matched]),
			Group("g2", ("D", "x")),
		];

		// Act
		TicketMatchResult result = Match(groups, TicketDedupScope.CrossGroup);

		// Assert
		Assert.Equal("matched", Assert.Single(result.Primaries).Value.RecordId);
		Assert.Equal([2, 0], result.PrimaryCounts);
	}

	/// <summary>
	/// Verifies that of two primaries with the same identifier and no duplicates the first is reported, and that both are counted.
	/// </summary>
	[Fact]
	public void Match_WithASharedIdentifierAndNoDuplicates_ReportsTheFirst()
	{
		// Arrange
		TicketMatchGroup group = new("g1", [Ticket("g1", "N", "a", recordId: "first"), Ticket("g1", "N", "b", recordId: "second")]);

		// Act
		TicketMatchResult result = Match([group], TicketDedupScope.All);

		// Assert
		Assert.Equal("first", Assert.Single(result.Primaries).Value.RecordId);
		Assert.Equal([2], result.PrimaryCounts);
	}

	#endregion
}
