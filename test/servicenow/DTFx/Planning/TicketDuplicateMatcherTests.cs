// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.DTFx.Planning;

/// <summary>
/// Unit tests for <see cref="TicketDuplicateMatcher"/>, the pure algorithm that finds duplicates among the tickets of ordered assignment groups.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class TicketDuplicateMatcherTests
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

	private static TicketMatchGroup Group(string name, params IReadOnlyList<(string Number, string? Title)> tickets)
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
		});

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
			() => TicketDuplicateMatcher.Match([group], TicketDedupScope.WithinGroup, ENOUGH, _ => throw new JsonLogicException("input is null")));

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
		Assert.Equal(["g1:INC101>g2:INC201", "g1:INC101>g2:INC202", "g1:INC101>g2:INC203"], Lines(result));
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
}
