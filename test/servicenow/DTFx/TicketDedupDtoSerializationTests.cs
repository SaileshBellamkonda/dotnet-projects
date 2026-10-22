// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

namespace GoldBull.ServiceNow.DTFx;

/// <summary>
/// Unit tests verifying that every ticket-dedup DTO survives a round trip through <see cref="TypelessJsonDataConverter"/> (the converter DTFx uses for
/// orchestration inputs and outputs and for activity requests and results), keeps its documented defaults, and stays credential-free.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TicketDedupDtoSerializationTests
{
	private static readonly TypelessJsonDataConverter _converter = new();

	private static readonly Regex _credentialMemberName = new("password|secret|key|passphrase|token|credential", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

	// The members whose name matches the credential rule and that are not credentials: the service key of the input selects the ITSM instance (a routing key). The exemption names the
	// member, not its type, so a password or secret that is ever added to the same type is still caught.
	private static readonly HashSet<(Type Type, string Member)> _notCredentials = [(typeof(TicketDedupInputV1), nameof(TicketDedupInputV1.ServiceKey))];

	private static T RoundTrip<T>(T value) => _converter.Deserialize<T>(_converter.Serialize(value!));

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
	/// Verifies the documented defaults of the orchestration input: resolve on, scope open, the group and batch limits, and every optional list empty.
	/// </summary>
	[Fact]
	public void Input_HasTheDocumentedDefaults()
	{
		// Act
		TicketDedupInputV1 input = new("incident", ["Network"], new JObject());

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
		Assert.Equal(ServiceNowDTFxConstants.DEFAULT_MAX_TICKETS_PER_GROUP, input.MaxTicketsPerGroup);
		Assert.Equal(ServiceNowDTFxConstants.DEFAULT_RESOLVE_BATCH_SIZE, input.ResolveBatchSize);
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
		TicketDedupScope? oneGroup = new TicketDedupInputV1("incident", ["A"], new JObject()).ToFindRequest().Scope;
		TicketDedupScope? twoGroups = new TicketDedupInputV1("incident", ["A", "B"], new JObject()).ToFindRequest().Scope;
		TicketDedupScope? explicitScope = new TicketDedupInputV1("incident", ["A", "B"], new JObject()) { Scope = TicketDedupScope.WithinGroup }.ToFindRequest().Scope;

		// Assert
		Assert.Equal(TicketDedupScope.WithinGroup, oneGroup);
		Assert.Equal(TicketDedupScope.CrossGroup, twoGroups);
		Assert.Equal(TicketDedupScope.WithinGroup, explicitScope);
	}

	#endregion

	#region The rule through the converter

	/// <summary>
	/// Pins the known limitation of the rule at the level of the converter: the data converter of the framework reads dates, so a string literal that looks like a date comes back as a date
	/// in UTC and <c>1.10</c> as <c>1.1</c>. Everything else in the rule survives unchanged.
	/// </summary>
	[Fact]
	public void TicketDedupInputV1_WithDateShapedLiterals_NormalizesThemWhenDeserialized()
	{
		// Arrange
		TicketDedupInputV1 input = TicketTestData.Input() with
		{
			ComparisonRule = TicketTestData.Rule("""{"and":[{"==":[{"var":"primary.opened_at"},"2026-01-01T10:00:00+05:30"]},{"==":[{"var":"primary.score"},1.10]},{"==":[{"var":"primary.name"},"plain text"]}]}"""),
		};

		// Act
		string json = _converter.Serialize(input);
		TicketDedupInputV1 result = _converter.Deserialize<TicketDedupInputV1>(json);

		// Assert
		Assert.Contains("2026-01-01T10:00:00+05:30", json, StringComparison.Ordinal);
		JToken date = result.ComparisonRule["and"]![0]!["=="]![1]!;
		Assert.Equal(JTokenType.Date, date.Type);
		Assert.Equal(new DateTime(2026, 1, 1, 4, 30, 0, DateTimeKind.Utc), (DateTime)date);
		Assert.Equal(1.1, (double)result.ComparisonRule["and"]![1]!["=="]![1]!);
		Assert.Equal("plain text", (string?)result.ComparisonRule["and"]![2]!["=="]![1]);
		Assert.Equal(
			"""{"and":[{"==":[{"var":"primary.opened_at"},"2026-01-01T04:30:00Z"]},{"==":[{"var":"primary.score"},1.1]},{"==":[{"var":"primary.name"},"plain text"]}]}""",
			result.ComparisonRule.ToString(Newtonsoft.Json.Formatting.None));
	}

	/// <summary>
	/// Verifies that a rule survives a second trip unchanged once it has been normalized, so that the activity evaluates the rule the orchestration validated.
	/// </summary>
	[Fact]
	public void TicketDedupInputV1_NormalizedRule_IsStableOnTheSecondTrip()
	{
		// Arrange
		TicketDedupInputV1 once = RoundTrip(TicketTestData.Input() with { ComparisonRule = TicketTestData.Rule("""{"==":[{"var":"primary.opened_at"},"2026-01-01T10:00:00+05:30"]}""") });

		// Act
		TicketDedupInputV1 twice = RoundTrip(once);

		// Assert
		Assert.True(JToken.DeepEquals(once.ComparisonRule, twice.ComparisonRule));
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

	#endregion
}
