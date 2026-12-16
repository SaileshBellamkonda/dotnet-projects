// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Workflow;

public sealed partial class TicketDedupStepsBaseTests
{
	#region Matching

	/// <summary>
	/// Verifies that duplicates within one group are found, with a summary of the group.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_WithOneGroup_FindsDuplicatesWithinIt()
	{
		// Arrange
		FakeTicketDedupSteps fake = Fake("g1", TicketTestData.Row("A", "disk full"), TicketTestData.Row("B", "disk full"), TicketTestData.Row("C", "cpu high"));

		// Act
		TicketDuplicateFindResultV1 result = await fake.FindDuplicatesV1Async(Find(), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["g1:A>g1:B"], TicketTestData.Flatten(result));
		TicketDedupGroupSummaryV1 summary = Assert.Single(result.Groups);
		Assert.Equal(("g1", 0, 3, false, 1, 1, 0), (summary.Group, summary.Order, summary.Fetched, summary.Truncated, summary.Primaries, summary.Duplicates, summary.Skipped));
		Assert.Equal(2, result.Comparisons);
		Assert.False(result.ComparisonsTruncated);
		Assert.False(result.IsTruncated());
	}

	/// <summary>
	/// Verifies that with several groups and no scope the default is cross-group: a duplicate of a lower group's ticket is found and two equal tickets of one group are not.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_WithTwoGroupsAndNoScope_IsCrossGroup()
	{
		// Arrange
		FakeTicketDedupSteps fake = new();
		fake.Add("g1", TicketTestData.Row("P1", "a"));
		fake.Add("g2", TicketTestData.Row("D1", "a"), TicketTestData.Row("D2", "b"), TicketTestData.Row("D3", "b"));

		// Act
		TicketDuplicateFindResultV1 byDefault = await fake.FindDuplicatesV1Async(Find(TicketTestData.EQUAL_TITLES_RULE, "g1", "g2"), TestContext.Current.CancellationToken);
		TicketDuplicateFindResultV1 all = await fake.FindDuplicatesV1Async(Find(TicketTestData.EQUAL_TITLES_RULE, "g1", "g2") with { Scope = TicketDedupScope.All }, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["g1:P1>g2:D1"], TicketTestData.Flatten(byDefault));
		Assert.Equal(["g1:P1>g2:D1", "g2:D2>g2:D3"], TicketTestData.Flatten(all));
		Assert.Equal(["P1", "D2", "D3"], byDefault.Primaries.Keys);
		Assert.Equal([1, 2], byDefault.Groups.Select(static group => group.Primaries));
		Assert.Equal(["P1", "D2"], all.Primaries.Keys);
		Assert.Equal([1, 1], all.Groups.Select(static group => group.Primaries));
	}

	/// <summary>
	/// Verifies that the listed primaries leave out a skipped ticket, a ticket beyond the group limit and the second copy of a ticket two groups return.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_AcrossGroups_ListsOnlyTheTicketsThatWereCompared()
	{
		// Arrange
		FakeTicketDedupSteps fake = new();
		fake.Add("g1", TicketTestData.Row("P", "a", "code: E1"), TicketTestData.Row("SKIPPED", "b"));
		fake.Add("g2", TicketTestData.Row("P", "a", "code: E1"), TicketTestData.Row("U", "c", "code: E2"), TicketTestData.Row("BEYOND", "d", "code: E3"));
		TicketDuplicateFindRequestV1 request = Find(TicketTestData.EQUAL_TITLES_RULE, "g1", "g2") with
		{
			MaxTicketsPerGroup = 2,
			DerivedFields = [new TicketDerivedFieldV1("code", "description", [new TicketTextStepV1(TicketTextOp.Extract) { Pattern = @"code:\s*(\w+)" }])],
		};

		// Act
		TicketDuplicateFindResultV1 result = await fake.FindDuplicatesV1Async(request, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["P", "U"], result.Primaries.Keys);
		Assert.Equal("g1", result.Primaries["P"].Group);
		Assert.Equal([1, 1], result.Groups.Select(static group => group.Primaries));
		Assert.Equal(1, result.Groups[0].Skipped);
		Assert.True(result.Groups[1].Truncated);
	}

	/// <summary>
	/// Verifies that the all scope with one group also lists the tickets that have no duplicates.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_WithOneGroupAndTheAllScope_ListsTheTicketsWithoutDuplicates()
	{
		// Arrange
		FakeTicketDedupSteps fake = Fake("g1", TicketTestData.Row("A", "x"), TicketTestData.Row("B", "x"), TicketTestData.Row("C", "y"));

		// Act
		TicketDuplicateFindResultV1 result = await fake.FindDuplicatesV1Async(Find() with { Scope = TicketDedupScope.All }, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["g1:A>g1:B"], TicketTestData.Flatten(result));
		Assert.Equal(["A", "C"], result.Primaries.Keys);
		Assert.Equal(2, Assert.Single(result.Groups).Primaries);
	}

