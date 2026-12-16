// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Workflow;

public sealed partial class TicketDedupDtoSerializationTests
{
	#region Wire shape

	/// <summary>
	/// Verifies the exact member names of the workflow input on the wire: camelCase, one per property, nulls omitted. The set is the contract a client writes to, so a rename shows up here.
	/// </summary>
	[Fact]
	public void TicketDedupInputV1_Serializes_WithTheDocumentedMemberNames()
	{
		// Act
		JsonObject wire = Wire(FullInput());

		// Assert
		Assert.Equal(
			[
				"additionalData",
				"assignmentGroups",
				"comparisonFields",
				"comparisonRule",
				"derivedFields",
				"dryRun",
				"exactMatchFields",
				"fields",
				"maxTicketsPerGroup",
				"orderBy",
				"orderDescending",
				"resolution",
				"resolveBatchSize",
				"retry",
				"scope",
				"serviceKey",
				"ticketFilter",
				"ticketType",
				"useDisplayValues",
			],
			wire.Select(static member => member.Key).Order(StringComparer.Ordinal));
	}

	/// <summary>
	/// Verifies that members that are null are left out of the wire form instead of written as null, while the members that have a default are written.
	/// </summary>
	[Fact]
	public void TicketDedupInputV1_WithOnlyRequiredMembers_OmitsTheNullMembers()
	{
		// Act
		JsonObject wire = Wire(new TicketDedupInputV1("incident", ["Network"], TicketTestData.Rule(TicketTestData.EQUAL_TITLES_RULE)));

		// Assert
		Assert.All(_nullableMembers, member => Assert.False(wire.ContainsKey(member), $"{member} is null and must not be written."));
		Assert.Equal(ServiceNowWorkflowConstants.DEFAULT_MAX_TICKETS_PER_GROUP, wire["maxTicketsPerGroup"]!.GetValue<int>());
		Assert.Equal(ServiceNowWorkflowConstants.DEFAULT_RESOLVE_BATCH_SIZE, wire["resolveBatchSize"]!.GetValue<int>());
		Assert.False(wire["dryRun"]!.GetValue<bool>());
		Assert.Empty(wire["derivedFields"]!.AsArray());
	}

	/// <summary>
	/// Verifies that enums are written by name, in every DTO that has one, and that the names are the ones a client would write.
	/// </summary>
	[Fact]
	public void Enums_AreWrittenByName()
	{
		// Arrange
		TicketDuplicateResolveResultV1 resolved = new(
		[
			new TicketResolveOutcomeV1("INC1", "g", "INC0", TicketResolveStatus.Resolved),
			new TicketResolveOutcomeV1("INC2", "g", "INC0", TicketResolveStatus.NotFound),
			new TicketResolveOutcomeV1("INC3", "g", "INC0", TicketResolveStatus.Failed),
			new TicketResolveOutcomeV1("INC4", "g", "INC0", TicketResolveStatus.Skipped),
		]);

		// Act
		JsonObject input = Wire(FullInput());
		JsonObject result = Wire(new TicketDedupResultV1(true, TicketDedupScope.CrossGroup));
		JsonObject outcomes = Wire(resolved);

		// Assert
		Assert.Equal("All", input["scope"]!.GetValue<string>());
		JsonArray steps = input["derivedFields"]![0]!["steps"]!.AsArray();
		Assert.Equal(["ExcludeLines", "IncludeLines", "Extract", "ExtractAll", "Replace", "Normalize"], steps.Select(static step => step!["op"]!.GetValue<string>()));
		Assert.Equal(["StartsWith", "Regex"], steps.Take(2).Select(static step => step!["mode"]!.GetValue<string>()));
		Assert.Equal("CrossGroup", result["effectiveScope"]!.GetValue<string>());
		Assert.Equal(["Resolved", "NotFound", "Failed", "Skipped"], outcomes["outcomes"]!.AsArray().Select(static outcome => outcome!["status"]!.GetValue<string>()));
	}

