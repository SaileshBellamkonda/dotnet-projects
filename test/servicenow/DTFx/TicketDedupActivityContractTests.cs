// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

namespace GoldBull.ServiceNow.DTFx;

/// <summary>
/// Unit tests for the shape of the ticket-dedup activity contract: names, versions, the DTFx conventions every activity contract follows, the DTO base types, and the
/// constants and enums that are part of the serialized contract.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TicketDedupActivityContractTests
{
	private static IEnumerable<(MethodInfo Method, ActivityAttribute Attribute)> Activities()
		=> typeof(ITicketDedupActivities)
			.GetMethods()
			.Select(static method => (method, method.GetCustomAttribute<ActivityAttribute>()!));

	private static IEnumerable<Type> DedupDtos()
		=> typeof(ITicketDedupActivities).Assembly.GetExportedTypes()
			.Where(static type => type.Name.StartsWith("Ticket", StringComparison.Ordinal) && type.Name.EndsWith("V1", StringComparison.Ordinal));

	#region Activity names

	/// <summary>
	/// Verifies the exact set of activity names and versions, and that they are the ones the constants give.
	/// </summary>
	[Fact]
	public void Activities_HaveExpectedNamesAndVersions()
	{
		// Act
		string[] names = [.. Activities().Select(static a => $"{a.Attribute.Name}@{a.Attribute.Version}").Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(["ITSM/Ticket/FindDuplicates@V1", "ITSM/Ticket/ResolveDuplicates@V1"], names);
		Assert.Equal(
			[
				$"{ServiceNowDTFxConstants.ACT_TICKET_FIND_DUPLICATES_NAME}@{ServiceNowDTFxConstants.ACT_TICKET_FIND_DUPLICATES_VERSION}",
				$"{ServiceNowDTFxConstants.ACT_TICKET_RESOLVE_DUPLICATES_NAME}@{ServiceNowDTFxConstants.ACT_TICKET_RESOLVE_DUPLICATES_VERSION}",
			],
			names);
	}

	/// <summary>
	/// Verifies the method names that pair with each activity name.
	/// </summary>
	[Fact]
	public void Activities_HaveExpectedMethodNames()
	{
		// Act
		string[] methods = [.. Activities().Select(static a => a.Method.Name).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(["FindDuplicatesV1Async", "ResolveDuplicatesV1Async"], methods);
	}

	/// <summary>
	/// Verifies the orchestration name and version, and that they follow the same <c>Feature/Area/Operation</c> pattern as the activities.
	/// </summary>
	[Fact]
	public void OrchestrationName_AndVersion_AreTheExpectedOnes()
	{
		// Arrange
		string[] names =
		[
			ServiceNowDTFxConstants.ORCH_TICKET_DEDUP_NAME,
			ServiceNowDTFxConstants.ACT_TICKET_FIND_DUPLICATES_NAME,
			ServiceNowDTFxConstants.ACT_TICKET_RESOLVE_DUPLICATES_NAME,
		];

		// Act and Assert
		Assert.Equal("ITSM/Ticket/Dedup", ServiceNowDTFxConstants.ORCH_TICKET_DEDUP_NAME);
		Assert.Equal("V1", ServiceNowDTFxConstants.ORCH_TICKET_DEDUP_VERSION);
		Assert.All(names, static name => Assert.Equal(3, name.Split('/').Length));
	}

	#endregion

	#region Conventions

	/// <summary>
	/// Verifies that every activity method has a single request parameter, no cancellation token, and returns a task of a V1 result.
	/// </summary>
	[Fact]
	public void Activities_FollowDtfxConventions()
	{
		foreach ((MethodInfo method, _) in Activities())
		{
			// Act
			ParameterInfo[] parameters = method.GetParameters();
			Type returnType = method.ReturnType;

			// Assert
			ParameterInfo request = Assert.Single(parameters);
			Assert.EndsWith("RequestV1", request.ParameterType.Name, StringComparison.Ordinal);
			Assert.DoesNotContain(parameters, static p => p.ParameterType == typeof(CancellationToken));
			Assert.True(returnType.IsGenericType && returnType.GetGenericTypeDefinition() == typeof(Task<>), $"{method.Name} must return Task<T>.");
			Assert.EndsWith("ResultV1", returnType.GetGenericArguments()[0].Name, StringComparison.Ordinal);
			Assert.EndsWith("V1Async", method.Name, StringComparison.Ordinal);
			Assert.False(method.IsGenericMethod, $"{method.Name} must not be generic.");
		}
	}

	/// <summary>
	/// Verifies that the request and result DTOs of the activities, and the orchestration input and result, derive from the DTFx base types and are not sealed.
	/// </summary>
	[Fact]
	public void RequestInputAndResultDtos_DeriveFromBaseTypes_AndAreNotSealed()
	{
		// Act
		Type[] dtos = [.. DedupDtos().Where(static type => type.Name.EndsWith("RequestV1", StringComparison.Ordinal) || type.Name.EndsWith("InputV1", StringComparison.Ordinal) || type.Name.EndsWith("ResultV1", StringComparison.Ordinal))];

		// Assert
		Assert.Equal(
			[
				"TicketDedupInputV1",
				"TicketDedupResultV1",
				"TicketDuplicateFindRequestV1",
				"TicketDuplicateFindResultV1",
				"TicketDuplicateResolveRequestV1",
				"TicketDuplicateResolveResultV1",
			],
			dtos.Select(static type => type.Name).Order(StringComparer.Ordinal));
		Assert.All(dtos, static type =>
		{
			bool isInput = type.Name.EndsWith("RequestV1", StringComparison.Ordinal) || type.Name.EndsWith("InputV1", StringComparison.Ordinal);
			Assert.True(isInput ? type.IsSubclassOf(typeof(BaseInput)) : type.IsSubclassOf(typeof(BaseResult)), $"{type.Name} must derive from the matching DTFx base type.");
		});
	}

	/// <summary>
	/// Verifies that no V1 DTO is sealed: a released contract may need a subtype, and the NetTiller DTOs follow the same rule. The in-process query type is not a V1 DTO and may be sealed.
	/// </summary>
	[Fact]
	public void V1Dtos_AreNotSealed()
	{
		// Act
		Type[] dtos = [.. DedupDtos().Where(static type => type.IsClass)];

		// Assert
		Assert.NotEmpty(dtos);
		Assert.All(dtos, static type => Assert.False(type.IsSealed, $"{type.Name} must be non-sealed like every V1 DTO."));
		Assert.True(typeof(TicketQuery).IsSealed);
	}

	/// <summary>
	/// Verifies that the orchestration input is the only type named like an orchestration input, and that it is not named like an activity request.
	/// </summary>
	[Fact]
	public void OrchestrationInputs_AreNamedInputNotRequest()
	{
		// Act
		string[] inputs = [.. typeof(ITicketDedupActivities).Assembly.GetExportedTypes()
			.Where(static type => type.Name.StartsWith("Ticket", StringComparison.Ordinal) && type.Name.EndsWith("InputV1", StringComparison.Ordinal))
			.Select(static type => type.Name)];

		// Assert
		Assert.Equal(["TicketDedupInputV1"], inputs);
	}

	#endregion

	#region Enums and constants

	/// <summary>
	/// Verifies that the line match mode of the contract has the same members, with the same values, in the same order as the mode of the JSON Logic library it is mapped to, so a
	/// conversion by value or by name is safe and a member added on one side fails here.
	/// </summary>
	[Fact]
	public void TicketLineMatchMode_MirrorsTheCoreTextLineMatchMode()
	{
		// Act
		(string Name, int Value)[] contract = [.. Enum.GetValues<TicketLineMatchMode>().Select(static mode => (mode.ToString(), (int)mode))];
		(string Name, int Value)[] core = [.. Enum.GetValues<TextLineMatchMode>().Select(static mode => (mode.ToString(), (int)mode))];

		// Assert
		Assert.Equal(core, contract);
		Assert.Equal(5, contract.Length);
	}

	/// <summary>
	/// Verifies the members and values of the text op and resolve status enums, which are part of the serialized contract.
	/// </summary>
	[Fact]
	public void TextOp_AndResolveStatus_HaveTheExpectedMembersAndValues()
	{
		// Act
		(string Name, int Value)[] ops = [.. Enum.GetValues<TicketTextOp>().Select(static op => (op.ToString(), (int)op))];
		(string Name, int Value)[] statuses = [.. Enum.GetValues<TicketResolveStatus>().Select(static status => (status.ToString(), (int)status))];

		// Assert
		Assert.Equal([("ExcludeLines", 0), ("IncludeLines", 1), ("Extract", 2), ("ExtractAll", 3), ("Replace", 4), ("Normalize", 5)], ops);
		Assert.Equal([("Resolved", 0), ("NotFound", 1), ("Failed", 2), ("Skipped", 3)], statuses);
	}

	/// <summary>
	/// Verifies that the limits are consistent with each other: a default never exceeds its maximum, the totals can hold the per-group maximum, and the text-rule ceiling is the lower one.
	/// </summary>
	[Fact]
	public void Limits_AreConsistent()
	{
		// Act and Assert
		Assert.InRange(ServiceNowDTFxConstants.DEFAULT_MAX_TICKETS_PER_GROUP, 1, ServiceNowDTFxConstants.MAX_TICKETS_PER_GROUP);
		Assert.True(ServiceNowDTFxConstants.MAX_TICKETS_PER_GROUP <= ServiceNowDTFxConstants.MAX_TOTAL_TICKETS);
		Assert.InRange(ServiceNowDTFxConstants.DEFAULT_RESOLVE_BATCH_SIZE, 1, ServiceNowDTFxConstants.MAX_RESOLVE_BATCH_SIZE);
		Assert.True(ServiceNowDTFxConstants.MAX_COMPARISONS_TEXT_RULES < ServiceNowDTFxConstants.MAX_COMPARISONS);
		Assert.True(ServiceNowDTFxConstants.MAX_ASSIGNMENT_GROUPS >= 2);
		Assert.True(ServiceNowDTFxConstants.MAX_DERIVED_FIELDS >= 1 && ServiceNowDTFxConstants.MAX_STEPS_PER_DERIVED_FIELD >= 1);
		Assert.True(ServiceNowDTFxConstants.MAX_TIMER_DAYS > 0 && ServiceNowDTFxConstants.MAX_ERROR_LENGTH > 0 && ServiceNowDTFxConstants.MAX_FIELDS > 0 && ServiceNowDTFxConstants.MAX_RULE_LENGTH > 0 && ServiceNowDTFxConstants.MAX_RESOLUTION_FIELDS > 0);
	}

	/// <summary>
	/// Verifies that the error codes and rule-data keys are distinct and non-empty, so a code or a key can be told apart and used in a message or a lookup.
	/// </summary>
	[Fact]
	public void ErrorCodes_AndRuleDataKeys_AreDistinct()
	{
		// Arrange
		string[] codes = [ServiceNowDTFxConstants.ERROR_INVALID_INPUT, ServiceNowDTFxConstants.ERROR_FIND_FAILED, ServiceNowDTFxConstants.ERROR_FIND_TRUNCATED, ServiceNowDTFxConstants.ERROR_RESOLVE_FAILED];
		string[] keys =
		[
			ServiceNowDTFxConstants.RULE_DATA_PRIMARY,
			ServiceNowDTFxConstants.RULE_DATA_CANDIDATE,
			ServiceNowDTFxConstants.RULE_DATA_PRIMARY_GROUP,
			ServiceNowDTFxConstants.RULE_DATA_CANDIDATE_GROUP,
			ServiceNowDTFxConstants.RULE_DATA_DERIVED,
		];

		// Act and Assert
		Assert.Equal(codes.Length, codes.Distinct(StringComparer.Ordinal).Count());
		Assert.Equal(keys.Length, keys.Distinct(StringComparer.Ordinal).Count());
		Assert.All(codes.Concat(keys), static value => Assert.False(string.IsNullOrWhiteSpace(value)));
	}

	#endregion
}
