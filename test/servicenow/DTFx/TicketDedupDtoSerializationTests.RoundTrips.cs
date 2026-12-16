// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

namespace GoldBull.ServiceNow.DTFx;

public sealed partial class TicketDedupDtoSerializationTests
{
	#region Round trips

	/// <summary>
	/// Verifies that the orchestration input round-trips with every member set to a non-default value, including the nested derived fields, their steps, the resolution and the retry policy.
	/// </summary>
	[Fact]
	public void TicketDedupInputV1_RoundTrips()
	{
		// Arrange
		TicketDedupInputV1 input = FullInput();

		// Act
		TicketDedupInputV1 result = RoundTrip(input);

		// Assert
		Assert.Equal((input.TicketType, input.TicketFilter), (result.TicketType, result.TicketFilter));
		Assert.True(JToken.DeepEquals(input.ComparisonRule, result.ComparisonRule), "The rule must survive the round trip.");
		Assert.Equal(["Network", "Storage"], result.AssignmentGroups);
		Assert.Equal(input.Fields, result.Fields);
		Assert.Equal(input.ComparisonFields, result.ComparisonFields);
		Assert.Equal(input.ExactMatchFields, result.ExactMatchFields);
		Assert.Equal((TicketDedupScope.All, "opened_at", true, 250, true, true, 25, "prod-snow"), (result.Scope, result.OrderBy, result.OrderDescending, result.MaxTicketsPerGroup, result.UseDisplayValues, result.DryRun, result.ResolveBatchSize, result.ServiceKey));
		Assert.Equal(new Dictionary<string, string> { ["state"] = "7", ["close_notes"] = "Duplicate of {primary.id}" }, result.Resolution!.Fields);
		Assert.Equal((5, TimeSpan.FromSeconds(1), 1.5, TimeSpan.FromSeconds(30)), (result.Retry!.MaxAttempts, result.Retry.FirstInterval, result.Retry.BackoffCoefficient, result.Retry.MaxInterval));

		TicketDerivedFieldV1 derived = Assert.Single(result.DerivedFields);
		Assert.Equal(("body", "description", false), (derived.Name, derived.Source, derived.SkipIfEmpty));
		Assert.Equal(6, derived.Steps.Count);
		Assert.Equal((TicketTextOp.ExcludeLines, TicketLineMatchMode.StartsWith, "Sent from", "Ordinal"), (derived.Steps[0].Op, derived.Steps[0].Mode, derived.Steps[0].Pattern, derived.Steps[0].Options));
		Assert.Equal((TicketTextOp.IncludeLines, TicketLineMatchMode.Regex, @"^\s*error\b"), (derived.Steps[1].Op, derived.Steps[1].Mode, derived.Steps[1].Pattern));
		Assert.Equal((TicketTextOp.Extract, @"Error code:\s*(\w+)", 1), (derived.Steps[2].Op, derived.Steps[2].Pattern, derived.Steps[2].Group));
		Assert.Equal((TicketTextOp.ExtractAll, "host-\\d+", ","), (derived.Steps[3].Op, derived.Steps[3].Pattern, derived.Steps[3].Separator));
		Assert.Equal((TicketTextOp.Replace, @"\d+", "#", "IgnoreCase"), (derived.Steps[4].Op, derived.Steps[4].Pattern, derived.Steps[4].Replacement, derived.Steps[4].Options));
		Assert.Equal((TicketTextOp.Normalize, "Trim,IgnoreCase"), (derived.Steps[5].Op, derived.Steps[5].Options));
	}

	/// <summary>
	/// Verifies that an input with only the required members round-trips with its defaults intact, which is what a start request from a client looks like.
	/// </summary>
	[Fact]
	public void TicketDedupInputV1_WithOnlyRequiredMembers_RoundTripsWithItsDefaults()
	{
		// Arrange
		TicketDedupInputV1 input = new("incident", ["Network"], new JObject());

		// Act
		TicketDedupInputV1 result = RoundTrip(input);

		// Assert
		Assert.Equal(["Network"], result.AssignmentGroups);
		Assert.Null(result.Scope);
		Assert.False(result.DryRun);
		Assert.Null(result.Resolution);
		Assert.Null(result.Retry);
		Assert.Equal(ServiceNowDTFxConstants.DEFAULT_MAX_TICKETS_PER_GROUP, result.MaxTicketsPerGroup);
		Assert.Equal(ServiceNowDTFxConstants.DEFAULT_RESOLVE_BATCH_SIZE, result.ResolveBatchSize);
		Assert.Empty(result.DerivedFields);
	}

