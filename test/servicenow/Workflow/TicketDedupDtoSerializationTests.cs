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
public sealed partial class TicketDedupDtoSerializationTests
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
