// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Workflow.Steps;

public sealed partial class ServiceNowTicketDedupStepsTests
{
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
		TicketDuplicateFindResultV1 result = await host.Steps.FindDuplicatesV1Async(request, TestContext.Current.CancellationToken);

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
		await host.Steps.FindDuplicatesV1Async(request, TestContext.Current.CancellationToken);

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
		TicketDuplicateFindResultV1 result = await host.Steps.FindDuplicatesV1Async(request, TestContext.Current.CancellationToken);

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
		TicketDuplicateFindResultV1 result = await host.Steps.FindDuplicatesV1Async(request, TestContext.Current.CancellationToken);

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
		TicketDuplicateFindResultV1 result = await host.Steps.FindDuplicatesV1Async(request, TestContext.Current.CancellationToken);

		// Assert
		Assert.Single(host.Handler.Requests);
		TicketDedupGroupSummaryV1 group = Assert.Single(result.Groups);
		Assert.Equal(150, group.Fetched);
		Assert.False(group.Truncated);
	}

	/// <summary>
	/// Verifies that a group with more tickets than the limit is cut at the limit and flagged, so the workflow does not resolve on it.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_WithOneTicketOverTheLimit_CutsAtTheLimit()
	{
		// Arrange
		await using ServiceNowTestHost host = ServiceNowTestHost.Create(request => Page(request, total: 4));
		TicketDuplicateFindRequestV1 request = new("incident", ["Service Desk"], TicketComparisonRules.Parse(SHORT_DESCRIPTION_RULE)) { MaxTicketsPerGroup = 3 };

		// Act
		TicketDuplicateFindResultV1 result = await host.Steps.FindDuplicatesV1Async(request, TestContext.Current.CancellationToken);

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
		TicketDuplicateFindResultV1 result = await host.Steps.FindDuplicatesV1Async(request, TestContext.Current.CancellationToken);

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
		Exception? failure = await Record.ExceptionAsync(() => host.Steps.FindDuplicatesV1Async(request, TestContext.Current.CancellationToken));

		// Assert
		Assert.IsAssignableFrom<ArgumentException>(failure);
		Assert.Empty(host.Handler.Requests);
		Assert.Equal(0, host.Meters.Total("step.servicenow_ticket_dedup.query.failures"));
	}

	#endregion
}
