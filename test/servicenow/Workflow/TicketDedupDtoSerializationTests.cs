// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Workflow;

/// <summary>
/// Unit tests verifying that every ticket-dedup DTO survives a round trip through <see cref="JsonPayloadSerializer"/> (the serializer the engine uses for workflow inputs and outputs and for
/// step requests and results), keeps its documented defaults, has the documented wire shape, carries its comparison rule verbatim, and stays credential-free.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TicketDedupDtoSerializationTests
{
	private static readonly JsonPayloadSerializer _serializer = new();

	private static readonly Regex _credentialMemberName = new("password|secret|key|passphrase|token|credential", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

	// The members whose name matches the credential rule and that are not credentials: the service key of the input selects the ITSM instance (a routing key). The exemption names the
	// member, not its type, so a password or secret that is ever added to the same type is still caught.
	private static readonly HashSet<(Type Type, string Member)> _notCredentials = [(typeof(TicketDedupInputV1), nameof(TicketDedupInputV1.ServiceKey))];

	private static readonly string[] _nullableMembers = ["ticketFilter", "orderBy", "scope", "resolution", "serviceKey", "retry"];

	private static T RoundTrip<T>(T value) => (T)_serializer.Deserialize(_serializer.Serialize(value), typeof(T))!;

	private static JsonObject Wire<T>(T value) => JsonNode.Parse(_serializer.Serialize(value)!)!.AsObject();

	private static TicketRecordV1 Record(string id, string group) => new(id, "sys-" + id, group)
	{
		Fields = new Dictionary<string, string?> { ["short_description"] = "Disk full on " + id, ["priority"] = null },
	};

	private static TicketDedupInputV1 FullInput() => new("incident", ["Network", "Storage"], TicketTestData.Rule(TicketTestData.EQUAL_TITLES_RULE))
	{
		TicketFilter = "active=true^priority<3",
		Fields = ["number", "short_description"],
		ComparisonFields = ["description"],
		ExactMatchFields = ["cmdb_ci"],
		DerivedFields =
		[
			new TicketDerivedFieldV1("body", "description",
			[
				new TicketTextStepV1(TicketTextOp.ExcludeLines) { Mode = TicketLineMatchMode.StartsWith, Pattern = "Sent from", Options = "Ordinal" },
				new TicketTextStepV1(TicketTextOp.IncludeLines) { Mode = TicketLineMatchMode.Regex, Pattern = @"^\s*error\b" },
				new TicketTextStepV1(TicketTextOp.Extract) { Pattern = @"Error code:\s*(\w+)", Group = 1 },
				new TicketTextStepV1(TicketTextOp.ExtractAll) { Pattern = "host-\\d+", Separator = "," },
				new TicketTextStepV1(TicketTextOp.Replace) { Pattern = @"\d+", Replacement = "#", Options = "IgnoreCase" },
				new TicketTextStepV1(TicketTextOp.Normalize) { Options = "Trim,IgnoreCase" },
			])
			{
				SkipIfEmpty = false,
			},
		],
		Scope = TicketDedupScope.All,
		OrderBy = "opened_at",
		OrderDescending = true,
		MaxTicketsPerGroup = 250,
		UseDisplayValues = true,
		DryRun = true,
		Resolution = new TicketResolutionV1(new Dictionary<string, string> { ["state"] = "7", ["close_notes"] = "Duplicate of {primary.id}" }),
		ResolveBatchSize = 25,
		ServiceKey = "prod-snow",
		Retry = new TicketRetryPolicyV1 { MaxAttempts = 5, FirstInterval = TimeSpan.FromSeconds(1), BackoffCoefficient = 1.5, MaxInterval = TimeSpan.FromSeconds(30) },
	};

	private static TicketDuplicateFindResultV1 FullFindResult() => new()
	{
		Duplicates = new Dictionary<string, Dictionary<string, Dictionary<string, IReadOnlyList<TicketRecordV1>>>>
		{
			["Network"] = new Dictionary<string, Dictionary<string, IReadOnlyList<TicketRecordV1>>>
			{
				["INC001"] = new Dictionary<string, IReadOnlyList<TicketRecordV1>>
				{
					["Network"] = [Record("INC007", "Network")],
					["Storage"] = [Record("INC012", "Storage"), Record("INC013", "Storage")],
				},
			},
		},
		Primaries = new Dictionary<string, TicketRecordV1> { ["INC001"] = Record("INC001", "Network") },
		Groups =
		[
			new TicketDedupGroupSummaryV1("Network", 0, 120, Truncated: false, Primaries: 1, Duplicates: 1) { Skipped = 3 },
			new TicketDedupGroupSummaryV1("Storage", 1, 501, Truncated: true, Primaries: 0, Duplicates: 2),
		],
		Comparisons = 4_200,
		ComparisonsTruncated = true,
	};

	#region Credential-free and shape rules

	/// <summary>
	/// Verifies that no ticket-dedup input, request or result, and no type reachable from one, has a member whose name suggests a credential; the service key
	/// (<see cref="TicketDedupInputV1.ServiceKey"/>) is the only such name and it selects the ITSM instance, it is not a credential. Only that one member is exempt.
	/// </summary>
	[Fact]
	public void DedupContracts_HaveNoCredentialMembers()
	{
		// Arrange
		Type[] roots =
		[
			typeof(TicketDedupInputV1),
			typeof(TicketDuplicateFindRequestV1),
			typeof(TicketDuplicateFindResultV1),
			typeof(TicketDuplicateResolveRequestV1),
			typeof(TicketDuplicateResolveResultV1),
			typeof(TicketDedupResultV1),
		];
		HashSet<Type> visited = [];
		List<string> violations = [];

		// Act
		foreach (Type root in roots)
		{
			Visit(root, root.Name, visited, violations, _notCredentials);
		}

		// Assert
		Assert.Contains(typeof(TicketDerivedFieldV1), visited);
		Assert.Contains(typeof(TicketTextStepV1), visited);
		Assert.Contains(typeof(TicketRecordV1), visited);
		Assert.Contains(typeof(TicketResolutionV1), visited);
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that the exemption is exactly one member and is still needed: without it the rule finds the service key of the input and nothing else, so a renamed or removed
	/// member cannot leave a stale exemption behind, and no other member is exempt.
	/// </summary>
	[Fact]
	public void CredentialRule_WithoutTheExemption_FindsOnlyTheServiceKeyOfTheInput()
	{
		// Arrange
		List<string> violations = [];

		// Act
		Visit(typeof(TicketDedupInputV1), nameof(TicketDedupInputV1), [], violations, []);

		// Assert
		Assert.Equal(["TicketDedupInputV1.ServiceKey"], violations);
		Assert.Equal((typeof(TicketDedupInputV1), "ServiceKey"), Assert.Single(_notCredentials));
	}

	/// <summary>
	/// Verifies that the exemption spares only the member it names: a type that has the same routing key and, next to it, a password is still reported for the password, also when it
	/// is reached through another type.
	/// </summary>
	[Fact]
	public void CredentialRule_WithAnExemptMemberBesideAPassword_ReportsOnlyThePassword()
	{
		// Arrange
		HashSet<(Type Type, string Member)> exemptions = [(typeof(SyntheticInstance), nameof(SyntheticInstance.ServiceKey))];
		List<string> violations = [];

		// Act
		Visit(typeof(SyntheticInput), nameof(SyntheticInput), [], violations, exemptions);

		// Assert
		Assert.Equal(["SyntheticInput.Instance.Password"], violations);
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Only its members are inspected, by reflection.")]
	private sealed record SyntheticInstance(string Name, string? ServiceKey, string Password);

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Only its members are inspected, by reflection.")]
	private sealed record SyntheticInput(SyntheticInstance Instance);

	private static void Visit(Type type, string path, HashSet<Type> visited, List<string> violations, HashSet<(Type Type, string Member)> exemptions)
	{
		if (!visited.Add(type))
		{
			return;
		}

		foreach (PropertyInfo property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(static p => p.Name != "EqualityContract"))
		{
			if (_credentialMemberName.IsMatch(property.Name) && !exemptions.Contains((type, property.Name)))
			{
				violations.Add($"{path}.{property.Name}");
			}

			foreach (Type nested in Unwrap(property.PropertyType))
			{
				if (nested.Assembly == type.Assembly && !nested.IsEnum)
				{
					Visit(nested, $"{path}.{property.Name}", visited, violations, exemptions);
				}
			}
		}
	}

	private static IEnumerable<Type> Unwrap(Type type)
	{
		Type actual = Nullable.GetUnderlyingType(type) ?? type;
		yield return actual;
		if (actual.IsGenericType)
		{
			foreach (Type argument in actual.GetGenericArguments().SelectMany(Unwrap))
			{
				yield return argument;
			}
		}
	}

	#endregion

	#region Defaults

	/// <summary>
	/// Verifies the documented defaults of the workflow input: resolve on, scope open, the group and batch limits, and every optional list empty.
	/// </summary>
	[Fact]
	public void Input_HasTheDocumentedDefaults()
	{
		// Act
		TicketDedupInputV1 input = new("incident", ["Network"], new JsonObject());

		// Assert
		Assert.False(input.DryRun);
		Assert.Null(input.Scope);
		Assert.Null(input.TicketFilter);
		Assert.Null(input.OrderBy);
		Assert.False(input.OrderDescending);
		Assert.False(input.UseDisplayValues);
		Assert.Null(input.Resolution);
		Assert.Null(input.ServiceKey);
		Assert.Null(input.Retry);
		Assert.Equal(ServiceNowWorkflowConstants.DEFAULT_MAX_TICKETS_PER_GROUP, input.MaxTicketsPerGroup);
		Assert.Equal(ServiceNowWorkflowConstants.DEFAULT_RESOLVE_BATCH_SIZE, input.ResolveBatchSize);
		Assert.Empty(input.Fields);
		Assert.Empty(input.ComparisonFields);
		Assert.Empty(input.ExactMatchFields);
		Assert.Empty(input.DerivedFields);
	}

	/// <summary>
	/// Verifies the documented defaults of the smaller DTOs: the retry policy, a derived field, a text step, a group summary, and the results.
	/// </summary>
	[Fact]
	public void SmallDtos_HaveTheDocumentedDefaults()
	{
		// Act
		TicketRetryPolicyV1 retry = new();
		TicketDerivedFieldV1 derived = new("body", "description", [new TicketTextStepV1(TicketTextOp.Normalize)]);
		TicketTextStepV1 step = new(TicketTextOp.Extract);
		TicketDedupGroupSummaryV1 summary = new("Network", 0, 10, false, 0, 0);
		TicketDuplicateFindResultV1 found = new();
		TicketDedupResultV1 result = new(true, TicketDedupScope.WithinGroup);

		// Assert
		Assert.Equal((3, TimeSpan.FromSeconds(5), 2.0, TimeSpan.FromMinutes(1)), (retry.MaxAttempts, retry.FirstInterval, retry.BackoffCoefficient, retry.MaxInterval));
		Assert.True(derived.SkipIfEmpty);
		Assert.Equal("\n", step.Separator);
		Assert.Null(step.Mode);
		Assert.Null(step.Pattern);
		Assert.Null(step.Replacement);
		Assert.Null(step.Group);
		Assert.Null(step.Options);
		Assert.Equal(0, summary.Skipped);
		Assert.Empty(found.Duplicates);
		Assert.Empty(found.Primaries);
		Assert.Empty(found.Groups);
		Assert.Equal(0, found.Comparisons);
		Assert.False(found.ComparisonsTruncated);
		Assert.False(result.DryRun);
		Assert.Empty(result.Duplicates);
		Assert.Empty(result.Primaries);
		Assert.Empty(result.Groups);
		Assert.Empty(result.Resolutions);
		Assert.Null(result.ErrorCode);
		Assert.Null(result.Error);
	}

	#endregion

	#region Round trips

	/// <summary>
	/// Verifies that the workflow input round-trips with every member set to a non-default value, including the nested derived fields, their steps, the resolution and the retry policy.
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
		Assert.True(JsonNode.DeepEquals(input.ComparisonRule, result.ComparisonRule), "The rule must survive the round trip.");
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
		TicketDedupInputV1 input = new("incident", ["Network"], new JsonObject());

		// Act
		TicketDedupInputV1 result = RoundTrip(input);

		// Assert
		Assert.Equal(["Network"], result.AssignmentGroups);
		Assert.Null(result.Scope);
		Assert.False(result.DryRun);
		Assert.Null(result.Resolution);
		Assert.Null(result.Retry);
		Assert.Equal(ServiceNowWorkflowConstants.DEFAULT_MAX_TICKETS_PER_GROUP, result.MaxTicketsPerGroup);
		Assert.Equal(ServiceNowWorkflowConstants.DEFAULT_RESOLVE_BATCH_SIZE, result.ResolveBatchSize);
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
		Assert.True(JsonNode.DeepEquals(request.ComparisonRule, result.ComparisonRule), "The rule must survive the round trip.");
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
			new TicketResolveOutcomeV1("INC009", "Storage", "INC001", TicketResolveStatus.Failed) { ErrorCode = ServiceNowWorkflowConstants.ERROR_RESOLVE_FAILED, Error = "The update was rejected." },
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
		Assert.Equal((ServiceNowWorkflowConstants.ERROR_RESOLVE_FAILED, "The update was rejected."), (failed.ErrorCode, failed.Error));
		Assert.Null(outputResult.Outcomes[0].ErrorCode);
	}

	/// <summary>
	/// Verifies that the workflow result round-trips, including the effective scope, the duplicates, and the resolutions.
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
			ErrorCode = ServiceNowWorkflowConstants.ERROR_FIND_TRUNCATED,
			Error = "The find was partial.",
		};

		// Act
		TicketDedupResultV1 result = RoundTrip(output);

		// Assert
		Assert.Equal((false, TicketDedupScope.CrossGroup, true), (result.Succeeded, result.EffectiveScope, result.DryRun));
		Assert.Equal((ServiceNowWorkflowConstants.ERROR_FIND_TRUNCATED, "The find was partial."), (result.ErrorCode, result.Error));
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

	#region ToFindRequest

	/// <summary>
	/// Verifies that every member the find request shares with the input is copied as it is, except the scope, which is resolved. The members are found by reflection, so a member added to the request but not copied fails this test.
	/// </summary>
	[Fact]
	public void ToFindRequest_CopiesEveryMemberTheRequestShares()
	{
		// Arrange
		TicketDedupInputV1 input = FullInput();
		TicketDuplicateFindRequestV1 request = input.ToFindRequest();
		PropertyInfo[] requestProperties = [.. typeof(TicketDuplicateFindRequestV1).GetProperties(BindingFlags.Public | BindingFlags.Instance)
			.Where(static p => p.DeclaringType == typeof(TicketDuplicateFindRequestV1) && p.Name != "EqualityContract")];

		// Act and Assert
		Assert.NotEmpty(requestProperties);
		foreach (PropertyInfo property in requestProperties.Where(static p => p.Name != nameof(TicketDuplicateFindRequestV1.Scope)))
		{
			PropertyInfo? source = typeof(TicketDedupInputV1).GetProperty(property.Name);
			Assert.True(source is not null, $"The input has no member {property.Name}.");
			Assert.Equal(source.GetValue(input), property.GetValue(request));
		}

		Assert.Equal(TicketDedupScope.All, request.Scope);
	}

	/// <summary>
	/// Verifies that the input members the find request leaves out are exactly the resolution, retry, dry-run, batch-size and service-key settings, so a find-related member added
	/// to the input is not forgotten by the request.
	/// </summary>
	[Fact]
	public void ToFindRequest_LeavesOutExactlyTheResolveAndRoutingMembers()
	{
		// Act
		string[] inputOnly = [.. typeof(TicketDedupInputV1).GetProperties(BindingFlags.Public | BindingFlags.Instance)
			.Where(static p => p.DeclaringType == typeof(TicketDedupInputV1) && p.Name != "EqualityContract")
			.Select(static p => p.Name)
			.Except(typeof(TicketDuplicateFindRequestV1).GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(static p => p.Name))
			.Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(["DryRun", "Resolution", "ResolveBatchSize", "Retry", "ServiceKey"], inputOnly);
	}

	/// <summary>
	/// Verifies that the request carries the effective scope: the default for the number of groups when the input leaves it open, and the input's own scope when it has one.
	/// </summary>
	[Fact]
	public void ToFindRequest_ResolvesTheScope()
	{
		// Act
		TicketDedupScope? oneGroup = new TicketDedupInputV1("incident", ["A"], new JsonObject()).ToFindRequest().Scope;
		TicketDedupScope? twoGroups = new TicketDedupInputV1("incident", ["A", "B"], new JsonObject()).ToFindRequest().Scope;
		TicketDedupScope? explicitScope = new TicketDedupInputV1("incident", ["A", "B"], new JsonObject()) { Scope = TicketDedupScope.WithinGroup }.ToFindRequest().Scope;

		// Assert
		Assert.Equal(TicketDedupScope.WithinGroup, oneGroup);
		Assert.Equal(TicketDedupScope.CrossGroup, twoGroups);
		Assert.Equal(TicketDedupScope.WithinGroup, explicitScope);
	}

	#endregion

	#region The rule through the serializer

	/// <summary>
	/// Verifies that the comparison rule is carried verbatim: V1's data converter read a string literal that looks like a date back as a date in UTC and <c>1.10</c> as <c>1.1</c>, whereas
	/// the engine's serializer keeps the JSON text of the rule as it was written. The literal, the number, and the text around them survive a trip unchanged, and the literal stays a string.
	/// </summary>
	[Fact]
	public void TicketDedupInputV1_WithDateShapedLiterals_PreservesThemWhenDeserialized()
	{
		// Arrange
		TicketDedupInputV1 input = TicketTestData.Input() with
		{
			ComparisonRule = TicketTestData.Rule("""{"and":[{"==":[{"var":"primary.opened_at"},"2026-01-01T10:00:00+05:30"]},{"==":[{"var":"primary.score"},1.10]},{"==":[{"var":"primary.name"},"plain text"]}]}"""),
		};

		// Act
		string json = _serializer.Serialize(input)!;
		TicketDedupInputV1 result = (TicketDedupInputV1)_serializer.Deserialize(json, typeof(TicketDedupInputV1))!;

		// Assert
		Assert.Contains("\"2026-01-01T10:00:00+05:30\"", json, StringComparison.Ordinal);
		Assert.Contains("[{\"var\":\"primary.score\"},1.10]", json, StringComparison.Ordinal);
		JsonNode date = result.ComparisonRule["and"]![0]!["=="]![1]!;
		Assert.Equal(JsonValueKind.String, date.GetValueKind());
		Assert.Equal("2026-01-01T10:00:00+05:30", date.GetValue<string>());
		JsonNode score = result.ComparisonRule["and"]![1]!["=="]![1]!;
		Assert.Equal(JsonValueKind.Number, score.GetValueKind());
		Assert.Equal("1.10", score.ToJsonString());
		Assert.Equal("plain text", (string?)result.ComparisonRule["and"]![2]!["=="]![1]);
		Assert.True(JsonNode.DeepEquals(input.ComparisonRule, result.ComparisonRule), "The rule must survive the round trip unchanged.");
		Assert.Equal(json, _serializer.Serialize(result));
	}

	/// <summary>
	/// Verifies that the other spellings of a number in a rule are kept as written too, not only <c>1.10</c>: a trailing zero, an exponent, a number beyond the range of a double, and a whole
	/// number written as a decimal.
	/// </summary>
	[Fact]
	public void TicketDedupInputV1_WithNumbersAsWritten_PreservesTheirSpelling()
	{
		// Arrange
		TicketDedupInputV1 input = TicketTestData.Input() with
		{
			ComparisonRule = TicketTestData.Rule("""{"in":[{"var":"primary.score"},[1.10,0.10,1e3,1E-2,12345678901234567890123,1.0]]}"""),
		};

		// Act
		TicketDedupInputV1 result = RoundTrip(input);

		// Assert
		Assert.Equal("[1.10,0.10,1e3,1E-2,12345678901234567890123,1.0]", result.ComparisonRule["in"]![1]!.ToJsonString());
		Assert.True(JsonNode.DeepEquals(input.ComparisonRule, result.ComparisonRule));
	}

	/// <summary>
	/// Verifies that a string literal with characters that JSON escapes (a newline, quotes, a backslash for a regular expression, a non-ASCII letter) keeps its value through a trip.
	/// </summary>
	[Fact]
	public void TicketDedupInputV1_WithEscapedStringLiterals_PreservesTheirValues()
	{
		// Arrange
		const string literal = "line1\nline2 \"quoted\" \\d+ \u00E9 <&>";
		JsonObject rule = new() { ["=="] = new JsonArray(new JsonObject { ["var"] = "primary.description" }, literal) };
		TicketDedupInputV1 input = TicketTestData.Input() with { ComparisonRule = rule };

		// Act
		TicketDedupInputV1 result = RoundTrip(input);

		// Assert
		Assert.Equal(literal, result.ComparisonRule["=="]![1]!.GetValue<string>());
		Assert.True(JsonNode.DeepEquals(rule, result.ComparisonRule));
	}

	/// <summary>
	/// Verifies that a rule is stable on the second trip, so that the step evaluates the rule the workflow validated; with the text preserved the first trip already is the identity, so
	/// the second changes nothing at all, not even the serialized text.
	/// </summary>
	[Fact]
	public void TicketDedupInputV1_RuleThatIsRoundTrippedTwice_IsStable()
	{
		// Arrange
		TicketDedupInputV1 original = TicketTestData.Input() with { ComparisonRule = TicketTestData.Rule("""{"==":[{"var":"primary.opened_at"},"2026-01-01T10:00:00+05:30"]}""") };

		// Act
		TicketDedupInputV1 once = RoundTrip(original);
		TicketDedupInputV1 twice = RoundTrip(once);

		// Assert
		Assert.True(JsonNode.DeepEquals(original.ComparisonRule, once.ComparisonRule));
		Assert.True(JsonNode.DeepEquals(once.ComparisonRule, twice.ComparisonRule));
		Assert.Equal(_serializer.Serialize(once), _serializer.Serialize(twice));
	}

	/// <summary>
	/// Verifies that the find request, which the workflow builds from the input, carries the rule through a trip the same way.
	/// </summary>
	[Fact]
	public void TicketDuplicateFindRequestV1_WithDateShapedLiterals_PreservesThem()
	{
		// Arrange
		TicketDuplicateFindRequestV1 request = TicketTestData.Find("""{"==":[{"var":"primary.opened_at"},"2026-01-01T10:00:00+05:30"]}""");

		// Act
		TicketDuplicateFindRequestV1 result = RoundTrip(request);

		// Assert
		Assert.Equal("2026-01-01T10:00:00+05:30", result.ComparisonRule["=="]![1]!.GetValue<string>());
		Assert.True(JsonNode.DeepEquals(request.ComparisonRule, result.ComparisonRule));
	}

	/// <summary>
	/// Verifies that an input without groups still converts to a find request, with the scope as given, so that validation can report the missing groups with the other problems.
	/// </summary>
	[Fact]
	public void ToFindRequest_WithoutGroups_KeepsTheScopeAsGiven()
	{
		// Act
		TicketDuplicateFindRequestV1 open = (TicketTestData.Input() with { AssignmentGroups = null! }).ToFindRequest();
		TicketDuplicateFindRequestV1 explicitScope = (TicketTestData.Input() with { AssignmentGroups = null!, Scope = TicketDedupScope.All }).ToFindRequest();

		// Assert
		Assert.Null(open.Scope);
		Assert.Equal(TicketDedupScope.All, explicitScope.Scope);
	}

	/// <summary>
	/// Verifies that a rule that is not a JSON object cannot be read as the comparison rule, so that the engine cannot hand a step something other than the rule an author wrote.
	/// </summary>
	/// <param name="rule">The JSON value given as the comparison rule.</param>
	[Theory]
	[InlineData("[1]")]
	[InlineData("\"==\"")]
	[InlineData("1")]
	public void TicketDedupInputV1_WithARuleThatIsNotAnObject_Throws(string rule)
	{
		// Arrange
		string json = $$"""{"ticketType":"incident","assignmentGroups":["g1"],"comparisonRule":{{rule}}}""";

		// Act and assert
		Assert.Throws<JsonException>(() => _serializer.Deserialize(json, typeof(TicketDedupInputV1)));
	}

	/// <summary>
	/// Verifies that an input without a rule is read with no rule, instead of failing in the serializer, so that the validation reports it with the other problems of the request.
	/// </summary>
	[Fact]
	public void TicketDedupInputV1_WithoutARule_IsReadAndReportedByTheValidation()
	{
		// Act
		TicketDedupInputV1 result = (TicketDedupInputV1)_serializer.Deserialize("""{"ticketType":"incident","assignmentGroups":["g1"]}""", typeof(TicketDedupInputV1))!;

		// Assert
		Assert.Null(result.ComparisonRule);
		Assert.Contains("A comparison rule is required.", TicketDedupValidation.ValidateInputAll(result));
	}

	#endregion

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

	#region The additional data bag

	/// <summary>
	/// Verifies that the bag the workflow base types carry for forward compatibility is written: empty, as an object, when nothing was put in it, and with its entries when something was. Input and result alike.
	/// </summary>
	[Fact]
	public void BaseInputAndBaseResult_WriteTheAdditionalDataBag()
	{
		// Arrange
		TicketDedupInputV1 input = new("incident", ["g1"], TicketTestData.Rule(TicketTestData.EQUAL_TITLES_RULE));
		TicketDuplicateFindResultV1 result = new();
		TicketDuplicateFindResultV1 filled = new();
		filled.AdditionalData["warning"] = "slow product";
		filled.AdditionalData["attempts"] = 2;

		// Act
		JsonObject inputWire = Wire(input);
		JsonObject resultWire = Wire(result);
		JsonObject filledWire = Wire(filled);

		// Assert
		Assert.Empty(inputWire["additionalData"]!.AsObject());
		Assert.Empty(resultWire["additionalData"]!.AsObject());
		Assert.Equal("slow product", filledWire["additionalData"]!["warning"]!.GetValue<string>());
		Assert.Equal(2, filledWire["additionalData"]!["attempts"]!.GetValue<int>());
	}

	/// <summary>
	/// Verifies that the bag is restored on read, for the constructor-bound input and the init-only result alike, so entries a step puts in its result reach the workflow. Values come back as
	/// <see cref="JsonElement"/>, and a bag written as JSON <c>null</c> leaves an empty one.
	/// </summary>
	[Fact]
	public void BaseInputAndBaseResult_ReadTheAdditionalDataBagBack()
	{
		// Arrange
		TicketDedupInputV1 input = new("incident", ["g1"], TicketTestData.Rule(TicketTestData.EQUAL_TITLES_RULE));
		input.AdditionalData["feature"] = "on";
		TicketDuplicateFindResultV1 result = new() { Comparisons = 4 };
		result.AdditionalData["warning"] = "slow product";
		result.AdditionalData["attempts"] = 2;

		// Act
		TicketDedupInputV1 inputBack = RoundTrip(input);
		TicketDuplicateFindResultV1 resultBack = RoundTrip(result);
		TicketDuplicateFindResultV1 nulled = (TicketDuplicateFindResultV1)_serializer.Deserialize("""{"comparisons":4,"additionalData":null}""", typeof(TicketDuplicateFindResultV1))!;

		// Assert
		Assert.Equal("on", Assert.IsType<JsonElement>(inputBack.AdditionalData["feature"]).GetString());
		Assert.Equal(4, resultBack.Comparisons);
		Assert.Equal("slow product", Assert.IsType<JsonElement>(resultBack.AdditionalData["warning"]).GetString());
		Assert.Equal(2, Assert.IsType<JsonElement>(resultBack.AdditionalData["attempts"]).GetInt32());
		Assert.Equal(4, nulled.Comparisons);
		Assert.Empty(nulled.AdditionalData);
	}

	/// <summary>
	/// Verifies that a member the DTO does not know, which a newer client or an older worker may send, neither fails the read nor disturbs the members it does know, and that the bag is never
	/// null after a read. The member is ignored: it is not captured into the bag.
	/// </summary>
	[Fact]
	public void Dtos_ReadAnUnknownMemberWithoutFailing()
	{
		// Act
		TicketDedupInputV1 input = (TicketDedupInputV1)_serializer.Deserialize(
			"""{"ticketType":"incident","assignmentGroups":["g1","g2"],"comparisonRule":{"==":[1,1]},"futureMember":{"nested":[1,2,3]},"maxTicketsPerGroup":7}""",
			typeof(TicketDedupInputV1))!;
		TicketDuplicateFindResultV1 result = (TicketDuplicateFindResultV1)_serializer.Deserialize("""{"comparisons":5,"futureMember":"x","groups":[]}""", typeof(TicketDuplicateFindResultV1))!;

		// Assert
		Assert.Equal(("incident", 7), (input.TicketType, input.MaxTicketsPerGroup));
		Assert.Equal(["g1", "g2"], input.AssignmentGroups);
		Assert.NotNull(input.AdditionalData);
		Assert.Empty(input.AdditionalData);
		Assert.Equal(5, result.Comparisons);
		Assert.NotNull(result.AdditionalData);
		Assert.Empty(result.AdditionalData);
	}

	#endregion
}
