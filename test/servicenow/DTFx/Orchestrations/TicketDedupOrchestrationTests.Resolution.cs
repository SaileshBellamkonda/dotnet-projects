// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.ServiceNow.DTFx.Harness;

namespace GoldBull.ServiceNow.DTFx.Orchestrations;

public sealed partial class TicketDedupOrchestrationTests
{
	#region Resolution

	/// <summary>
	/// Verifies the default flow: the duplicates are found with the resolved scope, then resolved in one batch, and the result lists everything.
	/// </summary>
	[Fact]
	public async Task Run_ByDefault_FindsThenResolvesEveryDuplicateInOneBatch()
	{
		// Arrange
		await using TicketDedupOrchestrationHarness harness = await TicketDedupOrchestrationHarness.StartAsync();
		harness.Default.OnFind = (_, _) => OneMatch(_twoGroups, "g2", "INC20", "INC21");
		TicketDedupInputV1 input = TicketTestData.Input(_twoGroups);

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunDefaultAsync(input, TestContext.Current.CancellationToken);

		// Assert
		TicketDedupResultV1 result = run.Result;
		Assert.True(result.Succeeded);
		Assert.False(result.DryRun);
		Assert.Null(result.ErrorCode);
		Assert.Equal(TicketDedupScope.CrossGroup, result.EffectiveScope);
		Assert.Equal(["INC1"], result.Primaries.Keys);
		Assert.Equal(["INC20", "INC21"], result.Duplicates["g1"]["INC1"]["g2"].Select(static ticket => ticket.Id));
		Assert.Equal(["INC20", "INC21"], result.Resolutions.Select(static outcome => outcome.Id));
		Assert.All(result.Resolutions, static outcome =>
		{
			Assert.Equal(TicketResolveStatus.Resolved, outcome.Status);
			Assert.Equal("INC1", outcome.PrimaryId);
		});

		TicketDuplicateFindRequestV1 find = Assert.Single(harness.Default.FindRequests);
		Assert.Equal(TicketDedupScope.CrossGroup, find.Scope);
		Assert.Equal(_twoGroups, find.AssignmentGroups);
		TicketDuplicateResolveRequestV1 resolve = Assert.Single(harness.Default.ResolveRequests);
		Assert.Equal("incident", resolve.TicketType);
		Assert.Equal(["INC20", "INC21"], resolve.Items.Select(static item => item.Duplicate.Id));
		Assert.Equal(input.Resolution!.Fields, resolve.Resolution.Fields);
	}

	/// <summary>
	/// Verifies that a primary without duplicates is reported by the run and is not resolved.
	/// </summary>
	[Fact]
	public async Task Run_WithAPrimaryWithoutDuplicates_ReportsItAndResolvesOnlyTheDuplicates()
	{
		// Arrange
		await using TicketDedupOrchestrationHarness harness = await TicketDedupOrchestrationHarness.StartAsync();
		harness.Default.OnFind = (_, _) =>
		{
			TicketDuplicateFindResultV1 found = OneMatch(_twoGroups, "g2", "INC20");
			found.Primaries["INC9"] = Ticket("INC9", "g2");
			return found;
		};

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunDefaultAsync(TicketTestData.Input(_twoGroups), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["INC1", "INC9"], run.Result.Primaries.Keys.Order(StringComparer.Ordinal));
		TicketDuplicateResolveItemV1 item = Assert.Single(Assert.Single(harness.Default.ResolveRequests).Items);
		Assert.Equal(("INC20", "INC1"), (item.Duplicate.Id, item.Primary.Id));
		Assert.Equal(["INC20"], run.Result.Resolutions.Select(static outcome => outcome.Id));
	}

