// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.ServiceNow.DTFx.Harness;

namespace GoldBull.ServiceNow.DTFx.Orchestrations;

/// <summary>
/// Runs the ticket-dedup orchestration on a real in-process engine against fake activities. Every run is also replayed offline by the harness, which fails the test when the body took a
/// decision on replay that differs from the live run.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class TicketDedupOrchestrationTests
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

	private static TicketDuplicateFindResultV1 OneMatch(string[] groups, string duplicateGroup, params IReadOnlyList<string> duplicateIds)
		=> FakeTicketDedupClient.Found(groups, (groups[0], Ticket("INC1", groups[0]), duplicateGroup, [.. duplicateIds.Select(id => Ticket(id, duplicateGroup))]));

	#region Invalid input

	/// <summary>
	/// Verifies that an invalid input faults the orchestration before any activity is scheduled.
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
	public async Task Run_WithAnInvalidInput_FaultsBeforeAnyActivityRuns(string kind)
	{
		// Arrange
		await using TicketDedupOrchestrationHarness harness = await TicketDedupOrchestrationHarness.StartAsync();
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
		Assert.Equal(OrchestrationStatus.Failed, run.State.OrchestrationStatus);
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
		await using TicketDedupOrchestrationHarness harness = await TicketDedupOrchestrationHarness.StartAsync();

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunDefaultAsync(TicketTestData.Input(_twoGroups) with { Resolution = null }, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(OrchestrationStatus.Failed, run.State.OrchestrationStatus);
		Assert.Contains("resolution", run.State.Output, StringComparison.OrdinalIgnoreCase);
	}

	#endregion

	#region Routing

	/// <summary>
	/// Verifies that a service key sends both activities to the ITSM instance it names, and nothing to the others.
	/// </summary>
	[Fact]
	public async Task Run_WithAServiceKey_RoutesBothActivitiesToThatInstance()
	{
		// Arrange
		HarnessOptions options = new();
		options.ServiceKeys.AddRange(["prod", "test"]);
		await using TicketDedupOrchestrationHarness harness = await TicketDedupOrchestrationHarness.StartAsync(options);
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
		await using TicketDedupOrchestrationHarness harness = await TicketDedupOrchestrationHarness.StartAsync(options);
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

	#region A derived orchestration

	private static HarnessOptions ImportOptions(FakeImportActivities import)
	{
		HarnessOptions options = new()
		{
			ConfigureServices = services => services.AddKeyedSingleton<ITestImportActivities>(ImportDedupTestOrchestration.IMPORT_KEY, import),
			ConfigureWorker = builder =>
			{
				_ = builder.AddITSMTicketDedupOrchestration<ImportDedupTestOrchestration>();
				_ = builder.AddAnnotatedActivitiesFromInterface<ITestImportActivities>(ImportDedupTestOrchestration.IMPORT_KEY);
			},
		};
		return options;
	}

	/// <summary>
	/// Verifies that an orchestration derived from the public base, with its own input type, name, version, and resolution check, runs next to the default one: the find goes through the standard
	/// activities, the resolution through its own activity, and the default resolve activity is never called.
	/// </summary>
	[Fact]
	public async Task Run_OfADerivedOrchestration_ResolvesThroughItsOwnActivity()
	{
		// Arrange
		FakeImportActivities import = new();
		await using TicketDedupOrchestrationHarness harness = await TicketDedupOrchestrationHarness.StartAsync(ImportOptions(import));
		harness.Default.OnFind = (_, _) => OneMatch(_twoGroups, "g2", "INC20", "INC21");
		ImportDedupInputV1 input = new("incident", _twoGroups, TicketTestData.Rule(TicketTestData.EQUAL_TITLES_RULE), "u_dedup_staging");

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunAsync<TicketDedupResultV1>(ImportDedupTestOrchestration.NAME, "V1", input, TestContext.Current.CancellationToken);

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
	/// Verifies that the overridden resolution check replaces the default one: the run needs a staging table and no resolution, and a blank table faults the run before any activity.
	/// </summary>
	[Fact]
	public async Task Run_OfADerivedOrchestration_UsesItsOwnResolutionCheck()
	{
		// Arrange
		FakeImportActivities import = new();
		await using TicketDedupOrchestrationHarness harness = await TicketDedupOrchestrationHarness.StartAsync(ImportOptions(import));
		ImportDedupInputV1 input = new("incident", _twoGroups, TicketTestData.Rule(TicketTestData.EQUAL_TITLES_RULE), " ");

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunAsync<TicketDedupResultV1>(ImportDedupTestOrchestration.NAME, "V1", input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(OrchestrationStatus.Failed, run.State.OrchestrationStatus);
		Assert.Contains("StagingTable", run.State.Output, StringComparison.Ordinal);
		Assert.Empty(harness.Default.FindRequests);
		Assert.Empty(import.Requests);
	}

	/// <summary>
	/// Verifies that a dry run of a derived orchestration does not call its resolution or its resolution check.
	/// </summary>
	[Fact]
	public async Task Run_OfADerivedOrchestration_WithDryRun_ResolvesNothing()
	{
		// Arrange
		FakeImportActivities import = new();
		await using TicketDedupOrchestrationHarness harness = await TicketDedupOrchestrationHarness.StartAsync(ImportOptions(import));
		harness.Default.OnFind = (_, _) => OneMatch(_twoGroups, "g2", "INC20");
		ImportDedupInputV1 input = new("incident", _twoGroups, TicketTestData.Rule(TicketTestData.EQUAL_TITLES_RULE), string.Empty) { DryRun = true };

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunAsync<TicketDedupResultV1>(ImportDedupTestOrchestration.NAME, "V1", input, TestContext.Current.CancellationToken);

		// Assert
		Assert.True(run.Result.Succeeded);
		Assert.Empty(import.Requests);
		Assert.Empty(harness.Default.ResolveRequests);
	}

	#endregion

	#region Serialization boundary

	private const string DATE_SHAPED_RULE = """{"and":[{"==":[{"var":"primary.opened_at"},"2026-01-01T10:00:00+05:30"]},{"==":[{"var":"primary.score"},1.10]}]}""";

	/// <summary>
	/// Pins the known limitation of the rule: the converter of the framework reads dates when it deserializes the orchestration input, so a date-shaped string literal reaches the find
	/// activity in its normalized UTC form and <c>1.10</c> as <c>1.1</c>, whatever the caller wrote. If a change of the converter or of the argument binding alters this, the test says so
	/// and the documentation of <c>ComparisonRule</c> has to follow.
	/// </summary>
	[Fact]
	public async Task Run_WithDateShapedLiteralsInTheRule_DeliversThemNormalizedToTheFindActivity()
	{
		// Arrange
		await using TicketDedupOrchestrationHarness harness = await TicketDedupOrchestrationHarness.StartAsync();
		TicketDedupInputV1 input = TicketTestData.Input("g1") with { ComparisonRule = TicketTestData.Rule(DATE_SHAPED_RULE) };

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunDefaultAsync(input, TestContext.Current.CancellationToken);

		// Assert
		Assert.True(run.Result.Succeeded);
		TicketDuplicateFindRequestV1 find = Assert.Single(harness.Default.FindRequests);
		Assert.Contains("2026-01-01T10:00:00+05:30", input.ComparisonRule.ToString(Newtonsoft.Json.Formatting.None), StringComparison.Ordinal);
		Assert.Equal(
			"""{"and":[{"==":[{"var":"primary.opened_at"},"2026-01-01T04:30:00Z"]},{"==":[{"var":"primary.score"},1.1]}]}""",
			find.ComparisonRule.ToString(Newtonsoft.Json.Formatting.None));
	}

	/// <summary>
	/// Verifies, through the real activity binding of the engine, that a date-shaped string in the request of an activity reaches it byte for byte: the value of a resolution field that
	/// looks like a date (a ServiceNow date column) is not read as a date and written back in another form.
	/// </summary>
	[Fact]
	public async Task Run_WithADateShapedResolutionValue_DeliversItToTheResolveActivityByteForByte()
	{
		// Arrange
		const string stamp = "2026-01-01T10:00:00+05:30";
		await using TicketDedupOrchestrationHarness harness = await TicketDedupOrchestrationHarness.StartAsync();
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

	#region Every problem at once

	/// <summary>
	/// Verifies that an input with several problems faults once, with a message that names all of them, before any activity runs.
	/// </summary>
	[Fact]
	public async Task Run_WithSeveralProblems_FaultsWithAllOfThem()
	{
		// Arrange
		await using TicketDedupOrchestrationHarness harness = await TicketDedupOrchestrationHarness.StartAsync();
		TicketDedupInputV1 input = TicketTestData.Input(_twoGroups) with { ResolveBatchSize = 0, TicketFilter = "a\nb", Retry = new TicketRetryPolicyV1 { MaxAttempts = 0 } };

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunDefaultAsync(input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(OrchestrationStatus.Failed, run.State.OrchestrationStatus);
		Assert.Contains("control characters", run.State.Output, StringComparison.Ordinal);
		Assert.Contains("ResolveBatchSize", run.State.Output, StringComparison.Ordinal);
		Assert.Contains("attempts", run.State.Output, StringComparison.Ordinal);
		Assert.Empty(harness.Default.FindRequests);
	}

	/// <summary>
	/// Verifies that the resolution check of a derived orchestration runs only on an input that is otherwise valid, so that an override is never handed input it cannot make sense of.
	/// </summary>
	[Fact]
	public async Task Run_OfADerivedOrchestration_WithAnInvalidInput_DoesNotAskTheResolutionCheck()
	{
		// Arrange
		FakeImportActivities import = new();
		await using TicketDedupOrchestrationHarness harness = await TicketDedupOrchestrationHarness.StartAsync(ImportOptions(import));
		ImportDedupInputV1 input = new("incident", [" "], TicketTestData.Rule(TicketTestData.EQUAL_TITLES_RULE), string.Empty);

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunAsync<TicketDedupResultV1>(ImportDedupTestOrchestration.NAME, "V1", input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(OrchestrationStatus.Failed, run.State.OrchestrationStatus);
		Assert.Contains("Assignment group #0 is blank", run.State.Output, StringComparison.Ordinal);
		Assert.DoesNotContain("StagingTable", run.State.Output, StringComparison.Ordinal);
	}

	#endregion
}
