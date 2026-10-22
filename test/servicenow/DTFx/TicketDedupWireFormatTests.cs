// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.DTFx;

/// <summary>
/// Wire-format tests for every ticket-dedup DTO that travels through the orchestration history: each type is serialized with the converter that writes the history and
/// compared with a committed golden file, and the golden file is read back into the type the way a replay of a stored history entry would.
/// </summary>
/// <remarks>
/// <para>
/// Each sample sets every member to a non-default value, including the init-only ones and the optional ones, so that renaming, retyping or dropping any member changes the JSON
/// and fails the test. A changed golden file is a wire-format change and needs a new DTO version rather than an edited file.
/// </para>
/// <para>
/// The comparison rule of the samples holds no date-shaped string and no number with a trailing zero: the converter of the framework normalizes both when it reads the rule
/// (pinned by <see cref="TicketDedupDtoSerializationTests"/>), and a golden file must read back unchanged. The samples are not necessarily valid requests (the validation has its own
/// tests); these tests only pin the shape of the JSON. The four enums are pinned through an array of all their members, so that renaming or removing any member is caught.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TicketDedupWireFormatTests
{
	private const string RULE = """{"and":[{"==":[{"var":"primary.short_description"},{"var":"candidate.short_description"}]},{"==":[{"var":"primary.priority"},2]}]}""";

	private static JObject CreateRule() => TicketTestData.Rule(RULE);

	private static TicketTextStepV1 CreateStep() => new(TicketTextOp.Replace)
	{
		Mode = TicketLineMatchMode.Contains,
		Pattern = @"\d+",
		Replacement = "#",
		Group = 1,
		Options = "IgnoreCase",
		Separator = ";",
	};

	private static TicketDerivedFieldV1 CreateDerivedField() => new("body", "description", [CreateStep(), new TicketTextStepV1(TicketTextOp.Normalize) { Options = "Trim" }])
	{
		SkipIfEmpty = false,
	};

	private static TicketRetryPolicyV1 CreateRetry() => new()
	{
		MaxAttempts = 5,
		FirstInterval = TimeSpan.FromSeconds(1),
		BackoffCoefficient = 1.5,
		MaxInterval = TimeSpan.FromSeconds(30),
	};

	private static TicketResolutionV1 CreateResolution() => new(new Dictionary<string, string> { ["state"] = "7", ["close_notes"] = "Duplicate of {primary.id}" });

	private static TicketRecordV1 CreateRecord(string id, string group) => new(id, "sys-" + id, group)
	{
		Fields = new Dictionary<string, string?> { ["short_description"] = "Disk full on " + id, ["priority"] = "2", ["assigned_to"] = null },
	};

	private static TicketResolveOutcomeV1 CreateOutcome() => new("INC0010007", "Storage", "INC0010001", TicketResolveStatus.Failed)
	{
		ErrorCode = ServiceNowDTFxConstants.ERROR_RESOLVE_FAILED,
		Error = "The update was rejected.",
	};

	private static TicketDedupGroupSummaryV1 CreateSummary() => new("Network", 1, 120, Truncated: true, Primaries: 2, Duplicates: 3) { Skipped = 4 };

	private static TicketDuplicateResolveItemV1 CreateItem() => new(CreateRecord("INC0010007", "Storage"), CreateRecord("INC0010001", "Network"));

	private static Dictionary<string, Dictionary<string, Dictionary<string, IReadOnlyList<TicketRecordV1>>>> CreateDuplicates() => new()
	{
		["Network"] = new()
		{
			["INC0010001"] = new()
			{
				["Network"] = [CreateRecord("INC0010007", "Network")],
				["Storage"] = [CreateRecord("INC0010012", "Storage"), CreateRecord("INC0010013", "Storage")],
			},
		},
	};

	private static Dictionary<string, TicketRecordV1> CreatePrimaries() => new() { ["INC0010001"] = CreateRecord("INC0010001", "Network") };

	private static TicketDedupInputV1 CreateInput()
	{
		TicketDedupInputV1 input = new("incident", ["Network", "Storage"], CreateRule())
		{
			TicketFilter = "active=true^priority<3",
			Fields = ["number", "short_description"],
			ComparisonFields = ["description"],
			ExactMatchFields = ["cmdb_ci"],
			DerivedFields = [CreateDerivedField()],
			Scope = TicketDedupScope.All,
			OrderBy = "opened_at",
			OrderDescending = true,
			MaxTicketsPerGroup = 250,
			UseDisplayValues = true,
			DryRun = true,
			Resolution = CreateResolution(),
			ResolveBatchSize = 25,
			ServiceKey = "prod-snow",
			Retry = CreateRetry(),
		};
		input.AdditionalData["source"] = "nightly-sync";
		return input;
	}

	private static TicketDuplicateFindRequestV1 CreateFindRequest()
	{
		TicketDuplicateFindRequestV1 request = new("incident", ["Network", "Storage"], CreateRule())
		{
			TicketFilter = "active=true^priority<3",
			Fields = ["number", "short_description"],
			ComparisonFields = ["description"],
			ExactMatchFields = ["cmdb_ci"],
			DerivedFields = [CreateDerivedField()],
			Scope = TicketDedupScope.CrossGroup,
			OrderBy = "opened_at",
			OrderDescending = true,
			MaxTicketsPerGroup = 250,
			UseDisplayValues = true,
		};
		request.AdditionalData["source"] = "nightly-sync";
		return request;
	}

	private static TicketDuplicateFindResultV1 CreateFindResult()
	{
		TicketDuplicateFindResultV1 result = new()
		{
			Duplicates = CreateDuplicates(),
			Primaries = CreatePrimaries(),
			Groups = [CreateSummary(), new TicketDedupGroupSummaryV1("Storage", 0, 501, Truncated: false, Primaries: 0, Duplicates: 2)],
			Comparisons = 4_200,
			ComparisonsTruncated = true,
		};
		result.AdditionalData["source"] = "nightly-sync";
		return result;
	}

	private static TicketDuplicateResolveRequestV1 CreateResolveRequest()
	{
		TicketDuplicateResolveRequestV1 request = new("incident", [CreateItem()], CreateResolution());
		request.AdditionalData["source"] = "nightly-sync";
		return request;
	}

	private static TicketDuplicateResolveResultV1 CreateResolveResult()
	{
		TicketDuplicateResolveResultV1 result = new(
		[
			new TicketResolveOutcomeV1("INC0010007", "Storage", "INC0010001", TicketResolveStatus.Resolved),
			new TicketResolveOutcomeV1("INC0010008", "Storage", "INC0010001", TicketResolveStatus.NotFound),
			CreateOutcome(),
			new TicketResolveOutcomeV1("INC0010010", "Storage", "INC0010001", TicketResolveStatus.Skipped),
		]);
		result.AdditionalData["source"] = "nightly-sync";
		return result;
	}

	private static TicketDedupResultV1 CreateDedupResult()
	{
		TicketDedupResultV1 result = new(Succeeded: false, TicketDedupScope.CrossGroup)
		{
			DryRun = true,
			Duplicates = CreateDuplicates(),
			Primaries = CreatePrimaries(),
			Groups = [CreateSummary()],
			Resolutions = [CreateOutcome()],
			ErrorCode = ServiceNowDTFxConstants.ERROR_FIND_TRUNCATED,
			Error = "The find was partial.",
		};
		result.AdditionalData["source"] = "nightly-sync";
		return result;
	}

	private static TicketDedupInputV1 WithoutRule(TicketDedupInputV1 value) => value with { ComparisonRule = new JObject() };

	private static TicketDuplicateFindRequestV1 WithoutRule(TicketDuplicateFindRequestV1 value) => value with { ComparisonRule = new JObject() };

	#region Golden files

	/// <summary>
	/// Verifies that <see cref="TicketTextStepV1"/> serializes to its committed golden file.
	/// </summary>
	[Fact]
	public void TicketTextStepV1_Serialized_MatchesGolden()
	{
		// Arrange
		TicketTextStepV1 sample = CreateStep();

		// Act & Assert
		WireGolden.AssertMatches(sample, nameof(TicketTextStepV1));
	}

	/// <summary>
	/// Verifies that <see cref="TicketDerivedFieldV1"/> serializes to its committed golden file.
	/// </summary>
	[Fact]
	public void TicketDerivedFieldV1_Serialized_MatchesGolden()
	{
		// Arrange
		TicketDerivedFieldV1 sample = CreateDerivedField();

		// Act & Assert
		WireGolden.AssertMatches(sample, nameof(TicketDerivedFieldV1));
	}

	/// <summary>
	/// Verifies that <see cref="TicketRetryPolicyV1"/> serializes to its committed golden file.
	/// </summary>
	[Fact]
	public void TicketRetryPolicyV1_Serialized_MatchesGolden()
	{
		// Arrange
		TicketRetryPolicyV1 sample = CreateRetry();

		// Act & Assert
		WireGolden.AssertMatches(sample, nameof(TicketRetryPolicyV1));
	}

	/// <summary>
	/// Verifies that <see cref="TicketResolutionV1"/> serializes to its committed golden file.
	/// </summary>
	[Fact]
	public void TicketResolutionV1_Serialized_MatchesGolden()
	{
		// Arrange
		TicketResolutionV1 sample = CreateResolution();

		// Act & Assert
		WireGolden.AssertMatches(sample, nameof(TicketResolutionV1));
	}

	/// <summary>
	/// Verifies that <see cref="TicketRecordV1"/> serializes to its committed golden file, including a field whose value is <see langword="null"/>.
	/// </summary>
	[Fact]
	public void TicketRecordV1_Serialized_MatchesGolden()
	{
		// Arrange
		TicketRecordV1 sample = CreateRecord("INC0010001", "Network");

		// Act & Assert
		WireGolden.AssertMatches(sample, nameof(TicketRecordV1));
	}

	/// <summary>
	/// Verifies that <see cref="TicketResolveOutcomeV1"/> serializes to its committed golden file.
	/// </summary>
	[Fact]
	public void TicketResolveOutcomeV1_Serialized_MatchesGolden()
	{
		// Arrange
		TicketResolveOutcomeV1 sample = CreateOutcome();

		// Act & Assert
		WireGolden.AssertMatches(sample, nameof(TicketResolveOutcomeV1));
	}

	/// <summary>
	/// Verifies that <see cref="TicketDedupGroupSummaryV1"/> serializes to its committed golden file.
	/// </summary>
	[Fact]
	public void TicketDedupGroupSummaryV1_Serialized_MatchesGolden()
	{
		// Arrange
		TicketDedupGroupSummaryV1 sample = CreateSummary();

		// Act & Assert
		WireGolden.AssertMatches(sample, nameof(TicketDedupGroupSummaryV1));
	}

	/// <summary>
	/// Verifies that <see cref="TicketDuplicateResolveItemV1"/> serializes to its committed golden file.
	/// </summary>
	[Fact]
	public void TicketDuplicateResolveItemV1_Serialized_MatchesGolden()
	{
		// Arrange
		TicketDuplicateResolveItemV1 sample = CreateItem();

		// Act & Assert
		WireGolden.AssertMatches(sample, nameof(TicketDuplicateResolveItemV1));
	}

	/// <summary>
	/// Verifies that <see cref="TicketDedupInputV1"/> serializes to its committed golden file.
	/// </summary>
	[Fact]
	public void TicketDedupInputV1_Serialized_MatchesGolden()
	{
		// Arrange
		TicketDedupInputV1 sample = CreateInput();

		// Act & Assert
		WireGolden.AssertMatches(sample, nameof(TicketDedupInputV1));
	}

	/// <summary>
	/// Verifies that <see cref="TicketDuplicateFindRequestV1"/> serializes to its committed golden file.
	/// </summary>
	[Fact]
	public void TicketDuplicateFindRequestV1_Serialized_MatchesGolden()
	{
		// Arrange
		TicketDuplicateFindRequestV1 sample = CreateFindRequest();

		// Act & Assert
		WireGolden.AssertMatches(sample, nameof(TicketDuplicateFindRequestV1));
	}

	/// <summary>
	/// Verifies that <see cref="TicketDuplicateFindResultV1"/> serializes to its committed golden file.
	/// </summary>
	[Fact]
	public void TicketDuplicateFindResultV1_Serialized_MatchesGolden()
	{
		// Arrange
		TicketDuplicateFindResultV1 sample = CreateFindResult();

		// Act & Assert
		WireGolden.AssertMatches(sample, nameof(TicketDuplicateFindResultV1));
	}

	/// <summary>
	/// Verifies that <see cref="TicketDuplicateResolveRequestV1"/> serializes to its committed golden file.
	/// </summary>
	[Fact]
	public void TicketDuplicateResolveRequestV1_Serialized_MatchesGolden()
	{
		// Arrange
		TicketDuplicateResolveRequestV1 sample = CreateResolveRequest();

		// Act & Assert
		WireGolden.AssertMatches(sample, nameof(TicketDuplicateResolveRequestV1));
	}

	/// <summary>
	/// Verifies that <see cref="TicketDuplicateResolveResultV1"/> serializes to its committed golden file, with one outcome of every status.
	/// </summary>
	[Fact]
	public void TicketDuplicateResolveResultV1_Serialized_MatchesGolden()
	{
		// Arrange
		TicketDuplicateResolveResultV1 sample = CreateResolveResult();

		// Act & Assert
		WireGolden.AssertMatches(sample, nameof(TicketDuplicateResolveResultV1));
	}

	/// <summary>
	/// Verifies that <see cref="TicketDedupResultV1"/> serializes to its committed golden file.
	/// </summary>
	[Fact]
	public void TicketDedupResultV1_Serialized_MatchesGolden()
	{
		// Arrange
		TicketDedupResultV1 sample = CreateDedupResult();

		// Act & Assert
		WireGolden.AssertMatches(sample, nameof(TicketDedupResultV1));
	}

	/// <summary>
	/// Verifies that the member names of <see cref="TicketDedupScope"/> stay unchanged, since the enum travels inside the DTOs as the text of its member name.
	/// </summary>
	[Fact]
	public void TicketDedupScope_AllMembers_MatchesGolden()
	{
		// Arrange
		TicketDedupScope[] sample = Enum.GetValues<TicketDedupScope>();

		// Act & Assert
		WireGolden.AssertMatches(sample, nameof(TicketDedupScope));
	}

	/// <summary>
	/// Verifies that the member names of <see cref="TicketLineMatchMode"/> stay unchanged, since the enum travels inside the DTOs as the text of its member name.
	/// </summary>
	[Fact]
	public void TicketLineMatchMode_AllMembers_MatchesGolden()
	{
		// Arrange
		TicketLineMatchMode[] sample = Enum.GetValues<TicketLineMatchMode>();

		// Act & Assert
		WireGolden.AssertMatches(sample, nameof(TicketLineMatchMode));
	}

	/// <summary>
	/// Verifies that the member names of <see cref="TicketTextOp"/> stay unchanged, since the enum travels inside the DTOs as the text of its member name.
	/// </summary>
	[Fact]
	public void TicketTextOp_AllMembers_MatchesGolden()
	{
		// Arrange
		TicketTextOp[] sample = Enum.GetValues<TicketTextOp>();

		// Act & Assert
		WireGolden.AssertMatches(sample, nameof(TicketTextOp));
	}

	/// <summary>
	/// Verifies that the member names of <see cref="TicketResolveStatus"/> stay unchanged, since the enum travels inside the DTOs as the text of its member name.
	/// </summary>
	[Fact]
	public void TicketResolveStatus_AllMembers_MatchesGolden()
	{
		// Arrange
		TicketResolveStatus[] sample = Enum.GetValues<TicketResolveStatus>();

		// Act & Assert
		WireGolden.AssertMatches(sample, nameof(TicketResolveStatus));
	}

	#endregion

	#region Replay of stored history entries

	/// <summary>
	/// Verifies that a stored <see cref="TicketTextStepV1"/> still deserializes with every member, including the separator that replaces the default.
	/// </summary>
	[Fact]
	public void TicketTextStepV1_StoredEntry_Deserializes()
	{
		// Act
		TicketTextStepV1 stored = WireGolden.ReadGolden<TicketTextStepV1>(nameof(TicketTextStepV1));

		// Assert
		Assert.Equivalent(CreateStep(), stored, strict: true);
		Assert.Equal(";", stored.Separator);
	}

	/// <summary>
	/// Verifies that a stored <see cref="TicketDerivedFieldV1"/> still deserializes with its steps, and keeps an explicit <c>SkipIfEmpty = false</c> instead of the default.
	/// </summary>
	[Fact]
	public void TicketDerivedFieldV1_StoredEntry_Deserializes()
	{
		// Act
		TicketDerivedFieldV1 stored = WireGolden.ReadGolden<TicketDerivedFieldV1>(nameof(TicketDerivedFieldV1));

		// Assert
		Assert.Equivalent(CreateDerivedField(), stored, strict: true);
		Assert.False(stored.SkipIfEmpty);
		Assert.Equal(2, stored.Steps.Count);
	}

	/// <summary>
	/// Verifies that a stored <see cref="TicketRetryPolicyV1"/> still deserializes with its attempts, intervals and coefficient.
	/// </summary>
	[Fact]
	public void TicketRetryPolicyV1_StoredEntry_Deserializes()
	{
		// Act
		TicketRetryPolicyV1 stored = WireGolden.ReadGolden<TicketRetryPolicyV1>(nameof(TicketRetryPolicyV1));

		// Assert
		Assert.Equal(CreateRetry(), stored);
	}

	/// <summary>
	/// Verifies that a stored <see cref="TicketResolutionV1"/> still deserializes with its fields.
	/// </summary>
	[Fact]
	public void TicketResolutionV1_StoredEntry_Deserializes()
	{
		// Act
		TicketResolutionV1 stored = WireGolden.ReadGolden<TicketResolutionV1>(nameof(TicketResolutionV1));

		// Assert
		Assert.Equal(CreateResolution().Fields, stored.Fields);
	}

	/// <summary>
	/// Verifies that a stored <see cref="TicketRecordV1"/> still deserializes with its fields, the <see langword="null"/> one included.
	/// </summary>
	[Fact]
	public void TicketRecordV1_StoredEntry_Deserializes()
	{
		// Act
		TicketRecordV1 stored = WireGolden.ReadGolden<TicketRecordV1>(nameof(TicketRecordV1));

		// Assert
		Assert.Equivalent(CreateRecord("INC0010001", "Network"), stored, strict: true);
		Assert.True(stored.Fields.ContainsKey("assigned_to"));
		Assert.Null(stored.Fields["assigned_to"]);
	}

	/// <summary>
	/// Verifies that a stored <see cref="TicketResolveOutcomeV1"/> still deserializes with its status and error.
	/// </summary>
	[Fact]
	public void TicketResolveOutcomeV1_StoredEntry_Deserializes()
	{
		// Act
		TicketResolveOutcomeV1 stored = WireGolden.ReadGolden<TicketResolveOutcomeV1>(nameof(TicketResolveOutcomeV1));

		// Assert
		Assert.Equal(CreateOutcome(), stored);
	}

	/// <summary>
	/// Verifies that a stored <see cref="TicketDedupGroupSummaryV1"/> still deserializes with its counts and flags.
	/// </summary>
	[Fact]
	public void TicketDedupGroupSummaryV1_StoredEntry_Deserializes()
	{
		// Act
		TicketDedupGroupSummaryV1 stored = WireGolden.ReadGolden<TicketDedupGroupSummaryV1>(nameof(TicketDedupGroupSummaryV1));

		// Assert
		Assert.Equal(CreateSummary(), stored);
	}

	/// <summary>
	/// Verifies that a stored <see cref="TicketDuplicateResolveItemV1"/> still deserializes with both tickets of the pair.
	/// </summary>
	[Fact]
	public void TicketDuplicateResolveItemV1_StoredEntry_Deserializes()
	{
		// Act
		TicketDuplicateResolveItemV1 stored = WireGolden.ReadGolden<TicketDuplicateResolveItemV1>(nameof(TicketDuplicateResolveItemV1));

		// Assert
		Assert.Equivalent(CreateItem(), stored, strict: true);
	}

	/// <summary>
	/// Verifies that a stored <see cref="TicketDedupInputV1"/> still deserializes, including the rule, the derived fields, the resolution, the retry policy and the extension data.
	/// </summary>
	[Fact]
	public void TicketDedupInputV1_StoredEntry_Deserializes()
	{
		// Act
		TicketDedupInputV1 stored = WireGolden.ReadGolden<TicketDedupInputV1>(nameof(TicketDedupInputV1));

		// Assert
		TicketDedupInputV1 expected = CreateInput();
		Assert.True(JToken.DeepEquals(expected.ComparisonRule, stored.ComparisonRule), "The rule must be read back as it was stored.");
		Assert.Equivalent(WithoutRule(expected), WithoutRule(stored), strict: true);
		Assert.Equal(TicketDedupScope.All, stored.Scope);
		Assert.Equal("nightly-sync", stored.AdditionalData["source"]);
	}

	/// <summary>
	/// Verifies that a stored <see cref="TicketDuplicateFindRequestV1"/> still deserializes, including the rule, the derived fields and the extension data.
	/// </summary>
	[Fact]
	public void TicketDuplicateFindRequestV1_StoredEntry_Deserializes()
	{
		// Act
		TicketDuplicateFindRequestV1 stored = WireGolden.ReadGolden<TicketDuplicateFindRequestV1>(nameof(TicketDuplicateFindRequestV1));

		// Assert
		TicketDuplicateFindRequestV1 expected = CreateFindRequest();
		Assert.True(JToken.DeepEquals(expected.ComparisonRule, stored.ComparisonRule), "The rule must be read back as it was stored.");
		Assert.Equivalent(WithoutRule(expected), WithoutRule(stored), strict: true);
		Assert.Equal(TicketDedupScope.CrossGroup, stored.Scope);
		Assert.Equal("nightly-sync", stored.AdditionalData["source"]);
	}

	/// <summary>
	/// Verifies that a stored <see cref="TicketDuplicateFindResultV1"/> still deserializes with its nested duplicates, primaries, group summaries and counters.
	/// </summary>
	[Fact]
	public void TicketDuplicateFindResultV1_StoredEntry_Deserializes()
	{
		// Act
		TicketDuplicateFindResultV1 stored = WireGolden.ReadGolden<TicketDuplicateFindResultV1>(nameof(TicketDuplicateFindResultV1));

		// Assert
		Assert.Equivalent(CreateFindResult(), stored, strict: true);
		Assert.Equal(["INC0010012", "INC0010013"], stored.Duplicates["Network"]["INC0010001"]["Storage"].Select(static ticket => ticket.Id));
		Assert.True(stored.IsTruncated());
	}

	/// <summary>
	/// Verifies that a stored <see cref="TicketDuplicateResolveRequestV1"/> still deserializes with its items and resolution.
	/// </summary>
	[Fact]
	public void TicketDuplicateResolveRequestV1_StoredEntry_Deserializes()
	{
		// Act
		TicketDuplicateResolveRequestV1 stored = WireGolden.ReadGolden<TicketDuplicateResolveRequestV1>(nameof(TicketDuplicateResolveRequestV1));

		// Assert
		Assert.Equivalent(CreateResolveRequest(), stored, strict: true);
		Assert.Equal("7", stored.Resolution.Fields["state"]);
	}

	/// <summary>
	/// Verifies that a stored <see cref="TicketDuplicateResolveResultV1"/> still deserializes with an outcome of every status.
	/// </summary>
	[Fact]
	public void TicketDuplicateResolveResultV1_StoredEntry_Deserializes()
	{
		// Act
		TicketDuplicateResolveResultV1 stored = WireGolden.ReadGolden<TicketDuplicateResolveResultV1>(nameof(TicketDuplicateResolveResultV1));

		// Assert
		Assert.Equivalent(CreateResolveResult(), stored, strict: true);
		Assert.Equal(Enum.GetValues<TicketResolveStatus>(), stored.Outcomes.Select(static outcome => outcome.Status));
	}

	/// <summary>
	/// Verifies that a stored <see cref="TicketDedupResultV1"/> still deserializes with its scope, duplicates, resolutions and error.
	/// </summary>
	[Fact]
	public void TicketDedupResultV1_StoredEntry_Deserializes()
	{
		// Act
		TicketDedupResultV1 stored = WireGolden.ReadGolden<TicketDedupResultV1>(nameof(TicketDedupResultV1));

		// Assert
		Assert.Equivalent(CreateDedupResult(), stored, strict: true);
		Assert.False(stored.Succeeded);
		Assert.Equal(TicketDedupScope.CrossGroup, stored.EffectiveScope);
	}

	/// <summary>
	/// Verifies that the stored member names of <see cref="TicketDedupScope"/> still deserialize into the same members.
	/// </summary>
	[Fact]
	public void TicketDedupScope_StoredEntry_Deserializes()
	{
		// Act
		TicketDedupScope[] stored = WireGolden.ReadGolden<TicketDedupScope[]>(nameof(TicketDedupScope));

		// Assert
		Assert.Equal(Enum.GetValues<TicketDedupScope>(), stored);
	}

	/// <summary>
	/// Verifies that the stored member names of <see cref="TicketLineMatchMode"/> still deserialize into the same members.
	/// </summary>
	[Fact]
	public void TicketLineMatchMode_StoredEntry_Deserializes()
	{
		// Act
		TicketLineMatchMode[] stored = WireGolden.ReadGolden<TicketLineMatchMode[]>(nameof(TicketLineMatchMode));

		// Assert
		Assert.Equal(Enum.GetValues<TicketLineMatchMode>(), stored);
	}

	/// <summary>
	/// Verifies that the stored member names of <see cref="TicketTextOp"/> still deserialize into the same members.
	/// </summary>
	[Fact]
	public void TicketTextOp_StoredEntry_Deserializes()
	{
		// Act
		TicketTextOp[] stored = WireGolden.ReadGolden<TicketTextOp[]>(nameof(TicketTextOp));

		// Assert
		Assert.Equal(Enum.GetValues<TicketTextOp>(), stored);
	}

	/// <summary>
	/// Verifies that the stored member names of <see cref="TicketResolveStatus"/> still deserialize into the same members.
	/// </summary>
	[Fact]
	public void TicketResolveStatus_StoredEntry_Deserializes()
	{
		// Act
		TicketResolveStatus[] stored = WireGolden.ReadGolden<TicketResolveStatus[]>(nameof(TicketResolveStatus));

		// Assert
		Assert.Equal(Enum.GetValues<TicketResolveStatus>(), stored);
	}

	#endregion
}
