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
public sealed partial class TicketDedupWireFormatTests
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
}
