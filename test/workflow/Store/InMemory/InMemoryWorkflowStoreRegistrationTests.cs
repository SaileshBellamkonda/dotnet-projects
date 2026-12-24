// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Tests <c>AddInMemoryWorkflowStore</c>. The registration keys behave as those of <c>AddPostgreSqlWorkflowStore</c>
/// do, and the data is shared within one service provider and apart per hub.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class InMemoryWorkflowStoreRegistrationTests
{
	[Fact]
	public async Task AddInMemoryWorkflowStore_WithoutAKey_RegistersOneStoreOfTheConfiguredHub()
	{
		await using ServiceProvider provider = new ServiceCollection()
			.AddInMemoryWorkflowStore(options => options.HubName = "orders")
			.BuildServiceProvider();

		IWorkflowStore store = provider.GetRequiredService<IWorkflowStore>();

		Assert.Equal("orders", store.HubName);
		Assert.Same(store, provider.GetRequiredService<IWorkflowStore>());
	}

	[Fact]
	public async Task AddInMemoryWorkflowStore_WithAKey_RegistersAKeyedStoreOnly()
	{
		await using ServiceProvider provider = new ServiceCollection()
			.AddInMemoryWorkflowStore(options => options.HubName = "orders", serviceKey: "tenant")
			.BuildServiceProvider();

		Assert.Equal("orders", provider.GetRequiredKeyedService<IWorkflowStore>("tenant").HubName);
		Assert.Null(provider.GetService<IWorkflowStore>());
	}

	[Fact]
	public async Task AddInMemoryWorkflowStore_WithABlankKey_RegistersTheUnkeyedStore()
	{
		await using ServiceProvider provider = new ServiceCollection()
			.AddInMemoryWorkflowStore(options => options.HubName = "orders", serviceKey: " ")
			.BuildServiceProvider();

		Assert.Equal("orders", provider.GetRequiredService<IWorkflowStore>().HubName);
	}

	[Fact]
	public async Task AddInMemoryWorkflowStore_TwoRegistrationsOfOneHub_ShareItsData()
	{
		await using ServiceProvider provider = new ServiceCollection()
			.AddInMemoryWorkflowStore(options => options.HubName = "orders", serviceKey: "client")
			.AddInMemoryWorkflowStore(options => options.HubName = "orders", serviceKey: "worker")
			.BuildServiceProvider();

		await CreateAsync(provider.GetRequiredKeyedService<IWorkflowStore>("client"), "one");

		Assert.NotNull(await ReadAsync(provider.GetRequiredKeyedService<IWorkflowStore>("worker"), "one"));
	}

	[Fact]
	public async Task AddInMemoryWorkflowStore_TwoHubs_DoNotSeeEachOthersData()
	{
		await using ServiceProvider provider = new ServiceCollection()
			.AddInMemoryWorkflowStore(options => options.HubName = "orders", serviceKey: "orders")
			.AddInMemoryWorkflowStore(options => options.HubName = "billing", serviceKey: "billing")
			.BuildServiceProvider();

		await CreateAsync(provider.GetRequiredKeyedService<IWorkflowStore>("orders"), "one");

		IWorkflowStore billing = provider.GetRequiredKeyedService<IWorkflowStore>("billing");
		Assert.Null(await ReadAsync(billing, "one"));
		Assert.Null(await billing.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.Zero, TestContext.Current.CancellationToken));
	}

	// The client and the worker of a hub are separate stores, and work of the one has to wake the other.
	[Fact]
	public async Task AddInMemoryWorkflowStore_WorkOfTheClient_WakesTheWaitingWorkerOfTheSameHub()
	{
		await using ServiceProvider provider = new ServiceCollection()
			.AddSingleton<TimeProvider>(new StalledTimeProvider())
			.AddInMemoryWorkflowStore(options => options.HubName = "orders", serviceKey: "client")
			.AddInMemoryWorkflowStore(options => options.HubName = "orders", serviceKey: "worker")
			.BuildServiceProvider();
		Task<WorkflowClaim?> claim = provider.GetRequiredKeyedService<IWorkflowStore>("worker")
			.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromMinutes(5), TestContext.Current.CancellationToken);
		Assert.False(claim.IsCompleted);

		await CreateAsync(provider.GetRequiredKeyedService<IWorkflowStore>("client"), "one");

		WorkflowClaim? claimed = await claim.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
		Assert.Equal("one", claimed?.InstanceId);
		Assert.IsAssignableFrom<IWorkAvailableSignal>(provider.GetRequiredKeyedService<IWorkflowStore>("worker"));
	}

	[Theory]
	[InlineData("", 60, nameof(InMemoryWorkflowStoreOptions.HubName))]
	[InlineData("orders", 0, nameof(InMemoryWorkflowStoreOptions.LeaseDuration))]
	public async Task AddInMemoryWorkflowStore_WithARefusedOption_FailsWhenTheStoreIsResolved(string hubName, int leaseSeconds, string property)
	{
		await using ServiceProvider provider = new ServiceCollection()
			.AddInMemoryWorkflowStore(options =>
			{
				options.HubName = hubName;
				options.LeaseDuration = TimeSpan.FromSeconds(leaseSeconds);
			})
			.BuildServiceProvider();

		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => provider.GetRequiredService<IWorkflowStore>());

		Assert.Contains(property, exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task AddInMemoryWorkflowStore_WithoutAWorkerRetention_FailsWhenTheStoreIsResolved()
	{
		await using ServiceProvider provider = new ServiceCollection()
			.AddInMemoryWorkflowStore(options =>
			{
				options.HubName = "orders";
				options.WorkerRetention = TimeSpan.Zero;
			})
			.BuildServiceProvider();

		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => provider.GetRequiredService<IWorkflowStore>());

		Assert.Contains(nameof(InMemoryWorkflowStoreOptions.WorkerRetention), exception.Message, StringComparison.Ordinal);
	}

	private static Task CreateAsync(IWorkflowStore store, string instanceId)
		=> store.CreateWorkflowAsync(new CreateWorkflowRequest
		{
			InstanceId = instanceId,
			ExecutionId = Guid.NewGuid().ToString("N"),
			ExecutionCreatedAt = DateTime.UtcNow,
			Name = "Order",
			Version = "1.0",
			StartMessagePayload = "{}",
			DedupeStatuses = [],
		}, TestContext.Current.CancellationToken);

	private static Task<WorkflowSnapshot?> ReadAsync(IWorkflowStore store, string instanceId)
		=> store.GetWorkflowStateAsync(instanceId, null, TestContext.Current.CancellationToken);
}
