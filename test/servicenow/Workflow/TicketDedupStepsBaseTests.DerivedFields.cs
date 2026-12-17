// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Workflow;

public sealed partial class TicketDedupStepsBaseTests
{
	#region Derived fields and the description scenarios

	/// <summary>
	/// Verifies that a ticket whose derived value is empty is left out of the matching, counted as skipped, and never reported.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_WithAnEmptyDerivedValue_SkipsTheTicket()
	{
		// Arrange
		FakeTicketDedupSteps fake = Fake(
			"g1",
			TicketTestData.Row("A", "x", "Error code: E42"),
			TicketTestData.Row("B", "x", "no code"),
			TicketTestData.Row("C", "x", "nothing either"),
			TicketTestData.Row("D", "x", "Error code: E42"));
		TicketDuplicateFindRequestV1 request = Find("""{"==":[{"var":"primary.derived.code"},{"var":"candidate.derived.code"}]}""") with
		{
			DerivedFields = [new TicketDerivedFieldV1("code", "description", [new TicketTextStepV1(TicketTextOp.Extract) { Pattern = @"Error code:\s*(\w+)" }])],
		};

		// Act
		TicketDuplicateFindResultV1 result = await fake.FindDuplicatesV1Async(request, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["g1:A>g1:D"], TicketTestData.Flatten(result));
		TicketDedupGroupSummaryV1 summary = Assert.Single(result.Groups);
		Assert.Equal(4, summary.Fetched);
		Assert.Equal(2, summary.Skipped);
	}

	/// <summary>
	/// Verifies that without skipping, two empty derived values are equal and match: the hazard that the default of skipping exists to prevent.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_WithoutSkipping_TwoEmptyDerivedValuesMatch()
	{
		// Arrange
		FakeTicketDedupSteps fake = Fake("g1", TicketTestData.Row("B", "x", "no code"), TicketTestData.Row("C", "y", "nothing either"));
		TicketDuplicateFindRequestV1 request = Find("""{"==":[{"var":"primary.derived.code"},{"var":"candidate.derived.code"}]}""") with
		{
			DerivedFields = [new TicketDerivedFieldV1("code", "description", [new TicketTextStepV1(TicketTextOp.Extract) { Pattern = @"Error code:\s*(\w+)" }]) { SkipIfEmpty = false }],
		};

		// Act
		TicketDuplicateFindResultV1 result = await fake.FindDuplicatesV1Async(request, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["g1:B>g1:C"], TicketTestData.Flatten(result));
	}

	private static string ExcludeSignature(string variable)
		=> $$"""{"excludeLines":[{"excludeLines":[{"var":"{{variable}}"},"startsWith","Sent from"]},"startsWith","Regards"]}""";

	private static string IncludeErrorLines(string variable)
		=> $$"""{"includeLines":[{"var":"{{variable}}"},"contains","error code"]}""";

	private static string ExtractCode(string variable)
		=> $$"""{"extract":[{"var":"{{variable}}"},"Error code:\\s*(\\w+)"]}""";

	private static string EqualAndNotEmpty(string primary, string candidate)
		=> $$"""{"and":[{"!!":[{{primary}}]},{"==":[{{primary}},{{candidate}}]}]}""";

	private static TicketDerivedFieldV1 Derived(string name, params TicketTextStepV1[] steps) => new(name, "description", steps);

	private static async Task<List<string>> FindAsync(FakeTicketDedupSteps fake, TicketDuplicateFindRequestV1 request)
		=> TicketTestData.Flatten(await fake.FindDuplicatesV1Async(request, TestContext.Current.CancellationToken));

	/// <summary>
	/// Scenario 1, exclude lines: two tickets whose descriptions differ only in the signature line are duplicates, written as nested text operators and as a derived field, with the same result.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_ExcludingSignatureLines_GivesTheSameResultWithOperatorsAndDerivedFields()
	{
		// Arrange
		FakeTicketDedupSteps fake = Fake(
			"g1",
			TicketTestData.Row("A", "x", "Disk full on db01\nSent from my iPhone"),
			TicketTestData.Row("B", "x", "Disk full on db01\nRegards, Bob"),
			TicketTestData.Row("C", "x", "Disk full on web01\nSent from my iPhone"));
		TicketDuplicateFindRequestV1 operators = Find($$"""{"==":[{{ExcludeSignature("primary.description")}},{{ExcludeSignature("candidate.description")}}]}""");
		TicketDuplicateFindRequestV1 derived = Find("""{"==":[{"var":"primary.derived.body"},{"var":"candidate.derived.body"}]}""") with
		{
			DerivedFields =
			[
				Derived(
					"body",
					new TicketTextStepV1(TicketTextOp.ExcludeLines) { Mode = TicketLineMatchMode.StartsWith, Pattern = "Sent from" },
					new TicketTextStepV1(TicketTextOp.ExcludeLines) { Mode = TicketLineMatchMode.StartsWith, Pattern = "Regards" }),
			],
		};

		// Act
		List<string> withOperators = await FindAsync(fake, operators);
		List<string> withDerived = await FindAsync(fake, derived);

		// Assert
		Assert.Equal(["g1:A>g1:B"], withOperators);
		Assert.Equal(withOperators, withDerived);
	}