	/// <summary>
	/// Verifies that the effective scope is decided by the number of groups unless the caller names one, and that the result echoes the scope that was used.
	/// </summary>
	/// <param name="groupCount">The number of assignment groups.</param>
	/// <param name="scope">The explicit scope, or <see langword="null"/> for the default.</param>
	/// <param name="expected">The scope the run is expected to use.</param>
	[Theory]
	[InlineData(1, null, TicketDedupScope.WithinGroup)]
	[InlineData(2, null, TicketDedupScope.CrossGroup)]
	[InlineData(3, null, TicketDedupScope.CrossGroup)]
	[InlineData(1, TicketDedupScope.All, TicketDedupScope.All)]
	[InlineData(3, TicketDedupScope.WithinGroup, TicketDedupScope.WithinGroup)]
	public async Task Run_EchoesTheEffectiveScope(int groupCount, TicketDedupScope? scope, TicketDedupScope expected)
	{
		// Arrange
		await using TicketDedupOrchestrationHarness harness = await TicketDedupOrchestrationHarness.StartAsync();
		TicketDedupInputV1 input = TicketTestData.Input([.. Enumerable.Range(1, groupCount).Select(static index => "g" + index.ToString(CultureInfo.InvariantCulture))]) with { Scope = scope };

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunDefaultAsync(input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(expected, run.Result.EffectiveScope);
		Assert.Equal(expected, Assert.Single(harness.Default.FindRequests).Scope);
	}

	/// <summary>
	/// Verifies that a dry run reports the duplicates, resolves nothing, and needs no resolution.
	/// </summary>
	[Fact]
	public async Task Run_WithDryRun_ReportsDuplicatesAndResolvesNothing()
	{
		// Arrange
		await using TicketDedupOrchestrationHarness harness = await TicketDedupOrchestrationHarness.StartAsync();
		harness.Default.OnFind = (_, _) => OneMatch(_twoGroups, "g2", "INC20");
		TicketDedupInputV1 input = TicketTestData.Input(_twoGroups) with { DryRun = true, Resolution = null };

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunDefaultAsync(input, TestContext.Current.CancellationToken);

		// Assert
		TicketDedupResultV1 result = run.Result;
		Assert.True(result.Succeeded);
		Assert.True(result.DryRun);
		Assert.Equal(["INC20"], result.Duplicates["g1"]["INC1"]["g2"].Select(static ticket => ticket.Id));
		Assert.Empty(result.Resolutions);
		Assert.Empty(harness.Default.ResolveRequests);
	}

	/// <summary>
	/// Verifies that a run that finds no duplicate resolves nothing and succeeds.
	/// </summary>
	[Fact]
	public async Task Run_WithoutDuplicates_ResolvesNothing()
	{
		// Arrange
		await using TicketDedupOrchestrationHarness harness = await TicketDedupOrchestrationHarness.StartAsync();

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunDefaultAsync(TicketTestData.Input("g1"), TestContext.Current.CancellationToken);

		// Assert
		Assert.True(run.Result.Succeeded);
		Assert.Empty(run.Result.Duplicates);
		Assert.Empty(run.Result.Resolutions);
		Assert.Empty(harness.Default.ResolveRequests);
	}

	/// <summary>
	/// Verifies that the batch size is honored: five duplicates with a batch size of two go out in batches of two, two, and one, in a fixed order.
	/// </summary>
	[Fact]
	public async Task Run_WithABatchSize_SendsTheDuplicatesInBatchesInOrder()
	{
		// Arrange
		await using TicketDedupOrchestrationHarness harness = await TicketDedupOrchestrationHarness.StartAsync();
		harness.Default.OnFind = (_, _) => OneMatch(_twoGroups, "g2", "INC20", "INC21", "INC22", "INC23", "INC24");
		TicketDedupInputV1 input = TicketTestData.Input(_twoGroups) with { ResolveBatchSize = 2 };

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunDefaultAsync(input, TestContext.Current.CancellationToken);

		// Assert
		Assert.True(run.Result.Succeeded);
		Assert.Equal([2, 2, 1], harness.Default.ResolveRequests.Select(static request => request.Items.Count));
		Assert.Equal(["INC20", "INC21", "INC22", "INC23", "INC24"], harness.Default.ResolveRequests.SelectMany(static request => request.Items).Select(static item => item.Duplicate.Id));
		Assert.Equal(["INC20", "INC21", "INC22", "INC23", "INC24"], run.Result.Resolutions.Select(static outcome => outcome.Id));
	}

	/// <summary>
	/// Verifies that duplicates are ordered by the order of their primary's group, not by the order the find listed the groups in.
	/// </summary>
	[Fact]
	public async Task Run_OrdersTheDuplicatesByTheGroupOfTheirPrimary()
	{
		// Arrange
		string[] groups = ["g1", "g2", "g3"];
		await using TicketDedupOrchestrationHarness harness = await TicketDedupOrchestrationHarness.StartAsync();
		harness.Default.OnFind = (_, _) => FakeTicketDedupClient.Found(
			groups,
			("g2", Ticket("INC2", "g2"), "g3", [Ticket("INC30", "g3")]),
			("g1", Ticket("INC1", "g1"), "g3", [Ticket("INC31", "g3")]),
			("g1", Ticket("INC1", "g1"), "g2", [Ticket("INC21", "g2")]));

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunDefaultAsync(TicketTestData.Input(groups), TestContext.Current.CancellationToken);

		// Assert
		Assert.True(run.Result.Succeeded);
		Assert.Equal(["INC21", "INC31", "INC30"], harness.Default.ResolveRequests.SelectMany(static request => request.Items).Select(static item => item.Duplicate.Id));
	}

	#endregion
}
