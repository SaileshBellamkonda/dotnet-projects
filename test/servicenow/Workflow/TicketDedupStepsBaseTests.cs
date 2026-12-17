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
public sealed partial class TicketDedupStepsBaseTests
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
}
