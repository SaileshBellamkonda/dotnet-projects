// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Workflow;

/// <summary>
/// Unit tests for <see cref="TicketDedupStepsBase"/>, through <see cref="FakeTicketDedupSteps"/>: what the find step fetches and returns, the three description scenarios
/// written both with the text operators and with derived fields, how the resolve step treats each ticket, and how both steps observe the <see cref="CancellationToken"/> they are given.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TicketDedupStepsBaseTests
{
	private static FakeTicketDedupSteps Fake(string group, params Dictionary<string, string?>[] rows)
	{
		FakeTicketDedupSteps fake = new();
		fake.Add(group, rows);
		return fake;
	}

	private static TicketDuplicateFindRequestV1 Find(string rule = TicketTestData.EQUAL_TITLES_RULE, params string[] groups)
		=> TicketTestData.Find(rule, groups);

	#region Fetching

	/// <summary>
	/// Verifies that the query asks for the requested fields, the fields the rule reads, the comparison and exact-match fields, the source of each derived field, and the product's own fields,
	/// each once, and passes the filter, the order and the limit plus one.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_BuildsTheQueryFromTheRequest()
	{
		// Arrange
		FakeTicketDedupSteps fake = Fake("g1");
		TicketDuplicateFindRequestV1 request = Find("""{"==":[{"var":"primary.short_description"},{"var":"candidate.state"}]}""") with
		{
			Fields = ["short_description", "priority"],
			ComparisonFields = ["urgency", "short_description"],
			ExactMatchFields = ["cmdb_ci.sys_id"],
			DerivedFields = [new TicketDerivedFieldV1("body", "description", [new TicketTextStepV1(TicketTextOp.Normalize)]) { SkipIfEmpty = false }],
			TicketFilter = "active=true",
			OrderBy = "opened_at",
			OrderDescending = true,
			UseDisplayValues = true,
			MaxTicketsPerGroup = 100,
		};

		// Act
		await fake.FindDuplicatesV1Async(request, TestContext.Current.CancellationToken);

		// Assert
		TicketQuery query = Assert.Single(fake.Queries);
		Assert.Equal(["cmdb_ci.sys_id", "description", "number", "opened_at", "priority", "short_description", "state", "sys_id", "urgency"], query.Fields.Order(StringComparer.Ordinal));
		Assert.Equal(query.Fields.Count, query.Fields.Distinct().Count());
		Assert.Equal("incident", query.TicketType);
		Assert.Equal("g1", query.AssignmentGroup);
		Assert.Equal("active=true", query.Filter);
		Assert.Equal("opened_at", query.OrderBy);
		Assert.True(query.OrderDescending);
		Assert.True(query.UseDisplayValues);
		Assert.Equal(101, query.Limit);
	}

	/// <summary>
	/// Verifies that the product's default order field is used when the request names none, and that each group is queried once, in order.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_QueriesEachGroupOnceInOrderWithTheDefaultOrder()
	{
		// Arrange
		FakeTicketDedupSteps fake = new();

		// Act
		await fake.FindDuplicatesV1Async(Find(TicketTestData.EQUAL_TITLES_RULE, "second", "first"), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["second", "first"], fake.Queries.Select(static query => query.AssignmentGroup));
		Assert.All(fake.Queries, static query => Assert.Equal("sys_created_on", query.OrderBy));
		Assert.All(fake.Queries, static query => Assert.False(query.OrderDescending));
	}

	/// <summary>
	/// Verifies that the result carries the requested fields only, plus the identifiers and the group, and neither the fields fetched for the rule nor the derived values.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_ReturnsOnlyTheRequestedFields()
	{
		// Arrange
		Dictionary<string, string?> first = TicketTestData.Row("A", "disk full", "Error code: E42");
		Dictionary<string, string?> second = TicketTestData.Row("B", "disk full", "Error code: E42");
		first["priority"] = "1";
		second["priority"] = "2";
		FakeTicketDedupSteps fake = Fake("g1", first, second);
		TicketDuplicateFindRequestV1 request = Find() with
		{
			Fields = ["priority"],
			DerivedFields = [new TicketDerivedFieldV1("code", "description", [new TicketTextStepV1(TicketTextOp.Extract) { Pattern = @"code:\s*(\w+)" }])],
		};

		// Act
		TicketDuplicateFindResultV1 result = await fake.FindDuplicatesV1Async(request, TestContext.Current.CancellationToken);

		// Assert
		TicketRecordV1 primary = result.Primaries["A"];
		TicketRecordV1 duplicate = result.Duplicates["g1"]["A"]["g1"].Single();
		Assert.Equal(("A", "sys-A", "g1"), (primary.Id, primary.RecordId, primary.Group));
		Assert.Equal(("B", "sys-B", "g1"), (duplicate.Id, duplicate.RecordId, duplicate.Group));
		Assert.Equal("1", Assert.Single(primary.Fields).Value);
		Assert.Equal(["priority"], primary.Fields.Keys);
		Assert.Equal("2", duplicate.Fields["priority"]);
	}

	/// <summary>
	/// Verifies that a requested field the product did not return is reported as null instead of being left out.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_ReportsAMissingRequestedFieldAsNull()
	{
		// Arrange
		FakeTicketDedupSteps fake = Fake("g1", TicketTestData.Row("A", "x"), TicketTestData.Row("B", "x"));

		// Act
		TicketDuplicateFindResultV1 result = await fake.FindDuplicatesV1Async(Find() with { Fields = ["priority"] }, TestContext.Current.CancellationToken);

		// Assert
		Assert.True(result.Primaries["A"].Fields.ContainsKey("priority"));
		Assert.Null(result.Primaries["A"].Fields["priority"]);
	}

	#endregion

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

	#region Truncation and budget

	/// <summary>
	/// Verifies that a group that holds more than the limit is read up to the limit, reported as truncated, and makes the whole find partial.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_WithAGroupOverTheLimit_ReportsTruncation()
	{
		// Arrange
		FakeTicketDedupSteps fake = Fake("g1", TicketTestData.Row("A", "x"), TicketTestData.Row("B", "x"), TicketTestData.Row("C", "x"));

		// Act
		TicketDuplicateFindResultV1 result = await fake.FindDuplicatesV1Async(Find() with { MaxTicketsPerGroup = 2 }, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(3, fake.Queries[0].Limit);
		TicketDedupGroupSummaryV1 summary = Assert.Single(result.Groups);
		Assert.True(summary.Truncated);
		Assert.Equal(2, summary.Fetched);
		Assert.True(result.IsTruncated());
		Assert.Equal(["g1:A>g1:B"], TicketTestData.Flatten(result));
	}

	/// <summary>
	/// Verifies that a group with exactly the limit is not reported as truncated.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_WithAGroupAtTheLimit_IsNotTruncated()
	{
		// Arrange
		FakeTicketDedupSteps fake = Fake("g1", TicketTestData.Row("A", "x"), TicketTestData.Row("B", "x"));

		// Act
		TicketDuplicateFindResultV1 result = await fake.FindDuplicatesV1Async(Find() with { MaxTicketsPerGroup = 2 }, TestContext.Current.CancellationToken);

		// Assert
		Assert.False(result.Groups[0].Truncated);
		Assert.False(result.IsTruncated());
	}

	/// <summary>
	/// Verifies that a rule that applies a regular expression stops at the lower ceiling, and reports the result as partial.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_WithATextRuleOverTheCeiling_StopsAndReportsTruncation()
	{
		// Arrange: 700 tickets that share their exact-match field need 244,650 comparisons, and the ceiling for a text rule is 200,000.
		FakeTicketDedupSteps fake = new();
		fake.Add("g1", [.. Enumerable.Range(0, 700).Select(static index =>
		{
			Dictionary<string, string?> row = TicketTestData.Row("INC" + index.ToString(CultureInfo.InvariantCulture), "t" + index.ToString(CultureInfo.InvariantCulture));
			row["cmdb_ci.sys_id"] = "same";
			return row;
		})]);
		TicketDuplicateFindRequestV1 request = Find("""{"~=":[{"var":"candidate.short_description"},"^zzz"]}""") with { MaxTicketsPerGroup = 700, ExactMatchFields = ["cmdb_ci.sys_id"] };

		// Act
		TicketDuplicateFindResultV1 result = await fake.FindDuplicatesV1Async(request, TestContext.Current.CancellationToken);

		// Assert
		Assert.True(result.ComparisonsTruncated);
		Assert.True(result.IsTruncated());
		Assert.Equal(ServiceNowWorkflowConstants.MAX_COMPARISONS_TEXT_RULES, result.Comparisons);
		Assert.Empty(result.Duplicates);
	}

	#endregion

	#region Derived fields and the description scenarios

	/// <summary>
	/// Verifies that a ticket whose derived value is empty is left out of the matching, counted as skipped, and never reported.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_WithAnEmptyDerivedValue_SkipsTheTicket()
	{
		// Arrange
		FakeTicketDedupSteps fake = Fake(
			"g1",
			TicketTestData.Row("A", "x", "Error code: E42"),
			TicketTestData.Row("B", "x", "no code"),
			TicketTestData.Row("C", "x", "nothing either"),
			TicketTestData.Row("D", "x", "Error code: E42"));
		TicketDuplicateFindRequestV1 request = Find("""{"==":[{"var":"primary.derived.code"},{"var":"candidate.derived.code"}]}""") with
		{
			DerivedFields = [new TicketDerivedFieldV1("code", "description", [new TicketTextStepV1(TicketTextOp.Extract) { Pattern = @"Error code:\s*(\w+)" }])],
		};

		// Act
		TicketDuplicateFindResultV1 result = await fake.FindDuplicatesV1Async(request, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["g1:A>g1:D"], TicketTestData.Flatten(result));
		TicketDedupGroupSummaryV1 summary = Assert.Single(result.Groups);
		Assert.Equal(4, summary.Fetched);
		Assert.Equal(2, summary.Skipped);
	}

	/// <summary>
	/// Verifies that without skipping, two empty derived values are equal and match: the hazard that the default of skipping exists to prevent.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_WithoutSkipping_TwoEmptyDerivedValuesMatch()
	{
		// Arrange
		FakeTicketDedupSteps fake = Fake("g1", TicketTestData.Row("B", "x", "no code"), TicketTestData.Row("C", "y", "nothing either"));
		TicketDuplicateFindRequestV1 request = Find("""{"==":[{"var":"primary.derived.code"},{"var":"candidate.derived.code"}]}""") with
		{
			DerivedFields = [new TicketDerivedFieldV1("code", "description", [new TicketTextStepV1(TicketTextOp.Extract) { Pattern = @"Error code:\s*(\w+)" }]) { SkipIfEmpty = false }],
		};

		// Act
		TicketDuplicateFindResultV1 result = await fake.FindDuplicatesV1Async(request, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["g1:B>g1:C"], TicketTestData.Flatten(result));
	}

	private static string ExcludeSignature(string variable)
		=> $$"""{"excludeLines":[{"excludeLines":[{"var":"{{variable}}"},"startsWith","Sent from"]},"startsWith","Regards"]}""";

	private static string IncludeErrorLines(string variable)
		=> $$"""{"includeLines":[{"var":"{{variable}}"},"contains","error code"]}""";

	private static string ExtractCode(string variable)
		=> $$"""{"extract":[{"var":"{{variable}}"},"Error code:\\s*(\\w+)"]}""";

	private static string EqualAndNotEmpty(string primary, string candidate)
		=> $$"""{"and":[{"!!":[{{primary}}]},{"==":[{{primary}},{{candidate}}]}]}""";

	private static TicketDerivedFieldV1 Derived(string name, params TicketTextStepV1[] steps) => new(name, "description", steps);

	private static async Task<List<string>> FindAsync(FakeTicketDedupSteps fake, TicketDuplicateFindRequestV1 request)
		=> TicketTestData.Flatten(await fake.FindDuplicatesV1Async(request, TestContext.Current.CancellationToken));

	/// <summary>
	/// Scenario 1, exclude lines: two tickets whose descriptions differ only in the signature line are duplicates, written as nested text operators and as a derived field, with the same result.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_ExcludingSignatureLines_GivesTheSameResultWithOperatorsAndDerivedFields()
	{
		// Arrange
		FakeTicketDedupSteps fake = Fake(
			"g1",
			TicketTestData.Row("A", "x", "Disk full on db01\nSent from my iPhone"),
			TicketTestData.Row("B", "x", "Disk full on db01\nRegards, Bob"),
			TicketTestData.Row("C", "x", "Disk full on web01\nSent from my iPhone"));
		TicketDuplicateFindRequestV1 operators = Find($$"""{"==":[{{ExcludeSignature("primary.description")}},{{ExcludeSignature("candidate.description")}}]}""");
		TicketDuplicateFindRequestV1 derived = Find("""{"==":[{"var":"primary.derived.body"},{"var":"candidate.derived.body"}]}""") with
		{
			DerivedFields =
			[
				Derived(
					"body",
					new TicketTextStepV1(TicketTextOp.ExcludeLines) { Mode = TicketLineMatchMode.StartsWith, Pattern = "Sent from" },
					new TicketTextStepV1(TicketTextOp.ExcludeLines) { Mode = TicketLineMatchMode.StartsWith, Pattern = "Regards" }),
			],
		};

		// Act
		List<string> withOperators = await FindAsync(fake, operators);
		List<string> withDerived = await FindAsync(fake, derived);

		// Assert
		Assert.Equal(["g1:A>g1:B"], withOperators);
		Assert.Equal(withOperators, withDerived);
	}

	/// <summary>
	/// Scenario 1 again with a regular expression instead of a prefix, in both forms.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_ExcludingLinesByRegex_GivesTheSameResultWithOperatorsAndDerivedFields()
	{
		// Arrange
		FakeTicketDedupSteps fake = Fake(
			"g1",
			TicketTestData.Row("A", "x", "Disk full on db01\nSent from my iPhone"),
			TicketTestData.Row("B", "x", "Disk full on db01\n  Regards, Bob"),
			TicketTestData.Row("C", "x", "Disk full on web01\nSent from my iPhone"));
		static string Strip(string variable) => $$"""{"excludeLines":[{"var":"{{variable}}"},"regex","^\\s*(Sent from|Regards)"]}""";
		TicketDuplicateFindRequestV1 operators = Find($$"""{"==":[{{Strip("primary.description")}},{{Strip("candidate.description")}}]}""");
		TicketDuplicateFindRequestV1 derived = Find("""{"==":[{"var":"primary.derived.body"},{"var":"candidate.derived.body"}]}""") with
		{
			DerivedFields = [Derived("body", new TicketTextStepV1(TicketTextOp.ExcludeLines) { Mode = TicketLineMatchMode.Regex, Pattern = @"^\s*(Sent from|Regards)" })],
		};

		// Act
		List<string> withOperators = await FindAsync(fake, operators);
		List<string> withDerived = await FindAsync(fake, derived);

		// Assert
		Assert.Equal(["g1:A>g1:B"], withOperators);
		Assert.Equal(withOperators, withDerived);
	}

	/// <summary>
	/// Scenario 2, include lines: only the lines that contain a phrase are compared, in both forms. Tickets with no such line match nothing: the operator rule guards the empty text and
	/// the derived field skips the ticket, which is how the two forms agree.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_IncludingLines_GivesTheSameResultWithOperatorsAndDerivedFields()
	{
		// Arrange
		FakeTicketDedupSteps fake = Fake(
			"g1",
			TicketTestData.Row("A", "x", "hello\nError code: E42\nbye"),
			TicketTestData.Row("B", "x", "other text\nError code: E42\nsignature"),
			TicketTestData.Row("C", "x", "x\nError code: E99"),
			TicketTestData.Row("D", "x", "nothing relevant"),
			TicketTestData.Row("E", "x", "also nothing"));
		TicketDuplicateFindRequestV1 operators = Find(EqualAndNotEmpty(IncludeErrorLines("primary.description"), IncludeErrorLines("candidate.description")));
		TicketDuplicateFindRequestV1 derived = Find("""{"==":[{"var":"primary.derived.errors"},{"var":"candidate.derived.errors"}]}""") with
		{
			DerivedFields = [Derived("errors", new TicketTextStepV1(TicketTextOp.IncludeLines) { Mode = TicketLineMatchMode.Contains, Pattern = "error code" })],
		};

		// Act
		List<string> withOperators = await FindAsync(fake, operators);
		TicketDuplicateFindResultV1 derivedResult = await fake.FindDuplicatesV1Async(derived, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["g1:A>g1:B"], withOperators);
		Assert.Equal(withOperators, TicketTestData.Flatten(derivedResult));
		Assert.Equal(2, derivedResult.Groups[0].Skipped);
	}

	/// <summary>
	/// Scenario 3, extract data: tickets that report the same error code are duplicates whatever the rest of the description says, in both forms.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_ExtractingAnErrorCode_GivesTheSameResultWithOperatorsAndDerivedFields()
	{
		// Arrange
		FakeTicketDedupSteps fake = Fake(
			"g1",
			TicketTestData.Row("A", "x", "Server down. Error code: E42 at 10:00"),
			TicketTestData.Row("B", "y", "Disk issue, error CODE:E42 reported"),
			TicketTestData.Row("C", "z", "Error code: E99"),
			TicketTestData.Row("D", "w", "no code here"));
		TicketDuplicateFindRequestV1 operators = Find(EqualAndNotEmpty(ExtractCode("primary.description"), ExtractCode("candidate.description")));
		TicketDuplicateFindRequestV1 derived = Find("""{"==":[{"var":"primary.derived.code"},{"var":"candidate.derived.code"}]}""") with
		{
			DerivedFields = [Derived("code", new TicketTextStepV1(TicketTextOp.Extract) { Pattern = @"Error code:\s*(\w+)" })],
		};

		// Act
		List<string> withOperators = await FindAsync(fake, operators);
		List<string> withDerived = await FindAsync(fake, derived);

		// Assert
		Assert.Equal(["g1:A>g1:B"], withOperators);
		Assert.Equal(withOperators, withDerived);
	}

	/// <summary>
	/// Verifies that a derived field and an operator can be mixed in one rule.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_MixingADerivedFieldAndAnOperator_Works()
	{
		// Arrange
		FakeTicketDedupSteps fake = Fake(
			"g1",
			TicketTestData.Row("A", "x", "Error code: E42\nSent from my iPhone"),
			TicketTestData.Row("B", "x", "ERROR CODE: E42"),
			TicketTestData.Row("C", "x", "Error code: E99"));
		const string rule = """{"==":[{"toUpperCase":[{"var":"primary.derived.code"}]},{"toUpperCase":[{"var":"candidate.derived.code"}]}]}""";
		TicketDuplicateFindRequestV1 request = Find(rule) with { DerivedFields = [Derived("code", new TicketTextStepV1(TicketTextOp.Extract) { Pattern = @"code:\s*(\w+)" })] };

		// Act
		List<string> lines = await FindAsync(fake, request);

		// Assert
		Assert.Equal(["g1:A>g1:B"], lines);
	}

	#endregion

	#region Find failures

	/// <summary>
	/// Verifies that an invalid request throws before the product is queried.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_WithAnInvalidRequest_ThrowsBeforeAnyQuery()
	{
		// Arrange
		FakeTicketDedupSteps fake = Fake("g1", TicketTestData.Row("A", "x"));

		// Act
		ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(() => fake.FindDuplicatesV1Async(Find("""{"bogus":[1]}"""), TestContext.Current.CancellationToken));
		ArgumentException missing = await Assert.ThrowsAsync<ArgumentException>(() => fake.FindDuplicatesV1Async(Find() with { ComparisonRule = null! }, TestContext.Current.CancellationToken));

		// Assert
		Assert.Contains("comparison rule", exception.Message, StringComparison.Ordinal);
		Assert.Contains("A comparison rule is required.", missing.Message, StringComparison.Ordinal);
		Assert.Empty(fake.Queries);
		await Assert.ThrowsAsync<ArgumentNullException>(() => fake.FindDuplicatesV1Async(null!, TestContext.Current.CancellationToken));
	}

	/// <summary>
	/// Verifies that an invalid find request throws one argument exception that names every problem, joined as <see cref="TicketDedupValidation.Join"/> does, before the product is queried.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_WithSeveralProblems_ThrowsWithAllOfThem()
	{
		// Arrange
		FakeTicketDedupSteps fake = Fake("g1", TicketTestData.Row("A", "x"));
		TicketDuplicateFindRequestV1 request = Find() with { MaxTicketsPerGroup = 0, TicketFilter = "a\nb" };

		// Act
		ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(() => fake.FindDuplicatesV1Async(request, TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal("request", exception.ParamName);
		Assert.Contains(TicketDedupValidation.Join(TicketDedupValidation.ValidateFindRequestAll(request)), exception.Message, StringComparison.Ordinal);
		Assert.Contains("MaxTicketsPerGroup must be between 1 and 5000.; The ticket filter must not contain control characters", exception.Message, StringComparison.Ordinal);
		Assert.Empty(fake.Queries);
	}

	/// <summary>
	/// Verifies that an invalid resolve request throws one argument exception that names every problem, before any ticket is updated.
	/// </summary>
	[Fact]
	public async Task ResolveDuplicatesV1Async_WithSeveralProblems_ThrowsWithAllOfThem()
	{
		// Arrange
		FakeTicketDedupSteps fake = new();
		TicketDuplicateResolveRequestV1 request = ResolveRequest(("INC2", "INC1")) with { TicketType = " ", Resolution = new TicketResolutionV1(new Dictionary<string, string>()) };

		// Act
		ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(() => fake.ResolveDuplicatesV1Async(request, TestContext.Current.CancellationToken));

		// Assert
		Assert.Contains("The ticket type is required.; ", exception.Message, StringComparison.Ordinal);
		Assert.Contains("A resolution is required unless DryRun is set", exception.Message, StringComparison.Ordinal);
		Assert.Empty(fake.Resolved);
	}

	/// <summary>
	/// Verifies that a failure of the product's query propagates, so the find step fails and the workflow reports it.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_WhenTheQueryFails_PropagatesTheFailure()
	{
		// Arrange
		FakeTicketDedupSteps fake = Fake("g1");
		fake.QueryFailure = new HttpRequestException("503");

		// Act and assert
		await Assert.ThrowsAsync<HttpRequestException>(() => fake.FindDuplicatesV1Async(Find(), TestContext.Current.CancellationToken));
	}

	/// <summary>
	/// Verifies that a ticket without an identifier, which the product must always return, fails the find instead of being dropped.
	/// </summary>
	/// <param name="field">The field that is missing.</param>
	[Theory]
	[InlineData("number")]
	[InlineData("sys_id")]
	public async Task FindDuplicatesV1Async_WithATicketWithoutAnIdentifier_Throws(string field)
	{
		// Arrange
		Dictionary<string, string?> row = TicketTestData.Row("A", "x");
		row[field] = null;
		FakeTicketDedupSteps fake = Fake("g1", row);

		// Act
		InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(() => fake.FindDuplicatesV1Async(Find(), TestContext.Current.CancellationToken));

		// Assert
		Assert.Contains(field, exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a rule that cannot be evaluated for a pair fails the find and names both tickets.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_WhenTheRuleCannotBeEvaluated_NamesTheTickets()
	{
		// Arrange: the regular expression operator throws on a null input.
		FakeTicketDedupSteps fake = Fake("g1", TicketTestData.Row("INC1", "x", null), TicketTestData.Row("INC2", "x", "y"));
		TicketDuplicateFindRequestV1 request = Find("""{"~=":[{"var":"primary.description"},"y"]}""");

		// Act
		InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(() => fake.FindDuplicatesV1Async(request, TestContext.Current.CancellationToken));

		// Assert
		Assert.Contains("INC1", exception.Message, StringComparison.Ordinal);
		Assert.Contains("INC2", exception.Message, StringComparison.Ordinal);
	}

	#endregion

	#region Resolving

	private static TicketDuplicateResolveRequestV1 ResolveRequest(params (string Duplicate, string Primary)[] pairs)
		=> new(
			"incident",
			[.. pairs.Select(static pair => new TicketDuplicateResolveItemV1(TicketTestData.Record("g2", pair.Duplicate), TicketTestData.Record("g1", pair.Primary)))],
			new TicketResolutionV1(new Dictionary<string, string>
			{
				["state"] = "7",
				["close_notes"] = "Duplicate of {primary.id} ({primary.recordId}) in {primary.group}; this is {duplicate.id} in {duplicate.group}",
			}));

	/// <summary>
	/// Verifies that each duplicate is updated in order with the placeholders expanded, and that the outcomes name the duplicate and its primary.
	/// </summary>
	[Fact]
	public async Task ResolveDuplicatesV1Async_UpdatesEachDuplicateWithTheExpandedFields()
	{
		// Arrange
		FakeTicketDedupSteps fake = new();

		// Act
		TicketDuplicateResolveResultV1 result = await fake.ResolveDuplicatesV1Async(ResolveRequest(("INC2", "INC1"), ("INC3", "INC1")), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["INC2", "INC3"], fake.Resolved.Select(static call => call.Item.Duplicate.Id));
		Assert.All(fake.Resolved, static call => Assert.Equal("incident", call.TicketType));
		Assert.Equal("7", fake.Resolved[0].Fields["state"]);
		Assert.Equal("Duplicate of INC1 (sys-INC1) in g1; this is INC2 in g2", fake.Resolved[0].Fields["close_notes"]);
		Assert.Equal(2, result.Outcomes.Count);
		Assert.Equal(("INC2", "g2", "INC1", TicketResolveStatus.Resolved), (result.Outcomes[0].Id, result.Outcomes[0].Group, result.Outcomes[0].PrimaryId, result.Outcomes[0].Status));
		Assert.All(result.Outcomes, static outcome => Assert.Null(outcome.Error));
	}

	/// <summary>
	/// Verifies that a failure for one ticket is recorded for it alone and the others are still resolved.
	/// </summary>
	[Fact]
	public async Task ResolveDuplicatesV1Async_WhenOneTicketFails_TheOthersAreStillResolved()
	{
		// Arrange
		FakeTicketDedupSteps fake = new();
		fake.OnResolve = static item => item.Duplicate.Id == "INC3" ? throw new HttpRequestException("403 Forbidden") : TicketResolveStatus.Resolved;

		// Act
		TicketDuplicateResolveResultV1 result = await fake.ResolveDuplicatesV1Async(ResolveRequest(("INC2", "INC1"), ("INC3", "INC1"), ("INC4", "INC1")), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal([TicketResolveStatus.Resolved, TicketResolveStatus.Failed, TicketResolveStatus.Resolved], result.Outcomes.Select(static outcome => outcome.Status));
		TicketResolveOutcomeV1 failed = result.Outcomes[1];
		Assert.Equal(ServiceNowWorkflowConstants.ERROR_RESOLVE_FAILED, failed.ErrorCode);
		Assert.Equal("403 Forbidden", failed.Error);
		Assert.Equal(3, fake.Resolved.Count);
	}

	/// <summary>
	/// Verifies that the message of a failure is cut to its first line and to the limit, so a long or multi-line message cannot bloat the history.
	/// </summary>
	[Fact]
	public async Task ResolveDuplicatesV1Async_BoundsTheMessageOfAFailure()
	{
		// Arrange
		FakeTicketDedupSteps fake = new();
		int calls = 0;
		fake.OnResolve = _ =>
		{
			calls++;
			throw calls == 1 ? new InvalidOperationException("first line\nsecond line") : new InvalidOperationException(new string('x', 2000));
		};

		// Act
		TicketDuplicateResolveResultV1 result = await fake.ResolveDuplicatesV1Async(ResolveRequest(("INC2", "INC1"), ("INC3", "INC1")), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal("first line", result.Outcomes[0].Error);
		Assert.Equal(ServiceNowWorkflowConstants.MAX_ERROR_LENGTH, result.Outcomes[1].Error!.Length);
	}

	/// <summary>
	/// Verifies that a status other than resolved, returned by the product, is passed on, and that a failed status carries the error code.
	/// </summary>
	[Fact]
	public async Task ResolveDuplicatesV1Async_PassesOnTheStatusOfTheProduct()
	{
		// Arrange
		FakeTicketDedupSteps fake = new();
		fake.OnResolve = static item => item.Duplicate.Id switch
		{
			"INC2" => TicketResolveStatus.NotFound,
			"INC3" => TicketResolveStatus.Skipped,
			_ => TicketResolveStatus.Failed,
		};

		// Act
		TicketDuplicateResolveResultV1 result = await fake.ResolveDuplicatesV1Async(ResolveRequest(("INC2", "INC1"), ("INC3", "INC1"), ("INC4", "INC1")), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal([TicketResolveStatus.NotFound, TicketResolveStatus.Skipped, TicketResolveStatus.Failed], result.Outcomes.Select(static outcome => outcome.Status));
		Assert.Null(result.Outcomes[0].ErrorCode);
		Assert.Equal(ServiceNowWorkflowConstants.ERROR_RESOLVE_FAILED, result.Outcomes[2].ErrorCode);
	}

	/// <summary>
	/// Verifies that an <see cref="OperationCanceledException"/> the product throws although the step's own token is not cancelled (an HTTP timeout surfaces this way) is a failure of that
	/// ticket and not a cancellation: the ticket is recorded as failed with the exception's message, and the next ticket is still resolved.
	/// </summary>
	[Fact]
	public async Task ResolveDuplicatesV1Async_WhenTheProductThrowsACancellationTheStepDidNotRequest_RecordsThatTicketFailedAndGoesOn()
	{
		// Arrange
		FakeTicketDedupSteps fake = new();
		fake.OnResolve = static item => item.Duplicate.Id == "INC3" ? throw new OperationCanceledException("the product gave up") : TicketResolveStatus.Resolved;

		// Act
		TicketDuplicateResolveResultV1 result = await fake.ResolveDuplicatesV1Async(ResolveRequest(("INC2", "INC1"), ("INC3", "INC1"), ("INC4", "INC1")), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal([TicketResolveStatus.Resolved, TicketResolveStatus.Failed, TicketResolveStatus.Resolved], result.Outcomes.Select(static outcome => outcome.Status));
		TicketResolveOutcomeV1 failed = result.Outcomes[1];
		Assert.Equal(ServiceNowWorkflowConstants.ERROR_RESOLVE_FAILED, failed.ErrorCode);
		Assert.Equal("the product gave up", failed.Error);
		Assert.Equal(["INC2", "INC3", "INC4"], fake.Resolved.Select(static call => call.Item.Duplicate.Id));
	}

	/// <summary>
	/// Verifies the same for the exception an <see cref="HttpClient"/> throws when its timeout elapses, a <see cref="TaskCanceledException"/> with a <see cref="TimeoutException"/> inside:
	/// that ticket is recorded as failed and the next ticket is still resolved.
	/// </summary>
	[Fact]
	public async Task ResolveDuplicatesV1Async_WhenTheProductTimesOutWithATaskCanceledException_RecordsThatTicketFailedAndGoesOn()
	{
		// Arrange
		FakeTicketDedupSteps fake = new();
		fake.OnResolve = static item => item.Duplicate.Id == "INC2" ? throw new TaskCanceledException("the request timed out", new TimeoutException("inner")) : TicketResolveStatus.Resolved;

		// Act
		TicketDuplicateResolveResultV1 result = await fake.ResolveDuplicatesV1Async(ResolveRequest(("INC2", "INC1"), ("INC3", "INC1")), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal([TicketResolveStatus.Failed, TicketResolveStatus.Resolved], result.Outcomes.Select(static outcome => outcome.Status));
		Assert.Equal(ServiceNowWorkflowConstants.ERROR_RESOLVE_FAILED, result.Outcomes[0].ErrorCode);
		Assert.Equal("the request timed out", result.Outcomes[0].Error);
		Assert.Equal(2, fake.Resolved.Count);
	}

	/// <summary>
	/// Verifies that an invalid request throws before any ticket is updated.
	/// </summary>
	[Fact]
	public async Task ResolveDuplicatesV1Async_WithAnInvalidRequest_ThrowsBeforeAnyUpdate()
	{
		// Arrange
		FakeTicketDedupSteps fake = new();
		TicketDuplicateResolveRequestV1 request = ResolveRequest(("INC2", "INC1")) with { Resolution = new TicketResolutionV1(new Dictionary<string, string> { ["close_notes"] = "see {nope}" }) };

		// Act and assert
		await Assert.ThrowsAsync<ArgumentException>(() => fake.ResolveDuplicatesV1Async(request, TestContext.Current.CancellationToken));
		await Assert.ThrowsAsync<ArgumentNullException>(() => fake.ResolveDuplicatesV1Async(null!, TestContext.Current.CancellationToken));
		Assert.Empty(fake.Resolved);
	}

	#endregion

	#region Cancellation

	private static CancellationTokenSource LinkedSource() => CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	/// <summary>
	/// Verifies that the token the find step is called with is the token every query receives, so the product's read observes the step's own cancellation.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_PassesItsTokenToEveryQuery()
	{
		// Arrange
		using CancellationTokenSource source = LinkedSource();
		FakeTicketDedupSteps fake = new();
		fake.Add("g1", TicketTestData.Row("A", "x"));
		fake.Add("g2", TicketTestData.Row("B", "x"));

		// Act
		await fake.FindDuplicatesV1Async(Find(TicketTestData.EQUAL_TITLES_RULE, "g1", "g2"), source.Token);

		// Assert
		Assert.Equal(2, fake.QueryTokens.Count);
		Assert.All(fake.QueryTokens, token => Assert.Equal(source.Token, token));
	}

	/// <summary>
	/// Verifies that the token the resolve step is called with is the token every update receives.
	/// </summary>
	[Fact]
	public async Task ResolveDuplicatesV1Async_PassesItsTokenToEveryUpdate()
	{
		// Arrange
		using CancellationTokenSource source = LinkedSource();
		FakeTicketDedupSteps fake = new();

		// Act
		await fake.ResolveDuplicatesV1Async(ResolveRequest(("INC2", "INC1"), ("INC3", "INC1")), source.Token);

		// Assert
		Assert.Equal(2, fake.ResolveTokens.Count);
		Assert.All(fake.ResolveTokens, token => Assert.Equal(source.Token, token));
	}

	/// <summary>
	/// Verifies that a token that is cancelled before the find step is called stops it with an <see cref="OperationCanceledException"/> before the product is queried.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_WithATokenCancelledBeforeTheCall_ThrowsWithoutQuerying()
	{
		// Arrange
		using CancellationTokenSource source = LinkedSource();
		await source.CancelAsync();
		FakeTicketDedupSteps fake = Fake("g1", TicketTestData.Row("A", "x"), TicketTestData.Row("B", "x"));

		// Act
		OperationCanceledException exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => fake.FindDuplicatesV1Async(Find(), source.Token));

		// Assert
		Assert.Equal(source.Token, exception.CancellationToken);
		Assert.Empty(fake.Queries);
	}

	/// <summary>
	/// Verifies that a token that is cancelled before the resolve step is called stops it with an <see cref="OperationCanceledException"/> before any ticket is updated.
	/// </summary>
	[Fact]
	public async Task ResolveDuplicatesV1Async_WithATokenCancelledBeforeTheCall_ThrowsWithoutResolving()
	{
		// Arrange
		using CancellationTokenSource source = LinkedSource();
		await source.CancelAsync();
		FakeTicketDedupSteps fake = new();

		// Act
		OperationCanceledException exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => fake.ResolveDuplicatesV1Async(ResolveRequest(("INC2", "INC1")), source.Token));

		// Assert
		Assert.Equal(source.Token, exception.CancellationToken);
		Assert.Empty(fake.Resolved);
	}

	/// <summary>
	/// Verifies that a cancellation that arrives while one group is being read stops the find before the next group is read.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_WhenCancelledWhileReadingAGroup_DoesNotReadTheNext()
	{
		// Arrange
		using CancellationTokenSource source = LinkedSource();
		FakeTicketDedupSteps fake = new();
		fake.Add("g1", TicketTestData.Row("A", "x"));
		fake.Add("g2", TicketTestData.Row("B", "x"));
		fake.OnQuery = query =>
		{
			if (query.AssignmentGroup == "g1")
			{
				source.Cancel();
			}
		};

		// Act and assert
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => fake.FindDuplicatesV1Async(Find(TicketTestData.EQUAL_TITLES_RULE, "g1", "g2"), source.Token));
		Assert.Equal("g1", Assert.Single(fake.Queries).AssignmentGroup);
	}

	/// <summary>
	/// Verifies that a cancellation that arrives during the matching stops the find before the rule is evaluated for another pair, instead of finishing a comparison budget of millions.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_WhenCancelledWhileMatching_StopsBeforeTheNextComparison()
	{
		// Arrange: A, B, C all differ, so C is compared with A and B (the second comparison is the one that must not run).
		using CancellationTokenSource source = LinkedSource();
		FakeTicketDedupSteps fake = Fake("g1", TicketTestData.Row("A", "a"), TicketTestData.Row("B", "b"), TicketTestData.Row("C", "c"));
		int evaluated = 0;
		fake.DuplicateOverride = _ =>
		{
			evaluated++;
			source.Cancel();
			return false;
		};

		// Act and assert
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => fake.FindDuplicatesV1Async(Find(), source.Token));
		Assert.Equal(1, evaluated);
	}

	/// <summary>
	/// Verifies that a cancellation that arrives while one ticket is being resolved stops the batch before the next ticket is updated, and that the tickets already resolved stay in the record of the product.
	/// </summary>
	[Fact]
	public async Task ResolveDuplicatesV1Async_WhenCancelledBetweenTickets_DoesNotResolveTheRest()
	{
		// Arrange
		using CancellationTokenSource source = LinkedSource();
		FakeTicketDedupSteps fake = new();
		fake.OnResolve = item =>
		{
			if (item.Duplicate.Id == "INC2")
			{
				source.Cancel();
			}

			return TicketResolveStatus.Resolved;
		};

		// Act and assert
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => fake.ResolveDuplicatesV1Async(ResolveRequest(("INC2", "INC1"), ("INC3", "INC1"), ("INC4", "INC1")), source.Token));
		Assert.Equal(["INC2"], fake.Resolved.Select(static call => call.Item.Duplicate.Id));
	}

	/// <summary>
	/// Verifies that a cancellation raised by the product while the step's own token is cancelled propagates, and is not recorded as that ticket's failed outcome: the batch stops, and the tickets after it are not attempted.
	/// </summary>
	[Fact]
	public async Task ResolveDuplicatesV1Async_WhenCancelledWhileResolving_PropagatesInsteadOfRecordingAFailure()
	{
		// Arrange
		using CancellationTokenSource source = LinkedSource();
		FakeTicketDedupSteps fake = new();
		fake.OnResolve = item =>
		{
			if (item.Duplicate.Id == "INC3")
			{
				source.Cancel();
				throw new OperationCanceledException(source.Token);
			}

			return TicketResolveStatus.Resolved;
		};

		// Act
		OperationCanceledException exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => fake.ResolveDuplicatesV1Async(ResolveRequest(("INC2", "INC1"), ("INC3", "INC1"), ("INC4", "INC1")), source.Token));

		// Assert
		Assert.Equal(source.Token, exception.CancellationToken);
		Assert.Equal(["INC2", "INC3"], fake.Resolved.Select(static call => call.Item.Duplicate.Id));
	}

	/// <summary>
	/// Verifies that an <see cref="OperationCanceledException"/> the product throws from a query although the step's own token is not cancelled (an HTTP timeout surfaces this way) fails the find as a
	/// <see cref="TimeoutException"/>, which the engine classifies as transient, with the original exception kept inside it.
	/// </summary>
	/// <param name="taskCanceled"><see langword="true"/> to throw a <see cref="TaskCanceledException"/> with a <see cref="TimeoutException"/> inside, as an <see cref="HttpClient"/> does; <see langword="false"/> for a plain exception.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task FindDuplicatesV1Async_WhenTheProductThrowsACancellationTheStepDidNotRequest_FailsAsATimeout(bool taskCanceled)
	{
		// Arrange
		OperationCanceledException thrown = taskCanceled ? new TaskCanceledException("the request timed out", new TimeoutException("inner")) : new OperationCanceledException("the product gave up");
		FakeTicketDedupSteps fake = Fake("g1", TicketTestData.Row("A", "x"), TicketTestData.Row("B", "x"));
		fake.QueryFailure = thrown;

		// Act
		TimeoutException exception = await Assert.ThrowsAsync<TimeoutException>(() => fake.FindDuplicatesV1Async(Find(), TestContext.Current.CancellationToken));

		// Assert
		Assert.Same(thrown, exception.InnerException);
		Assert.Single(fake.Queries);
		Assert.Equal(FailureCategory.Transient, FailureDetails.FromException(exception).Category);
	}

	/// <summary>
	/// Verifies that an <see cref="OperationCanceledException"/> the product throws from a query while the step's own token is cancelled stays a cancellation: it is not turned into a timeout.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_WhenTheProductThrowsACancellationWhileTheStepIsCancelled_StillThrowsTheCancellation()
	{
		// Arrange
		using CancellationTokenSource source = LinkedSource();
		FakeTicketDedupSteps fake = Fake("g1", TicketTestData.Row("A", "x"), TicketTestData.Row("B", "x"));
		fake.OnQuery = _ => source.Cancel();
		fake.QueryFailure = new OperationCanceledException(source.Token);

		// Act
		OperationCanceledException exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => fake.FindDuplicatesV1Async(Find(), source.Token));

		// Assert
		Assert.Equal(source.Token, exception.CancellationToken);
	}

	/// <summary>
	/// Verifies that any exception other than a cancellation of the step's own token is still recorded as the failed outcome of its ticket with the resolve-failed code and the exception's message, whatever its type, and that the batch goes on.
	/// </summary>
	[Fact]
	public async Task ResolveDuplicatesV1Async_WhenAnyOtherExceptionIsThrown_RecordsItAsAFailedOutcome()
	{
		// Arrange
		FakeTicketDedupSteps fake = new();
		Dictionary<string, Exception> failures = new(StringComparer.Ordinal)
		{
			["INC2"] = new InvalidOperationException("conflict"),
			["INC3"] = new HttpRequestException("503 Service Unavailable"),
			["INC4"] = new TimeoutException("timed out"),
			["INC5"] = new InvalidDataException("bad payload"),
		};
		fake.OnResolve = item => failures.TryGetValue(item.Duplicate.Id, out Exception? failure) ? throw failure : TicketResolveStatus.Resolved;

		// Act
		TicketDuplicateResolveResultV1 result = await fake.ResolveDuplicatesV1Async(
			ResolveRequest(("INC2", "INC1"), ("INC3", "INC1"), ("INC4", "INC1"), ("INC5", "INC1"), ("INC6", "INC1")),
			TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(5, fake.Resolved.Count);
		Assert.Equal([TicketResolveStatus.Failed, TicketResolveStatus.Failed, TicketResolveStatus.Failed, TicketResolveStatus.Failed, TicketResolveStatus.Resolved], result.Outcomes.Select(static outcome => outcome.Status));
		Assert.Equal(["conflict", "503 Service Unavailable", "timed out", "bad payload", null], result.Outcomes.Select(static outcome => outcome.Error));
		Assert.All(result.Outcomes.Take(4), static outcome => Assert.Equal(ServiceNowWorkflowConstants.ERROR_RESOLVE_FAILED, outcome.ErrorCode));
		Assert.Null(result.Outcomes[4].ErrorCode);
	}

	#endregion
}