	/// <summary>
	/// Verifies that the find request round-trips, and that the one built from an input carries the effective scope.
	/// </summary>
	[Fact]
	public void TicketDuplicateFindRequestV1_RoundTrips()
	{
		// Arrange
		TicketDuplicateFindRequestV1 request = FullInput().ToFindRequest();

		// Act
		TicketDuplicateFindRequestV1 result = RoundTrip(request);

		// Assert
		Assert.Equal((request.TicketType, request.TicketFilter, request.OrderBy), (result.TicketType, result.TicketFilter, result.OrderBy));
		Assert.True(JToken.DeepEquals(request.ComparisonRule, result.ComparisonRule), "The rule must survive the round trip.");
		Assert.Equal(request.AssignmentGroups, result.AssignmentGroups);
		Assert.Equal(request.Fields, result.Fields);
		Assert.Equal(request.ComparisonFields, result.ComparisonFields);
		Assert.Equal(request.ExactMatchFields, result.ExactMatchFields);
		Assert.Equal((TicketDedupScope.All, true, 250, true), (result.Scope, result.OrderDescending, result.MaxTicketsPerGroup, result.UseDisplayValues));
		Assert.Equal(6, Assert.Single(result.DerivedFields).Steps.Count);
	}

	/// <summary>
	/// Verifies that the find result round-trips, including the nested duplicates dictionary (primary group, primary number, duplicate group, tickets), the tickets' fields (a null
	/// value included), and the group summaries.
	/// </summary>
	[Fact]
	public void TicketDuplicateFindResultV1_RoundTrips()
	{
		// Arrange
		TicketDuplicateFindResultV1 found = FullFindResult();

		// Act
		TicketDuplicateFindResultV1 result = RoundTrip(found);

		// Assert
		Dictionary<string, IReadOnlyList<TicketRecordV1>> byGroup = result.Duplicates["Network"]["INC001"];
		Assert.Equal(["Network", "Storage"], byGroup.Keys.Order(StringComparer.Ordinal));
		TicketRecordV1 duplicate = Assert.Single(byGroup["Network"]);
		Assert.Equal(("INC007", "sys-INC007", "Network"), (duplicate.Id, duplicate.RecordId, duplicate.Group));
		Assert.Equal("Disk full on INC007", duplicate.Fields["short_description"]);
		Assert.True(duplicate.Fields.ContainsKey("priority"));
		Assert.Null(duplicate.Fields["priority"]);
		Assert.Equal(["INC012", "INC013"], byGroup["Storage"].Select(static ticket => ticket.Id));
		Assert.Equal("sys-INC001", result.Primaries["INC001"].RecordId);
		Assert.Equal(2, result.Groups.Count);
		Assert.Equal(("Network", 0, 120, false, 1, 1, 3), (result.Groups[0].Group, result.Groups[0].Order, result.Groups[0].Fetched, result.Groups[0].Truncated, result.Groups[0].Primaries, result.Groups[0].Duplicates, result.Groups[0].Skipped));
		Assert.True(result.Groups[1].Truncated);
		Assert.Equal(4_200, result.Comparisons);
		Assert.True(result.ComparisonsTruncated);
		Assert.True(result.IsTruncated());
	}

