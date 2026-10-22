// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Workflow.Planning;

/// <summary>
/// Unit tests for <see cref="TicketDuplicateMatcher"/>, the pure algorithm that finds duplicates among the tickets of ordered assignment groups.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TicketDuplicateMatcherTests
{
	private const long ENOUGH = 1_000_000;

	private static TicketMatchEntry Ticket(string group, string number, string? title, string bucket = "", string? recordId = null)
	{
		Dictionary<string, string?> row = new()
		{
			["number"] = number,
			["short_description"] = title,
			["cmdb_ci.name"] = title,
		};
		TicketRecordV1 record = new(number, recordId ?? "sys-" + number, group);
		return new TicketMatchEntry(record, TicketRuleData.CreateTicket(["short_description", "cmdb_ci.name"], row, null), bucket);
	}

	private static TicketMatchGroup Group(string name, params (string Number, string? Title)[] tickets)
		=> new(name, [.. tickets.Select(ticket => Ticket(name, ticket.Number, ticket.Title))]);

	private static Func<JsonObject, bool> Rule(string json)
	{
		Assert.True(TicketComparisonRule.TryCreate(json, JsonLogicEngine.Default, out TicketComparisonRule? rule, out string? error), error);
		return rule.Evaluate;
	}

	private static TicketMatchResult Match(IReadOnlyList<TicketMatchGroup> groups, TicketDedupScope scope, string rule = TicketTestData.EQUAL_TITLES_RULE, long budget = ENOUGH)
		=> TicketDuplicateMatcher.Match(groups, scope, budget, Rule(rule));

	private static List<string> Lines(TicketMatchResult result) => TicketTestData.Flatten(result.Duplicates);

	#region One group

	/// <summary>
	/// Verifies that within one group the older ticket is the primary and the newer equal one its duplicate, and that a ticket that matches nothing is not reported.
	/// </summary>
	[Fact]
	public void Match_WithinOneGroup_ReportsTheNewerEqualTicketAsTheDuplicate()
	{
		// Arrange
		TicketMatchGroup group = Group("g1", ("A", "disk full"), ("B", "disk full"), ("C", "cpu high"));

		// Act
		TicketMatchResult result = Match([group], TicketDedupScope.WithinGroup);

		// Assert
		Assert.Equal(["g1:A>g1:B"], Lines(result));
		Assert.Equal(["A"], result.Primaries.Keys);
		Assert.False(result.Truncated);
	}

	/// <summary>
	/// Verifies that three equal tickets give two duplicates of the first one: a claimed ticket never becomes a primary, so there are no chains.
	/// </summary>
	[Fact]
	public void Match_WithThreeEqualTickets_BothAreDuplicatesOfTheFirst()
	{
		// Arrange
		TicketMatchGroup group = Group("g1", ("A", "x"), ("B", "x"), ("C", "x"));

		// Act
		TicketMatchResult result = Match([group], TicketDedupScope.WithinGroup);

		// Assert
		Assert.Equal(["g1:A>g1:B", "g1:A>g1:C"], Lines(result));
		Assert.Equal(["A"], result.Primaries.Keys);
	}

	/// <summary>
	/// Verifies that a ticket that matches two primaries is claimed by the first one only.
	/// </summary>
	[Fact]
	public void Match_WithATicketThatMatchesTwoPrimaries_IsClaimedByTheFirst()
	{
		// Arrange: neither primary contains the other, and "alpha" is contained in both.
		TicketMatchGroup group = Group("g1", ("A", "alpha beta"), ("B", "beta alpha"), ("C", "alpha"));

		// Act
		TicketMatchResult result = Match([group], TicketDedupScope.WithinGroup, TicketTestData.CONTAINED_TITLE_RULE);

		// Assert
		Assert.Equal(["g1:A>g1:C"], Lines(result));
	}

	/// <summary>
	/// Verifies that without any match nothing is reported.
	/// </summary>
	[Fact]
	public void Match_WithNoDuplicates_ReportsNothing()
	{
		// Act
		TicketMatchResult result = Match([Group("g1", ("A", "a"), ("B", "b"), ("C", "c"))], TicketDedupScope.WithinGroup);

		// Assert
		Assert.Empty(result.Duplicates);
		Assert.Empty(result.Primaries);
		Assert.Equal([0], result.PrimaryCounts);
		Assert.Equal([0], result.DuplicateCounts);
		Assert.Equal(3, result.Comparisons);
	}

	/// <summary>
	/// Verifies that no group, and a group with no tickets, are matched without a result.
	/// </summary>
	[Fact]
	public void Match_WithEmptyGroups_ReportsNothing()
	{
		// Act
		TicketMatchResult none = Match([], TicketDedupScope.WithinGroup);
		TicketMatchResult empty = Match([Group("g1"), Group("g2")], TicketDedupScope.All);

		// Assert
		Assert.Empty(none.Duplicates);
		Assert.Empty(empty.Duplicates);
		Assert.Equal(0, empty.Comparisons);
	}

	#endregion

	#region Scope

	private static TicketMatchGroup[] TwoGroups() =>
	[
		Group("g1", ("P1", "a")),
		Group("g2", ("D1", "a"), ("D2", "b"), ("D3", "b")),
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
		Assert.Equal(["g1:P1>g2:D1"], Lines(result));
		Assert.Equal(["P1", "D2", "D3"], result.Primaries.Keys);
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
		Assert.Equal(["g1:P1>g2:D1", "g2:D2>g2:D3"], Lines(result));
		Assert.Equal(["P1", "D2"], result.Primaries.Keys);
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
		Assert.Equal(["g2:D2>g2:D3"], Lines(result));
		Assert.DoesNotContain("g1", result.Duplicates.Keys);
		Assert.Equal(["D2"], result.Primaries.Keys);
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

	#region Identity, buckets and budget

	/// <summary>
	/// Verifies that two entries with the same record identifier are one ticket and are never compared, nor reported against each other.
	/// </summary>
	[Fact]
	public void Match_WithTheSameRecordTwice_DoesNotCompareATicketWithItself()
	{
		// Arrange
		TicketMatchGroup group = new("g1", [Ticket("g1", "A", "x", recordId: "same"), Ticket("g1", "A2", "x", recordId: "same")]);

		// Act
		TicketMatchResult result = Match([group], TicketDedupScope.WithinGroup);

		// Assert
		Assert.Empty(result.Duplicates);
		Assert.Equal(0, result.Comparisons);
	}

	/// <summary>
	/// Verifies that tickets in different buckets are never compared, even when they are equal, and that this cuts the number of evaluations.
	/// </summary>
	[Fact]
	public void Match_WithBuckets_ComparesOnlyTicketsOfTheSameBucket()
	{
		// Arrange
		TicketMatchGroup group = new("g1",
		[
			Ticket("g1", "A", "x", bucket: "one"),
			Ticket("g1", "B", "x", bucket: "two"),
			Ticket("g1", "C", "x", bucket: "one"),
			Ticket("g1", "D", "x", bucket: "two"),
		]);
		int evaluations = 0;
		Func<JsonObject, bool> rule = Rule(TicketTestData.EQUAL_TITLES_RULE);

		// Act
		TicketMatchResult result = TicketDuplicateMatcher.Match([group], TicketDedupScope.WithinGroup, ENOUGH, pair =>
		{
			evaluations++;
			return rule(pair);
		}, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["g1:A>g1:C", "g1:B>g1:D"], Lines(result));
		Assert.Equal(2, evaluations);
		Assert.Equal(2, result.Comparisons);
	}

	/// <summary>
	/// Verifies that the matcher stops at the comparison budget, reports the result as truncated, and keeps what it found so far.
	/// </summary>
	[Fact]
	public void Match_AtTheBudget_StopsAndReportsTruncation()
	{
		// Arrange: five different tickets need 10 comparisons.
		TicketMatchGroup group = Group("g1", ("A", "1"), ("B", "2"), ("C", "3"), ("D", "4"), ("E", "5"));

		// Act
		TicketMatchResult result = Match([group], TicketDedupScope.WithinGroup, budget: 3);

		// Assert
		Assert.True(result.Truncated);
		Assert.Equal(3, result.Comparisons);
	}

	/// <summary>
	/// Verifies that a budget exactly as large as the work is not reported as truncated.
	/// </summary>
	[Fact]
	public void Match_WithABudgetEqualToTheWork_IsNotTruncated()
	{
		// Arrange
		TicketMatchGroup group = Group("g1", ("A", "1"), ("B", "2"), ("C", "3"), ("D", "4"), ("E", "5"));

		// Act
		TicketMatchResult result = Match([group], TicketDedupScope.WithinGroup, budget: 10);

		// Assert
		Assert.False(result.Truncated);
		Assert.Equal(10, result.Comparisons);
	}

	/// <summary>
	/// Verifies that the duplicates found before the budget ran out are kept in the partial result.
	/// </summary>
	[Fact]
	public void Match_AtTheBudget_KeepsTheDuplicatesFoundSoFar()
	{
		// Arrange
		TicketMatchGroup group = Group("g1", ("A", "x"), ("B", "x"), ("C", "y"), ("D", "z"), ("E", "w"));

		// Act
		TicketMatchResult result = Match([group], TicketDedupScope.WithinGroup, budget: 2);

		// Assert
		Assert.True(result.Truncated);
		Assert.Equal(["g1:A>g1:B"], Lines(result));
	}

	#endregion

	#region Rule failures and node reuse

	/// <summary>
	/// Verifies that a rule that cannot be evaluated for a pair fails the run with the numbers of both tickets, and that no ticket keeps a parent.
	/// </summary>
	[Fact]
	public void Match_WhenTheRuleCannotBeEvaluated_ThrowsWithBothTicketNumbers()
	{
		// Arrange
		TicketMatchEntry first = Ticket("g1", "INC1", "x");
		TicketMatchEntry second = Ticket("g1", "INC2", "x");
		TicketMatchGroup group = new("g1", [first, second]);

		// Act
		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
			() => TicketDuplicateMatcher.Match([group], TicketDedupScope.WithinGroup, ENOUGH, _ => throw new JsonLogicException("input is null"), TestContext.Current.CancellationToken));

		// Assert
		Assert.Contains("INC1", exception.Message, StringComparison.Ordinal);
		Assert.Contains("INC2", exception.Message, StringComparison.Ordinal);
		Assert.Contains("input is null", exception.Message, StringComparison.Ordinal);
		Assert.Null(first.Node.Parent);
		Assert.Null(second.Node.Parent);
	}

	/// <summary>
	/// Verifies that the tickets have no parent after a run, so the same entries can be matched again with the same result.
	/// </summary>
	[Fact]
	public void Match_Twice_GivesTheSameResultAndLeavesNoParents()
	{
		// Arrange
		TicketMatchGroup[] groups = TwoGroups();

		// Act
		TicketMatchResult first = Match(groups, TicketDedupScope.All);
		TicketMatchResult second = Match(groups, TicketDedupScope.All);

		// Assert
		Assert.Equal(Lines(first), Lines(second));
		Assert.All(groups.SelectMany(static group => group.Tickets), static ticket => Assert.Null(ticket.Node.Parent));
	}

	/// <summary>
	/// Verifies that a rule can read a dotted field as a path.
	/// </summary>
	[Fact]
	public void Match_WithADottedField_ReadsItAsAPath()
	{
		// Arrange
		const string rule = """{"==":[{"var":"primary.cmdb_ci.name"},{"var":"candidate.cmdb_ci.name"}]}""";
		TicketMatchGroup group = Group("g1", ("A", "db01"), ("B", "db01"), ("C", "web01"));

		// Act
		TicketMatchResult result = Match([group], TicketDedupScope.WithinGroup, rule);

		// Assert
		Assert.Equal(["g1:A>g1:B"], Lines(result));
	}

	/// <summary>
	/// Verifies that the rule can read the groups of the pair.
	/// </summary>
	[Fact]
	public void Match_WithARuleThatReadsTheGroups_SeesTheGroupsOfThePair()
	{
		// Arrange
		const string rule = """{"and":[{"==":[{"var":"primaryGroup"},"g1"]},{"==":[{"var":"candidateGroup"},"g2"]}]}""";

		// Act
		TicketMatchResult result = Match(TwoGroups(), TicketDedupScope.All, rule);

		// Assert: only a ticket of g2 can match, and only against the primaries of g1.
		Assert.Equal(["g1:P1>g2:D1", "g1:P1>g2:D2", "g1:P1>g2:D3"], Lines(result));
	}

	/// <summary>
	/// Verifies that the custom regular expression operator works through the matcher.
	/// </summary>
	[Fact]
	public void Match_WithTheCustomRegexOperator_UsesIt()
	{
		// Arrange
		const string rule = """{"~=":[{"var":"candidate.short_description"},"^db\\d+"]}""";
		TicketMatchGroup group = Group("g1", ("A", "web01"), ("B", "DB01"), ("C", "app"));

		// Act
		TicketMatchResult result = Match([group], TicketDedupScope.WithinGroup, rule);

		// Assert
		Assert.Equal(["g1:A>g1:B"], Lines(result));
	}

	#endregion

	#region Cancellation

	/// <summary>
	/// Verifies that a token that is cancelled before the call stops the matching with an <see cref="OperationCanceledException"/> before the rule is evaluated for any pair, and leaves no ticket with a parent.
	/// </summary>
	[Fact]
	public void Match_WithACancelledToken_ThrowsBeforeEvaluatingAnyPair()
	{
		// Arrange
		TicketMatchGroup group = Group("g1", ("A", "x"), ("B", "x"), ("C", "y"));
		Func<JsonObject, bool> rule = Rule(TicketTestData.EQUAL_TITLES_RULE);
		int evaluations = 0;
		using CancellationTokenSource cancellation = new();
		cancellation.Cancel();

		// Act
		OperationCanceledException exception = Assert.Throws<OperationCanceledException>(() => TicketDuplicateMatcher.Match([group], TicketDedupScope.WithinGroup, ENOUGH, pair =>
		{
			evaluations++;
			return rule(pair);
		}, cancellation.Token));

		// Assert
		Assert.Equal(cancellation.Token, exception.CancellationToken);
		Assert.Equal(0, evaluations);
		Assert.All(group.Tickets, static ticket => Assert.Null(ticket.Node.Parent));
	}

	/// <summary>
	/// Verifies that a token that is cancelled while the rule is being evaluated stops the matching before the next pair: the cancellation is seen within one evaluation.
	/// </summary>
	[Fact]
	public void Match_WhenTheTokenIsCancelledDuringTheRun_StopsBeforeTheNextEvaluation()
	{
		// Arrange: five different tickets need 10 comparisons.
		TicketMatchGroup group = Group("g1", ("A", "1"), ("B", "2"), ("C", "3"), ("D", "4"), ("E", "5"));
		Func<JsonObject, bool> rule = Rule(TicketTestData.EQUAL_TITLES_RULE);
		int evaluations = 0;
		using CancellationTokenSource cancellation = new();

		// Act
		Assert.Throws<OperationCanceledException>(() => TicketDuplicateMatcher.Match([group], TicketDedupScope.WithinGroup, ENOUGH, pair =>
		{
			evaluations++;
			if (evaluations == 3)
			{
				cancellation.Cancel();
			}

			return rule(pair);
		}, cancellation.Token));

		// Assert
		Assert.Equal(3, evaluations);
		Assert.All(group.Tickets, static ticket => Assert.Null(ticket.Node.Parent));
	}

	/// <summary>
	/// Verifies that a cancelled token stops nothing when there is no pair to compare, because the token is checked before an evaluation and not before the run.
	/// </summary>
	[Fact]
	public void Match_WithACancelledTokenAndNothingToCompare_ReturnsAnEmptyResult()
	{
		// Arrange
		using CancellationTokenSource cancellation = new();
		cancellation.Cancel();

		// Act
		TicketMatchResult none = TicketDuplicateMatcher.Match([], TicketDedupScope.WithinGroup, ENOUGH, Rule(TicketTestData.EQUAL_TITLES_RULE), cancellation.Token);
		TicketMatchResult single = TicketDuplicateMatcher.Match([Group("g1", ("A", "x"))], TicketDedupScope.WithinGroup, ENOUGH, Rule(TicketTestData.EQUAL_TITLES_RULE), cancellation.Token);

		// Assert
		Assert.Empty(none.Duplicates);
		Assert.Empty(single.Duplicates);
		Assert.Equal(0, single.Comparisons);
	}

	/// <summary>
	/// Verifies that the default token, <see cref="CancellationToken.None"/> and a token that is never cancelled all give the result the matcher gave before it took a token.
	/// </summary>
	[Fact]
	public void Match_WithTheDefaultTokenOrOneThatIsNeverCancelled_KeepsTheResultOfTheTokenlessCall()
	{
		// Arrange
		TicketMatchGroup[] groups = TwoGroups();
		Func<JsonObject, bool> rule = Rule(TicketTestData.EQUAL_TITLES_RULE);
		using CancellationTokenSource cancellation = new();

		// Act: the helper calls the matcher without a token.
		TicketMatchResult tokenless = Match(groups, TicketDedupScope.All);
		TicketMatchResult none = TicketDuplicateMatcher.Match(groups, TicketDedupScope.All, ENOUGH, rule, CancellationToken.None);
		TicketMatchResult live = TicketDuplicateMatcher.Match(groups, TicketDedupScope.All, ENOUGH, rule, cancellation.Token);

		// Assert
		Assert.Equal(["g1:P1>g2:D1", "g2:D2>g2:D3"], Lines(tokenless));
		Assert.Equal(Lines(tokenless), Lines(none));
		Assert.Equal(Lines(tokenless), Lines(live));
		Assert.Equal(tokenless.Comparisons, none.Comparisons);
		Assert.Equal(tokenless.Comparisons, live.Comparisons);
	}

	#endregion
}