	/// <summary>
	/// Scenario 1 again with a regular expression instead of a prefix, in both forms.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_ExcludingLinesByRegex_GivesTheSameResultWithOperatorsAndDerivedFields()
	{
		// Arrange
		FakeTicketDedupSteps fake = Fake(
			"g1",
			TicketTestData.Row("A", "x", "Disk full on db01\nSent from my iPhone"),
			TicketTestData.Row("B", "x", "Disk full on db01\n  Regards, Bob"),
			TicketTestData.Row("C", "x", "Disk full on web01\nSent from my iPhone"));
		static string Strip(string variable) => $$"""{"excludeLines":[{"var":"{{variable}}"},"regex","^\\s*(Sent from|Regards)"]}""";
		TicketDuplicateFindRequestV1 operators = Find($$"""{"==":[{{Strip("primary.description")}},{{Strip("candidate.description")}}]}""");
		TicketDuplicateFindRequestV1 derived = Find("""{"==":[{"var":"primary.derived.body"},{"var":"candidate.derived.body"}]}""") with
		{
			DerivedFields = [Derived("body", new TicketTextStepV1(TicketTextOp.ExcludeLines) { Mode = TicketLineMatchMode.Regex, Pattern = @"^\s*(Sent from|Regards)" })],
		};

		// Act
		List<string> withOperators = await FindAsync(fake, operators);
		List<string> withDerived = await FindAsync(fake, derived);

		// Assert
		Assert.Equal(["g1:A>g1:B"], withOperators);
		Assert.Equal(withOperators, withDerived);
	}

	/// <summary>
	/// Scenario 2, include lines: only the lines that contain a phrase are compared, in both forms. Tickets with no such line match nothing: the operator rule guards the empty text and
	/// the derived field skips the ticket, which is how the two forms agree.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_IncludingLines_GivesTheSameResultWithOperatorsAndDerivedFields()
	{
		// Arrange
		FakeTicketDedupSteps fake = Fake(
			"g1",
			TicketTestData.Row("A", "x", "hello\nError code: E42\nbye"),
			TicketTestData.Row("B", "x", "other text\nError code: E42\nsignature"),
			TicketTestData.Row("C", "x", "x\nError code: E99"),
			TicketTestData.Row("D", "x", "nothing relevant"),
			TicketTestData.Row("E", "x", "also nothing"));
		TicketDuplicateFindRequestV1 operators = Find(EqualAndNotEmpty(IncludeErrorLines("primary.description"), IncludeErrorLines("candidate.description")));
		TicketDuplicateFindRequestV1 derived = Find("""{"==":[{"var":"primary.derived.errors"},{"var":"candidate.derived.errors"}]}""") with
		{
			DerivedFields = [Derived("errors", new TicketTextStepV1(TicketTextOp.IncludeLines) { Mode = TicketLineMatchMode.Contains, Pattern = "error code" })],
		};

		// Act
		List<string> withOperators = await FindAsync(fake, operators);
		TicketDuplicateFindResultV1 derivedResult = await fake.FindDuplicatesV1Async(derived, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["g1:A>g1:B"], withOperators);
		Assert.Equal(withOperators, TicketTestData.Flatten(derivedResult));
		Assert.Equal(2, derivedResult.Groups[0].Skipped);
	}

	/// <summary>
	/// Scenario 3, extract data: tickets that report the same error code are duplicates whatever the rest of the description says, in both forms.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_ExtractingAnErrorCode_GivesTheSameResultWithOperatorsAndDerivedFields()
	{
		// Arrange
		FakeTicketDedupSteps fake = Fake(
			"g1",
			TicketTestData.Row("A", "x", "Server down. Error code: E42 at 10:00"),
			TicketTestData.Row("B", "y", "Disk issue, error CODE:E42 reported"),
			TicketTestData.Row("C", "z", "Error code: E99"),
			TicketTestData.Row("D", "w", "no code here"));
		TicketDuplicateFindRequestV1 operators = Find(EqualAndNotEmpty(ExtractCode("primary.description"), ExtractCode("candidate.description")));
		TicketDuplicateFindRequestV1 derived = Find("""{"==":[{"var":"primary.derived.code"},{"var":"candidate.derived.code"}]}""") with
		{
			DerivedFields = [Derived("code", new TicketTextStepV1(TicketTextOp.Extract) { Pattern = @"Error code:\s*(\w+)" })],
		};

		// Act
		List<string> withOperators = await FindAsync(fake, operators);
		List<string> withDerived = await FindAsync(fake, derived);

		// Assert
		Assert.Equal(["g1:A>g1:B"], withOperators);
		Assert.Equal(withOperators, withDerived);
	}

	/// <summary>
	/// Verifies that a derived field and an operator can be mixed in one rule.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_MixingADerivedFieldAndAnOperator_Works()
	{
		// Arrange
		FakeTicketDedupSteps fake = Fake(
			"g1",
			TicketTestData.Row("A", "x", "Error code: E42\nSent from my iPhone"),
			TicketTestData.Row("B", "x", "ERROR CODE: E42"),
			TicketTestData.Row("C", "x", "Error code: E99"));
		const string rule = """{"==":[{"toUpperCase":[{"var":"primary.derived.code"}]},{"toUpperCase":[{"var":"candidate.derived.code"}]}]}""";
		TicketDuplicateFindRequestV1 request = Find(rule) with { DerivedFields = [Derived("code", new TicketTextStepV1(TicketTextOp.Extract) { Pattern = @"code:\s*(\w+)" })] };

		// Act
		List<string> lines = await FindAsync(fake, request);

		// Assert
		Assert.Equal(["g1:A>g1:B"], lines);
	}

	#endregion
}