	/// <summary>
	/// Verifies that the names of members and enums are read without regard to case, which is what lets a client written against another casing start a workflow, and that an unknown enum
	/// name is rejected instead of read as the default.
	/// </summary>
	[Fact]
	public void TicketDedupInputV1_IsReadWithoutRegardToCase_AndRejectsAnUnknownEnumName()
	{
		// Act
		TicketDedupInputV1 result = (TicketDedupInputV1)_serializer.Deserialize(
			"""{"TICKETTYPE":"incident","AssignmentGroups":["g1"],"comparisonrule":{"==":[1,1]},"scope":"crossgroup","DRYRUN":true,"derivedFields":[{"name":"b","source":"description","steps":[{"op":"extractall","pattern":"x"}]}]}""",
			typeof(TicketDedupInputV1))!;

		// Assert
		Assert.Equal(("incident", TicketDedupScope.CrossGroup, true), (result.TicketType, result.Scope, result.DryRun));
		Assert.Equal(["g1"], result.AssignmentGroups);
		Assert.Equal(TicketTextOp.ExtractAll, result.DerivedFields[0].Steps[0].Op);
		Assert.Throws<JsonException>(() => _serializer.Deserialize("""{"ticketType":"incident","assignmentGroups":["g1"],"comparisonRule":{},"scope":"Bogus"}""", typeof(TicketDedupInputV1)));
	}

	/// <summary>
	/// Verifies how durations are written, which the retry policy of the input carries: as a constant-format time span, not as ticks or a number of seconds.
	/// </summary>
	[Fact]
	public void TicketRetryPolicyV1_WritesItsIntervalsAsTimeSpans()
	{
		// Act
		JsonObject wire = Wire(new TicketRetryPolicyV1 { MaxAttempts = 5, FirstInterval = TimeSpan.FromSeconds(1), BackoffCoefficient = 1.5, MaxInterval = TimeSpan.FromMinutes(2) });

		// Assert
		Assert.Equal(5, wire["maxAttempts"]!.GetValue<int>());
		Assert.Equal("00:00:01", wire["firstInterval"]!.GetValue<string>());
		Assert.Equal(1.5, wire["backoffCoefficient"]!.GetValue<double>());
		Assert.Equal("00:02:00", wire["maxInterval"]!.GetValue<string>());
	}

	/// <summary>
	/// Verifies the wire shape of a ticket in a result: its identifiers and group by their camelCase names and its fields as an object, with a field that has no value written as null (a
	/// dictionary value is data, not a member, so it is kept) and no member left out.
	/// </summary>
	[Fact]
	public void TicketRecordV1_Serializes_WithItsFieldsAsAnObjectThatKeepsNulls()
	{
		// Act
		JsonObject wire = Wire(Record("INC007", "Storage"));

		// Assert
		Assert.Equal(["fields", "group", "id", "recordId"], wire.Select(static member => member.Key).Order(StringComparer.Ordinal));
		Assert.Equal(("INC007", "sys-INC007", "Storage"), (wire["id"]!.GetValue<string>(), wire["recordId"]!.GetValue<string>(), wire["group"]!.GetValue<string>()));
		JsonObject fields = wire["fields"]!.AsObject();
		Assert.Equal("Disk full on INC007", fields["short_description"]!.GetValue<string>());
		Assert.True(fields.ContainsKey("priority"));
		Assert.Null(fields["priority"]);
	}

	/// <summary>
	/// Verifies the wire shape of the results: a result that carries errors writes them, one that has none omits them, and the nested duplicates are an object of objects keyed by the group and the number of the primary, as the documentation describes them.
	/// </summary>
	[Fact]
	public void Results_Serialize_WithTheDocumentedShape()
	{
		// Arrange
		TicketDuplicateFindResultV1 found = FullFindResult();
		TicketDedupResultV1 failed = new(Succeeded: false, TicketDedupScope.WithinGroup) { ErrorCode = ServiceNowWorkflowConstants.ERROR_INVALID_INPUT, Error = "nope" };
		TicketDedupResultV1 succeeded = new(Succeeded: true, TicketDedupScope.WithinGroup);

		// Act
		JsonObject findWire = Wire(found);
		JsonObject failedWire = Wire(failed);
		JsonObject succeededWire = Wire(succeeded);

		// Assert
		Assert.Equal(["Network", "Storage"], findWire["duplicates"]!["Network"]!["INC001"]!.AsObject().Select(static member => member.Key).Order(StringComparer.Ordinal));
		Assert.Equal(["INC012", "INC013"], findWire["duplicates"]!["Network"]!["INC001"]!["Storage"]!.AsArray().Select(static ticket => ticket!["id"]!.GetValue<string>()));
		Assert.Equal(["comparisons", "comparisonsTruncated", "duplicates", "groups", "primaries"], findWire.Select(static member => member.Key).Where(static key => key != "additionalData").Order(StringComparer.Ordinal));
		Assert.Equal(("InvalidInput", "nope"), (failedWire["errorCode"]!.GetValue<string>(), failedWire["error"]!.GetValue<string>()));
		Assert.False(succeededWire.ContainsKey("errorCode"));
		Assert.False(succeededWire.ContainsKey("error"));
		Assert.Empty(succeededWire["resolutions"]!.AsArray());
	}

	#endregion
}
