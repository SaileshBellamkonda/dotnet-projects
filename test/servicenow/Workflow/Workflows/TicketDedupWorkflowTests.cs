// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Encodings.Web;

using GoldBull.ServiceNow.Workflow.Harness;

namespace GoldBull.ServiceNow.Workflow.Workflows;

/// <summary>
/// Runs the ticket-dedup workflow against fake steps on the replay harness: every turn replays the whole history from scratch on a virtual clock, so a body that took a different
/// decision on a later turn than on an earlier one fails the run with a non-determinism error instead of slipping through.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class TicketDedupWorkflowTests
{
	private static readonly string[] _twoGroups = ["g1", "g2"];

	/// <summary>A retry policy of two attempts a few milliseconds apart.</summary>
	private static readonly TicketRetryPolicyV1 _fastRetry = new()
	{
		MaxAttempts = 2,
		FirstInterval = TimeSpan.FromMilliseconds(20),
		BackoffCoefficient = 1.0,
		MaxInterval = TimeSpan.FromMilliseconds(20),
	};

	private static TicketRecordV1 Ticket(string id, string group)
		=> new(id, "sys-" + id, group) { Fields = new Dictionary<string, string?> { ["short_description"] = "same" } };

	private static TicketDuplicateFindResultV1 OneMatch(string[] groups, string duplicateGroup, params string[] duplicateIds)
		=> FakeTicketDedupClient.Found(groups, (groups[0], Ticket("INC1", groups[0]), duplicateGroup, [.. duplicateIds.Select(id => Ticket(id, duplicateGroup))]));

	#region Invalid input

	/// <summary>
	/// Verifies that an invalid input faults the workflow before any step is scheduled.
	/// </summary>
	/// <param name="kind">Which input defect to build.</param>
	[Theory]
	[InlineData("no-groups")]
	[InlineData("no-rule")]
	[InlineData("bad-rule")]
	[InlineData("unknown-operator")]
	[InlineData("no-resolution")]
	[InlineData("bad-placeholder")]
	[InlineData("cross-group-single")]
	[InlineData("bad-batch")]
	public async Task Run_WithAnInvalidInput_FaultsBeforeAnyStepRuns(string kind)
	{
		// Arrange
		await using TicketDedupWorkflowHarness harness = TicketDedupWorkflowHarness.Start();
		TicketDedupInputV1 valid = TicketTestData.Input(_twoGroups);
		TicketDedupInputV1 input = kind switch
		{
			"no-groups" => valid with { AssignmentGroups = [] },
			"no-rule" => valid with { ComparisonRule = null! },
			"bad-rule" => valid with { ComparisonRule = TicketTestData.Rule("""{"a":1,"b":2}""") },
			"unknown-operator" => valid with { ComparisonRule = TicketTestData.Rule("""{"nope":[1,2]}""") },
			"no-resolution" => valid with { Resolution = null },
			"bad-placeholder" => valid with { Resolution = new TicketResolutionV1(new Dictionary<string, string> { ["close_notes"] = "see {primary.nope}" }) },
			"cross-group-single" => TicketTestData.Input("g1") with { Scope = TicketDedupScope.CrossGroup },
			"bad-batch" => valid with { ResolveBatchSize = 0 },
			_ => throw new ArgumentOutOfRangeException(nameof(kind)),
		};

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunDefaultAsync(input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(WorkflowStatus.Failed, run.Status);
		Assert.Null(run.Output);
		Assert.Empty(harness.Default.FindRequests);
		Assert.Empty(harness.Default.ResolveRequests);
	}

	/// <summary>
	/// Verifies that a run without a resolution names what is missing, instead of closing tickets with a default.
	/// </summary>
	[Fact]
	public async Task Run_WithoutAResolution_SaysSo()
	{
		// Arrange
		await using TicketDedupWorkflowHarness harness = TicketDedupWorkflowHarness.Start();

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunDefaultAsync(TicketTestData.Input(_twoGroups) with { Resolution = null }, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(WorkflowStatus.Failed, run.Status);
		Assert.Contains("resolution", run.FailureDetails!.ErrorMessage, StringComparison.OrdinalIgnoreCase);
	}

	#endregion

	#region Routing

	/// <summary>
	/// Verifies that a service key sends both steps to the ITSM instance it names, and nothing to the others.
	/// </summary>
	[Fact]
	public async Task Run_WithAServiceKey_RoutesBothStepsToThatInstance()
	{
		// Arrange
		HarnessOptions options = new();
		options.ServiceKeys.AddRange(["prod", "test"]);
		await using TicketDedupWorkflowHarness harness = TicketDedupWorkflowHarness.Start(options);
		harness.Clients["prod"].OnFind = (_, _) => OneMatch(_twoGroups, "g2", "INC20");
		TicketDedupInputV1 input = TicketTestData.Input(_twoGroups) with { ServiceKey = "prod" };

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunDefaultAsync(input, TestContext.Current.CancellationToken);

		// Assert
		Assert.True(run.Result.Succeeded);
		Assert.Single(harness.Clients["prod"].FindRequests);
		Assert.Single(harness.Clients["prod"].ResolveRequests);
		Assert.Empty(harness.Clients["test"].FindRequests);
		Assert.Empty(harness.Clients["test"].ResolveRequests);
		Assert.Empty(harness.Default.FindRequests);
		Assert.Empty(harness.Default.ResolveRequests);
	}

	/// <summary>
	/// Verifies that a run without a service key uses the default instance and leaves the keyed ones alone.
	/// </summary>
	[Fact]
	public async Task Run_WithoutAServiceKey_UsesTheDefaultInstance()
	{
		// Arrange
		HarnessOptions options = new();
		options.ServiceKeys.Add("prod");
		await using TicketDedupWorkflowHarness harness = TicketDedupWorkflowHarness.Start(options);
		harness.Default.OnFind = (_, _) => OneMatch(_twoGroups, "g2", "INC20");

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunDefaultAsync(TicketTestData.Input(_twoGroups), TestContext.Current.CancellationToken);

		// Assert
		Assert.True(run.Result.Succeeded);
		Assert.Single(harness.Default.FindRequests);
		Assert.Single(harness.Default.ResolveRequests);
		Assert.Empty(harness.Clients["prod"].FindRequests);
	}

	#endregion

	#region A derived workflow

	private static HarnessOptions ImportOptions(FakeImportSteps import)
	{
		HarnessOptions options = new()
		{
			ConfigureServices = services => services.AddKeyedSingleton<ITestImportSteps>(ImportDedupTestWorkflow.IMPORT_KEY, import),
			ConfigureWorker = builder =>
			{
				_ = builder.AddITSMTicketDedupWorkflow<ImportDedupTestWorkflow>();
				_ = builder.AddAnnotatedStepsFromInterface<ITestImportSteps>(ImportDedupTestWorkflow.IMPORT_KEY);
			},
		};
		return options;
	}

	/// <summary>
	/// Verifies that a workflow derived from the public base, with its own input type, name, version, and resolution check, runs next to the default one: the find goes through the standard
	/// steps, the resolution through its own step, and the default resolve step is never called.
	/// </summary>
	[Fact]
	public async Task Run_OfADerivedWorkflow_ResolvesThroughItsOwnStep()
	{
		// Arrange
		FakeImportSteps import = new();
		await using TicketDedupWorkflowHarness harness = TicketDedupWorkflowHarness.Start(ImportOptions(import));
		harness.Default.OnFind = (_, _) => OneMatch(_twoGroups, "g2", "INC20", "INC21");
		ImportDedupInputV1 input = new("incident", _twoGroups, TicketTestData.Rule(TicketTestData.EQUAL_TITLES_RULE), "u_dedup_staging");

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunAsync<TicketDedupResultV1>(ImportDedupTestWorkflow.NAME, "V1", input, TestContext.Current.CancellationToken);

		// Assert
		TicketDedupResultV1 result = run.Result;
		Assert.True(result.Succeeded);
		Assert.Equal(["INC20", "INC21"], result.Resolutions.Select(static outcome => outcome.Id));
		TestImportRequestV1 request = Assert.Single(import.Requests);
		Assert.Equal("u_dedup_staging", request.StagingTable);
		Assert.Equal(["INC20", "INC21"], request.TicketIds);
		Assert.Single(harness.Default.FindRequests);
		Assert.Empty(harness.Default.ResolveRequests);
	}

	/// <summary>
	/// Verifies that the overridden resolution check replaces the default one: the run needs a staging table and no resolution, and a blank table faults the run before any step.
	/// </summary>
	[Fact]
	public async Task Run_OfADerivedWorkflow_UsesItsOwnResolutionCheck()
	{
		// Arrange
		FakeImportSteps import = new();
		await using TicketDedupWorkflowHarness harness = TicketDedupWorkflowHarness.Start(ImportOptions(import));
		ImportDedupInputV1 input = new("incident", _twoGroups, TicketTestData.Rule(TicketTestData.EQUAL_TITLES_RULE), " ");

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunAsync<TicketDedupResultV1>(ImportDedupTestWorkflow.NAME, "V1", input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(WorkflowStatus.Failed, run.Status);
		Assert.Contains("StagingTable", run.FailureDetails!.ErrorMessage, StringComparison.Ordinal);
		Assert.Empty(harness.Default.FindRequests);
		Assert.Empty(import.Requests);
	}

	/// <summary>
	/// Verifies that a dry run of a derived workflow does not call its resolution or its resolution check.
	/// </summary>
	[Fact]
	public async Task Run_OfADerivedWorkflow_WithDryRun_ResolvesNothing()
	{
		// Arrange
		FakeImportSteps import = new();
		await using TicketDedupWorkflowHarness harness = TicketDedupWorkflowHarness.Start(ImportOptions(import));
		harness.Default.OnFind = (_, _) => OneMatch(_twoGroups, "g2", "INC20");
		ImportDedupInputV1 input = new("incident", _twoGroups, TicketTestData.Rule(TicketTestData.EQUAL_TITLES_RULE), string.Empty) { DryRun = true };

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunAsync<TicketDedupResultV1>(ImportDedupTestWorkflow.NAME, "V1", input, TestContext.Current.CancellationToken);

		// Assert
		Assert.True(run.Result.Succeeded);
		Assert.Empty(import.Requests);
		Assert.Empty(harness.Default.ResolveRequests);
	}

	#endregion

	#region Serialization boundary

	private const string DATE_SHAPED_RULE = """{"and":[{"==":[{"var":"primary.opened_at"},"2026-01-01T10:00:00+05:30"]},{"==":[{"var":"primary.score"},1.10]}]}""";

	/// <summary>Writes JSON without escaping <c>+</c> and other characters the default encoder rewrites, so the text of a rule can be compared as written.</summary>
	private static readonly JsonSerializerOptions _relaxedEscaping = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

	/// <summary>
	/// Verifies that the literals of the rule reach the find step as the caller wrote them: V1's converter rewrote a date-shaped string literal to its UTC form and <c>1.10</c> to <c>1.1</c>
	/// on the way in, whereas the workflow serializer keeps JSON text verbatim, so the rule the step receives is the rule the caller built.
	/// </summary>
	[Fact]
	public async Task Run_WithDateShapedLiteralsInTheRule_DeliversThemVerbatimToTheFindStep()
	{
		// Arrange
		await using TicketDedupWorkflowHarness harness = TicketDedupWorkflowHarness.Start();
		TicketDedupInputV1 input = TicketTestData.Input("g1") with { ComparisonRule = TicketTestData.Rule(DATE_SHAPED_RULE) };

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunDefaultAsync(input, TestContext.Current.CancellationToken);

		// Assert
		Assert.True(run.Result.Succeeded);
		TicketDuplicateFindRequestV1 find = Assert.Single(harness.Default.FindRequests);
		Assert.Equal(DATE_SHAPED_RULE, input.ComparisonRule.ToJsonString(_relaxedEscaping));
		Assert.Equal(DATE_SHAPED_RULE, find.ComparisonRule.ToJsonString(_relaxedEscaping));
	}

	/// <summary>
	/// Verifies, through the real step binding of the engine, that a date-shaped string in the request of a step reaches it byte for byte: the value of a resolution field that
	/// looks like a date (a ServiceNow date column) is not read as a date and written back in another form.
	/// </summary>
	[Fact]
	public async Task Run_WithADateShapedResolutionValue_DeliversItToTheResolveStepByteForByte()
	{
		// Arrange
		const string stamp = "2026-01-01T10:00:00+05:30";
		await using TicketDedupWorkflowHarness harness = TicketDedupWorkflowHarness.Start();
		harness.Default.OnFind = (_, _) => OneMatch(_twoGroups, "g2", "INC20");
		TicketDedupInputV1 input = TicketTestData.Input(_twoGroups) with
		{
			Resolution = new TicketResolutionV1(new Dictionary<string, string> { ["state"] = "7", ["u_closed_at"] = stamp, ["close_notes"] = "Duplicate of {primary.id}" }),
		};

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunDefaultAsync(input, TestContext.Current.CancellationToken);

		// Assert
		Assert.True(run.Result.Succeeded);
		TicketDuplicateResolveRequestV1 resolve = Assert.Single(harness.Default.ResolveRequests);
		Assert.Equal(stamp, resolve.Resolution.Fields["u_closed_at"]);
		Assert.Equal("7", resolve.Resolution.Fields["state"]);
	}

	#endregion

	#region Cancellation

	/// <summary>
	/// Verifies that a run whose token is already cancelled stops before any step is called, instead of running to a result.
	/// </summary>
	[Fact]
	public async Task Run_WithACancelledToken_StopsBeforeAnyStepRuns()
	{
		// Arrange
		await using TicketDedupWorkflowHarness harness = TicketDedupWorkflowHarness.Start();
		using CancellationTokenSource cancellation = new();
		await cancellation.CancelAsync();

		// Act & Assert
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => harness.RunDefaultAsync(TicketTestData.Input("g1"), cancellation.Token));
		Assert.Empty(harness.Default.FindRequests);
	}

	#endregion

	#region Every problem at once

	/// <summary>
	/// Verifies that an input with several problems faults once, with a message that names all of them, before any step runs.
	/// </summary>
	[Fact]
	public async Task Run_WithSeveralProblems_FaultsWithAllOfThem()
	{
		// Arrange
		await using TicketDedupWorkflowHarness harness = TicketDedupWorkflowHarness.Start();
		TicketDedupInputV1 input = TicketTestData.Input(_twoGroups) with { ResolveBatchSize = 0, TicketFilter = "a\nb", Retry = new TicketRetryPolicyV1 { MaxAttempts = 0 } };

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunDefaultAsync(input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(WorkflowStatus.Failed, run.Status);
		Assert.Contains("control characters", run.FailureDetails!.ErrorMessage, StringComparison.Ordinal);
		Assert.Contains("ResolveBatchSize", run.FailureDetails!.ErrorMessage, StringComparison.Ordinal);
		Assert.Contains("attempts", run.FailureDetails!.ErrorMessage, StringComparison.Ordinal);
		Assert.Empty(harness.Default.FindRequests);
	}

	/// <summary>
	/// Verifies that the resolution check of a derived workflow runs only on an input that is otherwise valid, so that an override is never handed input it cannot make sense of.
	/// </summary>
	[Fact]
	public async Task Run_OfADerivedWorkflow_WithAnInvalidInput_DoesNotAskTheResolutionCheck()
	{
		// Arrange
		FakeImportSteps import = new();
		await using TicketDedupWorkflowHarness harness = TicketDedupWorkflowHarness.Start(ImportOptions(import));
		ImportDedupInputV1 input = new("incident", [" "], TicketTestData.Rule(TicketTestData.EQUAL_TITLES_RULE), string.Empty);

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunAsync<TicketDedupResultV1>(ImportDedupTestWorkflow.NAME, "V1", input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(WorkflowStatus.Failed, run.Status);
		Assert.Contains("Assignment group #0 is blank", run.FailureDetails!.ErrorMessage, StringComparison.Ordinal);
		Assert.DoesNotContain("StagingTable", run.FailureDetails!.ErrorMessage, StringComparison.Ordinal);
	}

	#endregion
}
