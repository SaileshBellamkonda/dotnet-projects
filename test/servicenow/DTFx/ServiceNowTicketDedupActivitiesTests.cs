// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.DTFx;

/// <summary>
/// Verifies the ServiceNow ticket-dedup activities end to end against a stubbed ServiceNow: the real Refit Table API client and the real
/// response transformer run, only the network is replaced.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ServiceNowTicketDedupActivitiesTests
{
	private const string SHORT_DESCRIPTION_RULE = """{"==":[{"var":"primary.short_description"},{"var":"candidate.short_description"}]}""";

	private const string DERIVED_BODY_RULE = """{"==":[{"var":"primary.derived.body"},{"var":"candidate.derived.body"}]}""";

	private const string SERVER_SECRET = "secret-server-detail";

	private static readonly string[] _expectedFetchFields = ["number", "sys_id", "sys_created_on", "short_description"];

	private static HttpResponseMessage ServerError() => StubServiceNowHandler.Json(HttpStatusCode.InternalServerError, $$"""{"error":{"message":"{{SERVER_SECRET}}","detail":null},"status":"failure"}""");

	private static HttpResponseMessage Page(RecordedRequest request, int total)
	{
		int offset = int.Parse(request.Parameter("sysparm_offset")!, CultureInfo.InvariantCulture);
		int limit = int.Parse(request.Parameter("sysparm_limit")!, CultureInfo.InvariantCulture);
		int count = Math.Max(0, Math.Min(limit, total - offset));
		return ServiceNowRows.Result([.. Enumerable.Range(offset + 1, count).Select(index => ServiceNowRows.Ticket(index, $"unique {index}"))]);
	}

	private static TicketDuplicateResolveRequestV1 ResolveRequest(string ticketType, int duplicate, int primary, Dictionary<string, string>? fields = null)
		=> new(
			ticketType,
			[new TicketDuplicateResolveItemV1(
				new TicketRecordV1(ServiceNowRows.Number(duplicate), ServiceNowRows.SysId(duplicate), "Group B"),
				new TicketRecordV1(ServiceNowRows.Number(primary), ServiceNowRows.SysId(primary), "Group A"))],
			new TicketResolutionV1(fields ?? new Dictionary<string, string> { ["state"] = "7", ["close_notes"] = "Duplicate of {primary.id}" }));

	#region Query

	/// <summary>
	/// Verifies the Table API request that a find sends for one group: the table path, the encoded query, the page window, the fields and the flags.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_SendsOneTableQueryForTheGroup_WithTheDocumentedParameters()
	{
		// Arrange
		await using ServiceNowTestHost host = ServiceNowTestHost.Create(_ => ServiceNowRows.Result());
		TicketDuplicateFindRequestV1 request = new("incident", ["Service Desk"], TicketComparisonRules.Parse(SHORT_DESCRIPTION_RULE))
		{
			TicketFilter = "active=true",
			Fields = ["short_description"],
			MaxTicketsPerGroup = 10,
		};

		// Act
		TicketDuplicateFindResultV1 result = await host.Activities.FindDuplicatesV1Async(request);

		// Assert
		RecordedRequest call = Assert.Single(host.Handler.Requests);
		Assert.Equal(HttpMethod.Get, call.Method);
		Assert.Equal("/api/now/v2/table/incident", call.Uri.AbsolutePath);
		Assert.Equal("assignment_group.name=Service Desk^active=true^ORDERBYsys_created_on^ORDERBYsys_id", call.Parameter("sysparm_query"));
		Assert.Equal("11", call.Parameter("sysparm_limit"));
		Assert.Equal("0", call.Parameter("sysparm_offset"));
		Assert.Equal("true", call.Parameter("sysparm_no_count"), ignoreCase: true);
		Assert.Equal("true", call.Parameter("sysparm_exclude_reference_link"), ignoreCase: true);
		Assert.Equal("false", call.Parameter("sysparm_display_value"), ignoreCase: true);
		string[] fields = call.Parameter("sysparm_fields")!.Split(',');
		Assert.Equivalent(_expectedFetchFields, fields, strict: false);
		Assert.Equal(1, Assert.Single(result.Groups).Order + 1);
		Assert.Empty(result.Duplicates);
	}

	/// <summary>
	/// Verifies that asking for display values is passed on.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_WithDisplayValues_AsksServiceNowForThem()
	{
		// Arrange
		await using ServiceNowTestHost host = ServiceNowTestHost.Create(_ => ServiceNowRows.Result());
		TicketDuplicateFindRequestV1 request = new("incident", ["Service Desk"], TicketComparisonRules.Parse(SHORT_DESCRIPTION_RULE)) { UseDisplayValues = true };

		// Act
		await host.Activities.FindDuplicatesV1Async(request);

		// Assert
		Assert.Equal("true", Assert.Single(host.Handler.Requests).Parameter("sysparm_display_value"), ignoreCase: true);
	}

	/// <summary>
	/// Verifies that each group gets its own request with its own condition, and that a sys_id group is selected by reference.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_WithTwoGroups_QueriesEachGroupWithItsOwnCondition()
	{
		// Arrange
		string groupSysId = ServiceNowRows.SysId(0xabc);
		await using ServiceNowTestHost host = ServiceNowTestHost.Create(_ => ServiceNowRows.Result());
		TicketDuplicateFindRequestV1 request = new("incident", ["Service Desk", groupSysId], TicketComparisonRules.Parse(SHORT_DESCRIPTION_RULE));

		// Act
		TicketDuplicateFindResultV1 result = await host.Activities.FindDuplicatesV1Async(request);

		// Assert
		Assert.Equal(2, host.Handler.Requests.Count);
		Assert.StartsWith("assignment_group.name=Service Desk^", host.Handler.Requests[0].Parameter("sysparm_query"), StringComparison.Ordinal);
		Assert.StartsWith($"assignment_group={groupSysId}^", host.Handler.Requests[1].Parameter("sysparm_query"), StringComparison.Ordinal);
		Assert.Equal(["Service Desk", groupSysId], result.Groups.Select(static group => group.Group));
	}

	/// <summary>
	/// Verifies that a query pages 200 rows at a time and asks for exactly what is left of the limit on the last page.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_PagesInWindowsOfTwoHundred_AndFlagsTheGroupAsTruncated()
	{
		// Arrange: 450 tickets are allowed, so 451 are requested (the extra one detects truncation), and ServiceNow holds 1000.
		await using ServiceNowTestHost host = ServiceNowTestHost.Create(request => Page(request, total: 1000));
		TicketDuplicateFindRequestV1 request = new("incident", ["Service Desk"], TicketComparisonRules.Parse(SHORT_DESCRIPTION_RULE)) { MaxTicketsPerGroup = 450 };

		// Act
		TicketDuplicateFindResultV1 result = await host.Activities.FindDuplicatesV1Async(request);

		// Assert
		Assert.Equal(
			[("0", "200"), ("200", "200"), ("400", "51")],
			host.Handler.Requests.Select(static call => (call.Parameter("sysparm_offset")!, call.Parameter("sysparm_limit")!)));
		TicketDedupGroupSummaryV1 group = Assert.Single(result.Groups);
		Assert.Equal(450, group.Fetched);
		Assert.True(group.Truncated);
		Assert.True(result.IsTruncated());
	}

	/// <summary>
	/// Verifies that a short page ends the query without another request, and that the group is then not truncated.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_StopsAtAShortPage()
	{
		// Arrange
		await using ServiceNowTestHost host = ServiceNowTestHost.Create(request => Page(request, total: 150));
		TicketDuplicateFindRequestV1 request = new("incident", ["Service Desk"], TicketComparisonRules.Parse(SHORT_DESCRIPTION_RULE)) { MaxTicketsPerGroup = 450 };

		// Act
		TicketDuplicateFindResultV1 result = await host.Activities.FindDuplicatesV1Async(request);

		// Assert
		Assert.Single(host.Handler.Requests);
		TicketDedupGroupSummaryV1 group = Assert.Single(result.Groups);
		Assert.Equal(150, group.Fetched);
		Assert.False(group.Truncated);
	}

	/// <summary>
	/// Verifies that a group with more tickets than the limit is cut at the limit and flagged, so the orchestration does not resolve on it.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_WithOneTicketOverTheLimit_CutsAtTheLimit()
	{
		// Arrange
		await using ServiceNowTestHost host = ServiceNowTestHost.Create(request => Page(request, total: 4));
		TicketDuplicateFindRequestV1 request = new("incident", ["Service Desk"], TicketComparisonRules.Parse(SHORT_DESCRIPTION_RULE)) { MaxTicketsPerGroup = 3 };

		// Act
		TicketDuplicateFindResultV1 result = await host.Activities.FindDuplicatesV1Async(request);

		// Assert
		TicketDedupGroupSummaryV1 group = Assert.Single(result.Groups);
		Assert.Equal(3, group.Fetched);
		Assert.True(group.Truncated);
	}

	/// <summary>
	/// Verifies that every value arrives as a string, with an empty value and a JSON null kept apart and numeric-looking text left alone.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_ReadsEveryValueAsAString()
	{
		// Arrange
		JsonObject first = ServiceNowRows.Ticket(1, "same");
		first["u_code"] = "007";
		first["u_empty"] = string.Empty;
		JsonObject second = ServiceNowRows.Ticket(2, "same");
		await using ServiceNowTestHost host = ServiceNowTestHost.Create(_ => ServiceNowRows.Result(first, second));
		TicketDuplicateFindRequestV1 request = new("incident", ["Service Desk"], TicketComparisonRules.Parse(SHORT_DESCRIPTION_RULE)) { Fields = ["state", "assigned_to", "u_code", "u_empty"] };

		// Act
		TicketDuplicateFindResultV1 result = await host.Activities.FindDuplicatesV1Async(request);

		// Assert
		TicketRecordV1 primary = result.Primaries[ServiceNowRows.Number(1)];
		Assert.Equal("1", primary.Fields["state"]);
		Assert.Null(primary.Fields["assigned_to"]);
		Assert.Equal("007", primary.Fields["u_code"]);
		Assert.Equal(string.Empty, primary.Fields["u_empty"]);
		Assert.Equal(ServiceNowRows.SysId(1), primary.RecordId);
	}

	/// <summary>
	/// Verifies that a table name that is not a table name is rejected before anything is sent.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_WithAnInvalidTicketType_ThrowsBeforeSendingAnything()
	{
		// Arrange
		await using ServiceNowTestHost host = ServiceNowTestHost.Create(_ => ServiceNowRows.Result());
		TicketDuplicateFindRequestV1 request = new("incident/../sys_user", ["Service Desk"], TicketComparisonRules.Parse(SHORT_DESCRIPTION_RULE));

		// Act
		Exception? failure = await Record.ExceptionAsync(() => host.Activities.FindDuplicatesV1Async(request));

		// Assert
		Assert.IsAssignableFrom<ArgumentException>(failure);
		Assert.Empty(host.Handler.Requests);
		Assert.Equal(0, host.Meters.Total("activity.servicenow_ticket_dedup.query.failures"));
	}

	#endregion

	#region Query failures

	/// <summary>
	/// Verifies that a failure status fails the activity with a bounded message, counts it, logs it once and never repeats the response body.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_WhenServiceNowRejectsTheQuery_FailsTheActivityWithoutTheBody()
	{
		// Arrange
		await using ServiceNowTestHost host = ServiceNowTestHost.Create(_ => ServerError());
		TicketDuplicateFindRequestV1 request = new("incident", ["Service Desk"], TicketComparisonRules.Parse(SHORT_DESCRIPTION_RULE)) { TicketFilter = "caller_id=jane" };

		// Act
		DurableTaskFailureException failure = await Assert.ThrowsAsync<DurableTaskFailureException>(() => host.Activities.FindDuplicatesV1Async(request));

		// Assert
		Assert.Contains("HTTP 500", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(SERVER_SECRET, failure.Message, StringComparison.Ordinal);
		Assert.Equal(1, host.Meters.Total("activity.servicenow_ticket_dedup.query.runs"));
		Assert.Equal(1, host.Meters.Total("activity.servicenow_ticket_dedup.query.failures"));
		Assert.Equal(0, host.Meters.Total("activity.servicenow_ticket_dedup.query.active"));
		(LogLevel level, string message, Exception? exception) = Assert.Single(host.Logger.Entries);
		Assert.Equal(LogLevel.Warning, level);
		Assert.Null(exception);
		Assert.Contains("Status=500", message, StringComparison.Ordinal);
		Assert.Contains("Table=incident", message, StringComparison.Ordinal);
		Assert.DoesNotContain(SERVER_SECRET, host.Logger.AllText, StringComparison.Ordinal);
		Assert.DoesNotContain("Service Desk", host.Logger.AllText, StringComparison.Ordinal);
		Assert.DoesNotContain("caller_id", host.Logger.AllText, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a successful answer whose body is not a list of tickets fails the activity instead of reading as an empty group.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_WhenTheAnswerCannotBeRead_FailsTheActivity()
	{
		// Arrange
		await using ServiceNowTestHost host = ServiceNowTestHost.Create(_ => StubServiceNowHandler.Json(HttpStatusCode.OK, """{"result":"not a list"}"""));
		TicketDuplicateFindRequestV1 request = new("incident", ["Service Desk"], TicketComparisonRules.Parse(SHORT_DESCRIPTION_RULE));

		// Act
		DurableTaskFailureException failure = await Assert.ThrowsAsync<DurableTaskFailureException>(() => host.Activities.FindDuplicatesV1Async(request));

		// Assert
		Assert.Contains("could not be read", failure.Message, StringComparison.Ordinal);
		Assert.Equal(1, host.Meters.Total("activity.servicenow_ticket_dedup.query.failures"));
	}

	/// <summary>
	/// Verifies that a transport failure fails the activity, is counted, and is logged once with its exception.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_WhenTheCallThrows_FailsTheActivityAndLogsTheException()
	{
		// Arrange
		await using ServiceNowTestHost host = ServiceNowTestHost.Create(_ => throw new HttpRequestException("connection refused"));
		TicketDuplicateFindRequestV1 request = new("incident", ["Service Desk"], TicketComparisonRules.Parse(SHORT_DESCRIPTION_RULE));

		// Act
		DurableTaskFailureException failure = await Assert.ThrowsAsync<DurableTaskFailureException>(() => host.Activities.FindDuplicatesV1Async(request));

		// Assert
		Assert.IsType<HttpRequestException>(failure.InnerException);
		Assert.Equal(1, host.Meters.Total("activity.servicenow_ticket_dedup.query.failures"));
		(LogLevel level, _, Exception? exception) = Assert.Single(host.Logger.Entries);
		Assert.Equal(LogLevel.Error, level);
		Assert.IsType<HttpRequestException>(exception);
	}

	#endregion

	#region Find and resolve

	/// <summary>
	/// Verifies the whole path through the activities: two groups, the default cross-group scope, a derived field that drops a signature line,
	/// the duplicate map, and the update that closes the duplicate.
	/// </summary>
	[Fact]
	public async Task FindThenResolve_AcrossTwoGroupsWithADerivedField_ClosesTheDuplicateOfTheOlderGroup()
	{
		// Arrange
		await using ServiceNowTestHost host = ServiceNowTestHost.Create(request =>
		{
			if (request.Method == HttpMethod.Patch)
			{
				return StubServiceNowHandler.Json(HttpStatusCode.OK, $$$"""{"result":{"sys_id":"{{{ServiceNowRows.SysId(2)}}}","number":"{{{ServiceNowRows.Number(2)}}}"}}""");
			}

			string query = request.Parameter("sysparm_query")!;
			return query.Contains("Group A", StringComparison.Ordinal)
				? ServiceNowRows.Result(ServiceNowRows.Ticket(1, "disk full", "Disk full on db01\nSent from my phone"))
				: ServiceNowRows.Result(
					ServiceNowRows.Ticket(2, "disk full again", "Disk full on db01"),
					ServiceNowRows.Ticket(3, "other", "A different problem"));
		});
		TicketDuplicateFindRequestV1 find = new("incident", ["Group A", "Group B"], TicketComparisonRules.Parse(DERIVED_BODY_RULE))
		{
			Fields = ["short_description"],
			DerivedFields =
			[
				new TicketDerivedFieldV1("body", "description", [new TicketTextStepV1(TicketTextOp.ExcludeLines) { Mode = TicketLineMatchMode.StartsWith, Pattern = "Sent from" }]),
			],
		};

		// Act
		TicketDuplicateFindResultV1 found = await host.Activities.FindDuplicatesV1Async(find);

		// Assert: the find
		Assert.Equal(2, host.Handler.Requests.Count);
		Assert.Contains("description", host.Handler.Requests[0].Parameter("sysparm_fields")!.Split(','));
		TicketRecordV1 duplicate = Assert.Single(found.Duplicates["Group A"][ServiceNowRows.Number(1)]["Group B"]);
		Assert.Equal(ServiceNowRows.Number(2), duplicate.Id);
		Assert.Equal("disk full again", duplicate.Fields["short_description"]);
		TicketRecordV1 primary = found.Primaries[ServiceNowRows.Number(1)];
		Assert.DoesNotContain("description", duplicate.Fields.Keys);
		Assert.DoesNotContain("description", primary.Fields.Keys);
		Assert.Equal([ServiceNowRows.Number(1), ServiceNowRows.Number(3)], found.Primaries.Keys);
		Assert.Equal(1, found.Groups[1].Primaries);

		// Act: the resolve
		TicketDuplicateResolveResultV1 resolved = await host.Activities.ResolveDuplicatesV1Async(new TicketDuplicateResolveRequestV1(
			"incident",
			[new TicketDuplicateResolveItemV1(duplicate, primary)],
			new TicketResolutionV1(new Dictionary<string, string> { ["state"] = "7", ["close_notes"] = "Duplicate of {primary.id}" })));

		// Assert: the resolve
		TicketResolveOutcomeV1 outcome = Assert.Single(resolved.Outcomes);
		Assert.Equal(TicketResolveStatus.Resolved, outcome.Status);
		Assert.Equal(ServiceNowRows.Number(2), outcome.Id);
		Assert.Equal(ServiceNowRows.Number(1), outcome.PrimaryId);
		RecordedRequest patch = Assert.Single(host.Handler.Requests, static request => request.Method == HttpMethod.Patch);
		Assert.Equal($"/api/now/v2/table/incident/{ServiceNowRows.SysId(2)}", patch.Uri.AbsolutePath);
		Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{"state":"7","close_notes":"Duplicate of INC0000001"}"""), JsonNode.Parse(patch.Body!)));
	}

	#endregion

	#region Resolve

	/// <summary>
	/// Verifies the update request: a PATCH to the duplicate's sys_id with the expanded fields as the body and a minimal response.
	/// </summary>
	[Fact]
	public async Task ResolveDuplicatesV1Async_PatchesTheDuplicateBySysId_AndCountsTheRun()
	{
		// Arrange
		await using ServiceNowTestHost host = ServiceNowTestHost.Create(_ => StubServiceNowHandler.Json(HttpStatusCode.OK, """{"result":{"sys_id":"x","number":"INC0000002"}}"""));

		// Act
		TicketDuplicateResolveResultV1 result = await host.Activities.ResolveDuplicatesV1Async(ResolveRequest("incident", duplicate: 2, primary: 1));

		// Assert
		Assert.Equal(TicketResolveStatus.Resolved, Assert.Single(result.Outcomes).Status);
		RecordedRequest patch = Assert.Single(host.Handler.Requests);
		Assert.Equal(HttpMethod.Patch, patch.Method);
		Assert.Equal($"/api/now/v2/table/incident/{ServiceNowRows.SysId(2)}", patch.Uri.AbsolutePath);
		Assert.Equal("sys_id,number", patch.Parameter("sysparm_fields"));
		Assert.Equal("true", patch.Parameter("sysparm_exclude_reference_link"), ignoreCase: true);
		Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{"state":"7","close_notes":"Duplicate of INC0000001"}"""), JsonNode.Parse(patch.Body!)));
		Assert.Equal(1, host.Meters.Total("activity.servicenow_ticket_dedup.resolve.runs"));
		Assert.Equal(0, host.Meters.Total("activity.servicenow_ticket_dedup.resolve.failures"));
		Assert.Equal(0, host.Meters.Total("activity.servicenow_ticket_dedup.resolve.active"));
		Assert.Empty(host.Logger.Entries);
	}

	/// <summary>
	/// Verifies that a 404 reads as a duplicate that is already gone, not as a failure.
	/// </summary>
	[Fact]
	public async Task ResolveDuplicatesV1Async_WhenTheRecordIsGone_ReportsNotFound()
	{
		// Arrange
		await using ServiceNowTestHost host = ServiceNowTestHost.Create(_ => StubServiceNowHandler.Json(HttpStatusCode.NotFound, """{"error":{"message":"No Record found"},"status":"failure"}"""));

		// Act
		TicketDuplicateResolveResultV1 result = await host.Activities.ResolveDuplicatesV1Async(ResolveRequest("incident", duplicate: 2, primary: 1));

		// Assert
		TicketResolveOutcomeV1 outcome = Assert.Single(result.Outcomes);
		Assert.Equal(TicketResolveStatus.NotFound, outcome.Status);
		Assert.Null(outcome.Error);
		Assert.Equal(0, host.Meters.Total("activity.servicenow_ticket_dedup.resolve.failures"));
	}

	/// <summary>
	/// Verifies that a failure status becomes that ticket's Failed outcome without the response body, that the next ticket is still resolved,
	/// and that the failure is counted and logged once.
	/// </summary>
	[Fact]
	public async Task ResolveDuplicatesV1Async_WhenServiceNowFailsForOneTicket_ReportsItFailedAndResolvesTheNext()
	{
		// Arrange
		await using ServiceNowTestHost host = ServiceNowTestHost.Create(request => request.Uri.AbsolutePath.EndsWith(ServiceNowRows.SysId(2), StringComparison.Ordinal)
			? ServerError()
			: StubServiceNowHandler.Json(HttpStatusCode.OK, """{"result":{"sys_id":"x","number":"INC0000003"}}"""));
		TicketDuplicateResolveRequestV1 request = new(
			"incident",
			[
				new TicketDuplicateResolveItemV1(new TicketRecordV1(ServiceNowRows.Number(2), ServiceNowRows.SysId(2), "Group B"), new TicketRecordV1(ServiceNowRows.Number(1), ServiceNowRows.SysId(1), "Group A")),
				new TicketDuplicateResolveItemV1(new TicketRecordV1(ServiceNowRows.Number(3), ServiceNowRows.SysId(3), "Group B"), new TicketRecordV1(ServiceNowRows.Number(1), ServiceNowRows.SysId(1), "Group A")),
			],
			new TicketResolutionV1(new Dictionary<string, string> { ["state"] = "7" }));

		// Act
		TicketDuplicateResolveResultV1 result = await host.Activities.ResolveDuplicatesV1Async(request);

		// Assert
		Assert.Equal([TicketResolveStatus.Failed, TicketResolveStatus.Resolved], result.Outcomes.Select(static outcome => outcome.Status));
		TicketResolveOutcomeV1 failed = result.Outcomes[0];
		Assert.Equal(ServiceNowDTFxConstants.ERROR_RESOLVE_FAILED, failed.ErrorCode);
		Assert.Contains("HTTP 500", failed.Error, StringComparison.Ordinal);
		Assert.DoesNotContain(SERVER_SECRET, failed.Error, StringComparison.Ordinal);
		Assert.Equal(1, host.Meters.Total("activity.servicenow_ticket_dedup.resolve.failures"));
		Assert.Equal(2, host.Meters.Total("activity.servicenow_ticket_dedup.resolve.runs"));
		(LogLevel level, string message, _) = Assert.Single(host.Logger.Entries);
		Assert.Equal(LogLevel.Warning, level);
		Assert.Contains("Status=500", message, StringComparison.Ordinal);
		Assert.DoesNotContain(SERVER_SECRET, host.Logger.AllText, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an update ServiceNow accepted stays Resolved when its response body cannot be read; the ticket is closed, and reporting
	/// it as failed would invite a second update.
	/// </summary>
	[Fact]
	public async Task ResolveDuplicatesV1Async_WhenTheUpdateAnswerCannotBeRead_StillReportsResolved()
	{
		// Arrange
		await using ServiceNowTestHost host = ServiceNowTestHost.Create(_ => StubServiceNowHandler.Json(HttpStatusCode.OK, """{"result":[1,2,3]}"""));

		// Act
		TicketDuplicateResolveResultV1 result = await host.Activities.ResolveDuplicatesV1Async(ResolveRequest("incident", duplicate: 2, primary: 1));

		// Assert
		Assert.Equal(TicketResolveStatus.Resolved, Assert.Single(result.Outcomes).Status);
		Assert.Equal(0, host.Meters.Total("activity.servicenow_ticket_dedup.resolve.failures"));
	}

	/// <summary>
	/// Verifies that a transport failure becomes the ticket's Failed outcome and is logged once with its exception.
	/// </summary>
	[Fact]
	public async Task ResolveDuplicatesV1Async_WhenTheCallThrows_ReportsFailedAndLogsTheException()
	{
		// Arrange
		await using ServiceNowTestHost host = ServiceNowTestHost.Create(_ => throw new HttpRequestException("connection refused"));

		// Act
		TicketDuplicateResolveResultV1 result = await host.Activities.ResolveDuplicatesV1Async(ResolveRequest("incident", duplicate: 2, primary: 1));

		// Assert
		TicketResolveOutcomeV1 outcome = Assert.Single(result.Outcomes);
		Assert.Equal(TicketResolveStatus.Failed, outcome.Status);
		Assert.Equal("connection refused", outcome.Error);
		Assert.Equal(1, host.Meters.Total("activity.servicenow_ticket_dedup.resolve.failures"));
		(LogLevel level, _, Exception? exception) = Assert.Single(host.Logger.Entries);
		Assert.Equal(LogLevel.Error, level);
		Assert.IsType<HttpRequestException>(exception);
	}

	/// <summary>
	/// Verifies that a record id that is not a sys_id, and a table name that is not a table name, fail the one ticket and send nothing.
	/// </summary>
	/// <param name="ticketType">The ticket type.</param>
	/// <param name="recordId">The duplicate's record id.</param>
	[Theory]
	[InlineData("incident", "not-a-sys-id")]
	[InlineData("incident", "../sys_user/0123456789abcdef0123456789abcdef")]
	[InlineData("Incident", "0123456789abcdef0123456789abcdef")]
	public async Task ResolveDuplicatesV1Async_WithAnUnsafeIdentifier_ReportsFailedAndSendsNothing(string ticketType, string recordId)
	{
		// Arrange
		await using ServiceNowTestHost host = ServiceNowTestHost.Create(_ => StubServiceNowHandler.Json(HttpStatusCode.OK, "{}"));
		TicketDuplicateResolveRequestV1 request = new(
			ticketType,
			[new TicketDuplicateResolveItemV1(new TicketRecordV1("INC0000002", recordId, "Group B"), new TicketRecordV1("INC0000001", ServiceNowRows.SysId(1), "Group A"))],
			new TicketResolutionV1(new Dictionary<string, string> { ["state"] = "7" }));

		// Act
		TicketDuplicateResolveResultV1 result = await host.Activities.ResolveDuplicatesV1Async(request);

		// Assert
		Assert.Equal(TicketResolveStatus.Failed, Assert.Single(result.Outcomes).Status);
		Assert.Empty(host.Handler.Requests);
	}

	#endregion

	#region Statuses and timeouts

	/// <summary>
	/// Verifies that a status that survives the HTTP retries fails the query activity with an <see cref="InvalidOperationException"/> that the orchestration's retry policy does not retry,
	/// for a status that may pass as well as for one that is a refusal: the HTTP layer has retried the first already, and a second layer would multiply the attempts.
	/// </summary>
	/// <param name="status">The status.</param>
	[Theory]
	[InlineData(HttpStatusCode.BadRequest)]
	[InlineData(HttpStatusCode.Forbidden)]
	[InlineData(HttpStatusCode.RequestTimeout)]
	[InlineData(HttpStatusCode.TooManyRequests)]
	[InlineData(HttpStatusCode.InternalServerError)]
	[InlineData(HttpStatusCode.ServiceUnavailable)]
	public async Task FindDuplicatesV1Async_WhenServiceNowAnswersAFailureStatus_FailsWithAnExceptionThatTheOrchestrationDoesNotRetry(HttpStatusCode status)
	{
		// Arrange
		await using ServiceNowTestHost host = ServiceNowTestHost.Create(_ => StubServiceNowHandler.Json(status, """{"error":{"message":"no"}}"""));
		TicketDuplicateFindRequestV1 request = new("incident", ["Service Desk"], TicketComparisonRules.Parse(SHORT_DESCRIPTION_RULE));

		// Act
		DurableTaskFailureException failure = await Assert.ThrowsAsync<DurableTaskFailureException>(() => host.Activities.FindDuplicatesV1Async(request));

		// Assert
		Assert.IsType<InvalidOperationException>(failure.InnerException);
		Assert.Contains($"HTTP {(int)status}", failure.Message, StringComparison.Ordinal);
		Assert.True(TicketDedupOrchestrationSupport.IsNonRetriable(failure));
	}

	/// <summary>
	/// Verifies that an HTTP timeout fails the query activity as a transient timeout the orchestration retries, is counted and logged once, and names the table but neither the URL nor the query.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_WhenTheCallTimesOut_FailsTheActivityAsATransientTimeout()
	{
		// Arrange
		await using ServiceNowTestHost host = ServiceNowTestHost.Create(_ => throw new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout of 100 seconds elapsing.", new TimeoutException()));
		TicketDuplicateFindRequestV1 request = new("incident", ["Service Desk"], TicketComparisonRules.Parse(SHORT_DESCRIPTION_RULE)) { TicketFilter = "caller_id=jane" };

		// Act
		DurableTaskFailureException failure = await Assert.ThrowsAsync<DurableTaskFailureException>(() => host.Activities.FindDuplicatesV1Async(request));

		// Assert
		TimeoutException timeout = Assert.IsType<TimeoutException>(failure.InnerException);
		Assert.IsType<TaskCanceledException>(timeout.InnerException);
		Assert.Equal("The ServiceNow ticket query on table 'incident' timed out.", failure.Message);
		Assert.False(TicketDedupOrchestrationSupport.IsNonRetriable(failure));
		Assert.Equal(1, host.Meters.Total("activity.servicenow_ticket_dedup.query.runs"));
		Assert.Equal(1, host.Meters.Total("activity.servicenow_ticket_dedup.query.failures"));
		Assert.Equal(0, host.Meters.Total("activity.servicenow_ticket_dedup.query.active"));
		(LogLevel level, string message, Exception? exception) = Assert.Single(host.Logger.Entries);
		Assert.Equal(LogLevel.Error, level);
		Assert.Contains("Table=incident", message, StringComparison.Ordinal);
		Assert.IsType<TaskCanceledException>(exception);
		Assert.DoesNotContain("caller_id", host.Logger.AllText, StringComparison.Ordinal);
		Assert.DoesNotContain("Service Desk", host.Logger.AllText, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an HTTP timeout on one update becomes that ticket's Failed outcome, with a message that says the update may have been applied, that the next ticket is still resolved
	/// and that the failure is counted and logged once.
	/// </summary>
	[Fact]
	public async Task ResolveDuplicatesV1Async_WhenTheCallTimesOutForOneTicket_ReportsItFailedAndResolvesTheNext()
	{
		// Arrange
		await using ServiceNowTestHost host = ServiceNowTestHost.Create(request => request.Uri.AbsolutePath.EndsWith(ServiceNowRows.SysId(2), StringComparison.Ordinal)
			? throw new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout of 100 seconds elapsing.", new TimeoutException())
			: StubServiceNowHandler.Json(HttpStatusCode.OK, """{"result":{"sys_id":"x","number":"INC0000003"}}"""));
		TicketDuplicateResolveRequestV1 request = new(
			"incident",
			[
				new TicketDuplicateResolveItemV1(new TicketRecordV1(ServiceNowRows.Number(2), ServiceNowRows.SysId(2), "Group B"), new TicketRecordV1(ServiceNowRows.Number(1), ServiceNowRows.SysId(1), "Group A")),
				new TicketDuplicateResolveItemV1(new TicketRecordV1(ServiceNowRows.Number(3), ServiceNowRows.SysId(3), "Group B"), new TicketRecordV1(ServiceNowRows.Number(1), ServiceNowRows.SysId(1), "Group A")),
			],
			new TicketResolutionV1(new Dictionary<string, string> { ["state"] = "7" }));

		// Act
		TicketDuplicateResolveResultV1 result = await host.Activities.ResolveDuplicatesV1Async(request);

		// Assert
		Assert.Equal([TicketResolveStatus.Failed, TicketResolveStatus.Resolved], result.Outcomes.Select(static outcome => outcome.Status));
		TicketResolveOutcomeV1 failed = result.Outcomes[0];
		Assert.Equal(ServiceNowDTFxConstants.ERROR_RESOLVE_FAILED, failed.ErrorCode);
		Assert.Equal("The ServiceNow ticket update on table 'incident' timed out; it may have been applied.", failed.Error);
		Assert.DoesNotContain(ServiceNowRows.SysId(2), failed.Error, StringComparison.Ordinal);
		Assert.Equal(2, host.Meters.Total("activity.servicenow_ticket_dedup.resolve.runs"));
		Assert.Equal(1, host.Meters.Total("activity.servicenow_ticket_dedup.resolve.failures"));
		Assert.Equal(0, host.Meters.Total("activity.servicenow_ticket_dedup.resolve.active"));
		(LogLevel level, string message, Exception? exception) = Assert.Single(host.Logger.Entries);
		Assert.Equal(LogLevel.Error, level);
		Assert.Contains("Table=incident", message, StringComparison.Ordinal);
		Assert.IsType<TaskCanceledException>(exception);
	}

	#endregion
}
