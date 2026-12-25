// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Tests that the store keeps copies of what it is given and returns copies of what it keeps. A database does this by
/// itself, so the conformance kit has no case for it.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class InMemoryWorkflowStoreCopyTests : IAsyncDisposable
{
	private readonly InMemoryWorkflowStore _store = new(new InMemoryWorkflowStoreOptions { HubName = "copies" });

	public ValueTask DisposeAsync() => _store.DisposeAsync();

	[Fact]
	public async Task CreateWorkflowAsync_KeepsACopyOfTheTags()
	{
		Dictionary<string, string> tags = new() { ["team"] = "blue" };
		await CreateAsync(tags);

		tags["team"] = "red";
		WorkflowSnapshot? state = await ReadAsync();

		Assert.Equal("blue", state?.Tags?["team"]);
	}

	[Fact]
	public async Task GetWorkflowStateAsync_ReturnsACopyOfTheTags()
	{
		await CreateAsync(new Dictionary<string, string> { ["team"] = "blue" });
		WorkflowSnapshot? first = await ReadAsync();

		Dictionary<string, string> returned = Assert.IsType<Dictionary<string, string>>(first?.Tags);
		returned["team"] = "red";
		WorkflowSnapshot? second = await ReadAsync();

		Assert.Equal("blue", second?.Tags?["team"]);
	}

	private Task CreateAsync(Dictionary<string, string> tags)
		=> ((IWorkflowStore)_store).CreateWorkflowAsync(new CreateWorkflowRequest
		{
			InstanceId = "one",
			ExecutionId = "first",
			ExecutionCreatedAt = DateTime.UtcNow,
			Name = "Order",
			Version = "1.0",
			StartMessagePayload = "{}",
			Tags = tags,
			DedupeStatuses = [],
		}, TestContext.Current.CancellationToken);

	private Task<WorkflowSnapshot?> ReadAsync()
		=> ((IWorkflowStore)_store).GetWorkflowStateAsync("one", null, TestContext.Current.CancellationToken);
}
