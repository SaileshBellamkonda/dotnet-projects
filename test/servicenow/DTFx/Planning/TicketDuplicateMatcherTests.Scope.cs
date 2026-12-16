// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.DTFx.Planning;

public sealed partial class TicketDuplicateMatcherTests
{
	#region Scope

	private static TicketMatchGroup[] TwoGroups() =>
	[
		Group("g1", ("INC101", "a")),
		Group("g2", ("INC201", "a"), ("INC202", "b"), ("INC203", "b")),
	];

	/// <summary>
	/// Verifies that the cross-group scope reports a duplicate of a lower-order group's ticket, and leaves two equal tickets of the same group unreported.
	/// </summary>
	[Fact]
	public void Match_CrossGroup_ReportsOnlyDuplicatesOfLowerOrderGroups()
	{
		// Act
		TicketMatchResult result = Match(TwoGroups(), TicketDedupScope.CrossGroup);

		// Assert
		Assert.Equal(["g1:INC101>g2:INC201"], Lines(result));
		Assert.Equal(["INC101", "INC202", "INC203"], result.Primaries.Keys);
		Assert.Equal([1, 2], result.PrimaryCounts);
		Assert.Equal([0, 1], result.DuplicateCounts);
	}

	/// <summary>
	/// Verifies that the all scope also reports the duplicates inside a group.
	/// </summary>
	[Fact]
	public void Match_All_AlsoReportsDuplicatesWithinAGroup()
	{
		// Act
		TicketMatchResult result = Match(TwoGroups(), TicketDedupScope.All);

		// Assert
		Assert.Equal(["g1:INC101>g2:INC201", "g2:INC202>g2:INC203"], Lines(result));
		Assert.Equal(["INC101", "INC202"], result.Primaries.Keys);
		Assert.Equal([1, 1], result.PrimaryCounts);
		Assert.Equal([0, 2], result.DuplicateCounts);
	}

	/// <summary>
	/// Verifies that the within-group scope deduplicates each group on its own and nothing crosses a group boundary.
	/// </summary>
	[Fact]
	public void Match_WithinGroupAndSeveralGroups_NothingCrossesAGroup()
	{
		// Act
		TicketMatchResult result = Match(TwoGroups(), TicketDedupScope.WithinGroup);

		// Assert
		Assert.Equal(["g2:INC202>g2:INC203"], Lines(result));
		Assert.DoesNotContain("g1", result.Duplicates.Keys);
		Assert.Equal(["INC202"], result.Primaries.Keys);
		Assert.Equal([0, 1], result.PrimaryCounts);
	}

	/// <summary>
	/// Verifies that a ticket matching tickets of two lower groups is claimed by the lower-order group, and that a ticket claimed in group 2 is not a primary for group 3.
	/// </summary>
	[Fact]
	public void Match_WithThreeGroups_TheLowerOrderGroupWinsAndAClaimedTicketIsNoPrimary()
	{
		// Arrange
		TicketMatchGroup[] groups =
		[
			Group("g1", ("P", "a")),
			Group("g2", ("Q", "a")),
			Group("g3", ("R", "a")),
		];

		// Act
		TicketMatchResult result = Match(groups, TicketDedupScope.CrossGroup);

		// Assert: Q is a duplicate of P, so R is compared with P only and is a duplicate of P, not of Q.
		Assert.Equal(["g1:P>g2:Q", "g1:P>g3:R"], Lines(result));
		Assert.Equal(["P"], result.Primaries.Keys);
	}

	/// <summary>
	/// Verifies that, of two primaries that both match, the one in the lower-order group claims the ticket.
	/// </summary>
	[Fact]
	public void Match_WithTwoMatchingPrimariesInDifferentGroups_TheLowerOrderGroupClaimsIt()
	{
		// Arrange: neither primary contains the other, and "alpha" is contained in both.
		TicketMatchGroup[] groups =
		[
			Group("g1", ("P", "alpha beta")),
			Group("g2", ("Q", "beta alpha")),
			Group("g3", ("R", "alpha")),
		];

		// Act
		TicketMatchResult result = Match(groups, TicketDedupScope.CrossGroup, TicketTestData.CONTAINED_TITLE_RULE);

		// Assert
		Assert.Equal(["g1:P>g3:R"], Lines(result));
		Assert.Equal(["P", "Q"], result.Primaries.Keys);
		Assert.Equal([1, 1, 0], result.PrimaryCounts);
	}

	/// <summary>
	/// Verifies that the result lists the groups in the order they were given.
	/// </summary>
	[Fact]
	public void Match_Reports_InTheOrderOfTheGroups()
	{
		// Arrange
		TicketMatchGroup[] groups =
		[
			Group("zeta", ("A", "x"), ("B", "x")),
			Group("alpha", ("C", "y"), ("D", "y")),
		];

		// Act
		TicketMatchResult result = Match(groups, TicketDedupScope.All);

		// Assert
		Assert.Equal(["zeta", "alpha"], result.Duplicates.Keys);
	}

	#endregion
}