	/// <summary>
	/// Verifies that a ticket that two groups both return is kept in the first group.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_WithATicketInTwoGroups_KeepsItInTheFirst()
	{
		// Arrange: Q is returned by both groups; it is a duplicate of P, and must not be compared with itself in g2.
		FakeTicketDedupSteps fake = new();
		fake.Add("g1", TicketTestData.Row("P", "a"), TicketTestData.Row("Q", "a"));
		fake.Add("g2", TicketTestData.Row("Q", "a"), TicketTestData.Row("R", "a"));

		// Act
		TicketDuplicateFindResultV1 result = await fake.FindDuplicatesV1Async(Find(TicketTestData.EQUAL_TITLES_RULE, "g1", "g2") with { Scope = TicketDedupScope.All }, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["g1:P>g1:Q", "g1:P>g2:R"], TicketTestData.Flatten(result));
		Assert.Equal(2, result.Groups[0].Fetched);
		Assert.Equal(2, result.Groups[1].Fetched);
	}

	/// <summary>
	/// Verifies that tickets whose exact-match field differs are never compared, even when the rule would match them.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_WithExactMatchFields_ComparesOnlyTicketsThatShareThem()
	{
		// Arrange
		Dictionary<string, string?> a = TicketTestData.Row("A", "x");
		Dictionary<string, string?> b = TicketTestData.Row("B", "x");
		Dictionary<string, string?> c = TicketTestData.Row("C", "x");
		a["cmdb_ci.sys_id"] = "ci1";
		b["cmdb_ci.sys_id"] = "ci2";
		c["cmdb_ci.sys_id"] = "ci1";
		FakeTicketDedupSteps fake = Fake("g1", a, b, c);

		// Act
		TicketDuplicateFindResultV1 result = await fake.FindDuplicatesV1Async(Find() with { ExactMatchFields = ["cmdb_ci.sys_id"] }, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["g1:A>g1:C"], TicketTestData.Flatten(result));
		Assert.Equal(1, result.Comparisons);
	}

	/// <summary>
	/// Verifies that a dotted field named in the comparison fields is readable by the rule as a path.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_WithADottedField_ReadsItAsAPath()
	{
		// Arrange
		Dictionary<string, string?> a = TicketTestData.Row("A", "x");
		Dictionary<string, string?> b = TicketTestData.Row("B", "y");
		Dictionary<string, string?> c = TicketTestData.Row("C", "z");
		a["cmdb_ci.name"] = "db01";
		b["cmdb_ci.name"] = "db01";
		c["cmdb_ci.name"] = "web01";
		FakeTicketDedupSteps fake = Fake("g1", a, b, c);
		const string rule = """{"==":[{"var":"primary.cmdb_ci.name"},{"var":"candidate.cmdb_ci.name"}]}""";

		// Act
		TicketDuplicateFindResultV1 result = await fake.FindDuplicatesV1Async(Find(rule), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["g1:A>g1:B"], TicketTestData.Flatten(result));
		Assert.Contains("cmdb_ci.name", fake.Queries[0].Fields);
	}

	/// <summary>
	/// Verifies that a field the rule reads is fetched even when it is not requested, so that a missing field does not read as null on both sides and match everything.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_FetchesTheFieldsTheRuleReads()
	{
		// Arrange: the fake returns every column it has, so the test pins the request, not the data.
		FakeTicketDedupSteps fake = Fake("g1", TicketTestData.Row("A", "x"), TicketTestData.Row("B", "x"));

		// Act
		TicketDuplicateFindResultV1 result = await fake.FindDuplicatesV1Async(Find(), TestContext.Current.CancellationToken);

		// Assert
		Assert.Contains("short_description", fake.Queries[0].Fields);
		Assert.Equal(["g1:A>g1:B"], TicketTestData.Flatten(result));
	}

	/// <summary>
	/// Verifies that a subclass can decide in its own way whether a pair is a duplicate.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_WithAnOverriddenDecision_UsesIt()
	{
		// Arrange
		FakeTicketDedupSteps fake = Fake("g1", TicketTestData.Row("A", "x"), TicketTestData.Row("B", "y"));
		fake.DuplicateOverride = static _ => true;

		// Act
		TicketDuplicateFindResultV1 result = await fake.FindDuplicatesV1Async(Find(), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["g1:A>g1:B"], TicketTestData.Flatten(result));
	}

	#endregion
}
