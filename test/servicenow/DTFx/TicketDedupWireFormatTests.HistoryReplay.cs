// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.DTFx;

public sealed partial class TicketDedupWireFormatTests
{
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