	/// <summary>
	/// Verifies that the resolve request and result round-trip, with the tickets of each pair and every outcome status.
	/// </summary>
	[Fact]
	public void ResolveRequestAndResult_RoundTrip()
	{
		// Arrange
		TicketDuplicateResolveRequestV1 request = new("incident", [new TicketDuplicateResolveItemV1(Record("INC007", "Storage"), Record("INC001", "Network"))], new TicketResolutionV1(new Dictionary<string, string> { ["state"] = "7" }));
		TicketDuplicateResolveResultV1 output = new(
		[
			new TicketResolveOutcomeV1("INC007", "Storage", "INC001", TicketResolveStatus.Resolved),
			new TicketResolveOutcomeV1("INC008", "Storage", "INC001", TicketResolveStatus.NotFound),
			new TicketResolveOutcomeV1("INC009", "Storage", "INC001", TicketResolveStatus.Failed) { ErrorCode = ServiceNowDTFxConstants.ERROR_RESOLVE_FAILED, Error = "The update was rejected." },
			new TicketResolveOutcomeV1("INC010", "Storage", "INC001", TicketResolveStatus.Skipped),
		]);

		// Act
		TicketDuplicateResolveRequestV1 requestResult = RoundTrip(request);
		TicketDuplicateResolveResultV1 outputResult = RoundTrip(output);

		// Assert
		TicketDuplicateResolveItemV1 item = Assert.Single(requestResult.Items);
		Assert.Equal(("INC007", "INC001", "sys-INC001"), (item.Duplicate.Id, item.Primary.Id, item.Primary.RecordId));
		Assert.Equal("7", requestResult.Resolution.Fields["state"]);
		Assert.Equal([TicketResolveStatus.Resolved, TicketResolveStatus.NotFound, TicketResolveStatus.Failed, TicketResolveStatus.Skipped], outputResult.Outcomes.Select(static outcome => outcome.Status));
		TicketResolveOutcomeV1 failed = outputResult.Outcomes[2];
		Assert.Equal((ServiceNowDTFxConstants.ERROR_RESOLVE_FAILED, "The update was rejected."), (failed.ErrorCode, failed.Error));
		Assert.Null(outputResult.Outcomes[0].ErrorCode);
	}

	/// <summary>
	/// Verifies that the orchestration result round-trips, including the effective scope, the duplicates, and the resolutions.
	/// </summary>
	[Fact]
	public void TicketDedupResultV1_RoundTrips()
	{
		// Arrange
		TicketDuplicateFindResultV1 found = FullFindResult();
		TicketDedupResultV1 output = new(Succeeded: false, TicketDedupScope.CrossGroup)
		{
			DryRun = true,
			Duplicates = found.Duplicates,
			Primaries = found.Primaries,
			Groups = found.Groups,
			Resolutions = [new TicketResolveOutcomeV1("INC007", "Network", "INC001", TicketResolveStatus.Resolved)],
			ErrorCode = ServiceNowDTFxConstants.ERROR_FIND_TRUNCATED,
			Error = "The find was partial.",
		};

		// Act
		TicketDedupResultV1 result = RoundTrip(output);

		// Assert
		Assert.Equal((false, TicketDedupScope.CrossGroup, true), (result.Succeeded, result.EffectiveScope, result.DryRun));
		Assert.Equal((ServiceNowDTFxConstants.ERROR_FIND_TRUNCATED, "The find was partial."), (result.ErrorCode, result.Error));
		Assert.Equal(3, result.Duplicates["Network"]["INC001"].Values.Sum(static tickets => tickets.Count));
		Assert.Single(result.Primaries);
		Assert.Equal(2, result.Groups.Count);
		Assert.Equal(TicketResolveStatus.Resolved, Assert.Single(result.Resolutions).Status);
	}

	/// <summary>
	/// Verifies how a find reports that it is partial: a truncated group or an exhausted comparison budget, and nothing else.
	/// </summary>
	[Fact]
	public void FindResult_IsTruncated_ReflectsTheGroupsAndTheBudget()
	{
		// Arrange
		TicketDedupGroupSummaryV1 whole = new("A", 0, 5, false, 0, 0);
		TicketDedupGroupSummaryV1 cut = new("B", 1, 6, true, 0, 0);

		// Act and Assert
		Assert.False(new TicketDuplicateFindResultV1().IsTruncated());
		Assert.False(new TicketDuplicateFindResultV1 { Groups = [whole] }.IsTruncated());
		Assert.True(new TicketDuplicateFindResultV1 { Groups = [whole, cut] }.IsTruncated());
		Assert.True(new TicketDuplicateFindResultV1 { Groups = [whole], ComparisonsTruncated = true }.IsTruncated());
	}

	#endregion
}
