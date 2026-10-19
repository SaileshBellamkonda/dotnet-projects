// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// Proves <see cref="WorkflowServiceCollectionExtensions.AddWorkflowWorker"/> resolves its
/// <see cref="IWorkflowStore"/> from the correct DI slot — keyed when a <c>serviceKey</c> is supplied, non-keyed
/// otherwise — mirroring <see cref="WorkflowServiceCollectionExtensions.AddWorkflowClient"/>'s existing keying.
/// </summary>
/// <remarks>
/// <see cref="WorkflowWorker"/> exposes no public way to inspect which store instance it captured, so these tests
/// prove resolution through DI's own failure/success behaviour rather than internal state: a worker built against
/// a key that has no matching registration must fail to resolve, and two distinct keys must each resolve their
/// own singleton.
/// </remarks>
public sealed class WorkflowServiceCollectionExtensionsTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddWorkflowWorker_NonKeyed_ResolvesAgainstTheNonKeyedStore()
	{
		ServiceCollection services = new();
		services.AddSingleton<IWorkflowStore>(new StubWorkflowStore());

		services.AddWorkflowWorker();

		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.NotNull(provider.GetRequiredService<WorkflowWorker>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddWorkflowWorker_NonKeyed_DoesNotFallBackToAKeyedStore()
	{
		// Only a keyed registration exists — the non-keyed slot AddWorkflowWorker() reads from is genuinely empty.
		ServiceCollection services = new();
		services.AddKeyedSingleton<IWorkflowStore>("tenant-a", new StubWorkflowStore());

		services.AddWorkflowWorker();

		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Throws<InvalidOperationException>(() => provider.GetRequiredService<WorkflowWorker>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddWorkflowWorker_Keyed_ResolvesAgainstTheStoreRegisteredUnderTheSameKey()
	{
		ServiceCollection services = new();
		services.AddKeyedSingleton<IWorkflowStore>("tenant-a", new StubWorkflowStore());

		services.AddWorkflowWorker(serviceKey: "tenant-a");

		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.NotNull(provider.GetRequiredKeyedService<WorkflowWorker>("tenant-a"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddWorkflowWorker_Keyed_DoesNotFallBackToTheNonKeyedStore()
	{
		// Only a non-keyed registration exists — the keyed slot AddWorkflowWorker(serviceKey: ...) reads from is
		// genuinely empty, so it must not silently resolve the unrelated non-keyed store instead.
		ServiceCollection services = new();
		services.AddSingleton<IWorkflowStore>(new StubWorkflowStore());

		services.AddWorkflowWorker(serviceKey: "tenant-a");

		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Throws<InvalidOperationException>(() => provider.GetRequiredKeyedService<WorkflowWorker>("tenant-a"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddWorkflowWorker_TwoDistinctKeys_EachResolvesItsOwnSingleton()
	{
		ServiceCollection services = new();
		services.AddKeyedSingleton<IWorkflowStore>("tenant-a", new StubWorkflowStore());
		services.AddKeyedSingleton<IWorkflowStore>("tenant-b", new StubWorkflowStore());

		services.AddWorkflowWorker(serviceKey: "tenant-a");
		services.AddWorkflowWorker(serviceKey: "tenant-b");

		using ServiceProvider provider = services.BuildServiceProvider();

		WorkflowWorker workerA = provider.GetRequiredKeyedService<WorkflowWorker>("tenant-a");
		WorkflowWorker workerB = provider.GetRequiredKeyedService<WorkflowWorker>("tenant-b");

		Assert.NotSame(workerA, workerB);
		// A keyed singleton resolves to the same instance on every call, exactly like the non-keyed form.
		Assert.Same(workerA, provider.GetRequiredKeyedService<WorkflowWorker>("tenant-a"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddWorkflowWorker_CalledTwiceNonKeyed_MergesRegistrationsOntoOneWorkerAndRegistersOnlyOneHostedService()
	{
		// Before the fix, the second call's builder was a disconnected instance whose registrations were silently
		// discarded by the shared worker's TryAddSingleton — while its own AddHostedService call was NOT
		// deduplicated the same way, producing a second hosted service that would crash trying to start an
		// already-started worker the moment the host actually ran.
		ServiceCollection services = new();
		services.AddSingleton<IWorkflowStore>(new StubWorkflowStore());

		services.AddWorkflowWorker(builder => builder.AddWorkflow(_ => null!, "First", "1.0"));
		services.AddWorkflowWorker(builder => builder.AddWorkflow(_ => null!, "Second", "1.0"));

		using ServiceProvider provider = services.BuildServiceProvider();
		WorkflowWorker worker = provider.GetRequiredService<WorkflowWorker>();

		Assert.Contains("First", worker.RegisteredWorkflowNames);
		Assert.Contains("Second", worker.RegisteredWorkflowNames);
		Assert.Single(provider.GetServices<IHostedService>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddWorkflowWorker_CalledTwiceKeyed_MergesRegistrationsOntoOneWorkerAndRegistersOnlyOneHostedService()
	{
		ServiceCollection services = new();
		services.AddKeyedSingleton<IWorkflowStore>("tenant-a", new StubWorkflowStore());

		services.AddWorkflowWorker(builder => builder.AddWorkflow(_ => null!, "First", "1.0"), serviceKey: "tenant-a");
		services.AddWorkflowWorker(builder => builder.AddWorkflow(_ => null!, "Second", "1.0"), serviceKey: "tenant-a");

		using ServiceProvider provider = services.BuildServiceProvider();
		WorkflowWorker worker = provider.GetRequiredKeyedService<WorkflowWorker>("tenant-a");

		Assert.Contains("First", worker.RegisteredWorkflowNames);
		Assert.Contains("Second", worker.RegisteredWorkflowNames);
		Assert.Single(provider.GetServices<IHostedService>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddWorkflowWorker_CalledTwiceNonKeyed_SecondCallsConfigureOptionsStillApplies()
	{
		// The options-validation chain is only built once (see the fix's own remarks), but a second call's
		// Configure delegate must still take effect — Configure composes across calls, unlike the validators.
		ServiceCollection services = new();
		services.AddSingleton<IWorkflowStore>(new StubWorkflowStore());

		services.AddWorkflowWorker(configureOptions: options => options.MaxConcurrentWorkflows = 5);
		services.AddWorkflowWorker(configureOptions: options => options.MaxConcurrentSteps = 9);

		using ServiceProvider provider = services.BuildServiceProvider();
		WorkflowWorker worker = provider.GetRequiredService<WorkflowWorker>();

		Assert.Equal(5, worker.MaxConcurrentWorkflows);
		Assert.Equal(9, worker.MaxConcurrentSteps);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddWorkflowWorker_KeepsCompilingWithOnlyTheConfigureArgument()
	{
		// The existing single-argument call shape (AddWorkflowWorker(builder => ...)) must keep compiling once
		// serviceKey is added — it is placed after configure specifically so this keeps resolving positionally.
		ServiceCollection services = new();
		services.AddSingleton<IWorkflowStore>(new StubWorkflowStore());
		bool configured = false;

		services.AddWorkflowWorker(_ => configured = true);

		using ServiceProvider provider = services.BuildServiceProvider();
		provider.GetRequiredService<WorkflowWorker>();

		Assert.True(configured);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddWorkflowWorker_ConfigureOptions_AppliesThemToTheBuiltWorker()
	{
		ServiceCollection services = new();
		services.AddSingleton<IWorkflowStore>(new StubWorkflowStore());

		services.AddWorkflowWorker(configureOptions: options =>
		{
			options.MaxConcurrentWorkflows = 7;
			options.MaxDeliveryAttempts = 3;
			options.GracefulStopTimeout = TimeSpan.FromSeconds(5);
		});

		using ServiceProvider provider = services.BuildServiceProvider();
		WorkflowWorker worker = provider.GetRequiredService<WorkflowWorker>();

		Assert.Equal(7, worker.MaxConcurrentWorkflows);
		Assert.Equal(3, worker.MaxDeliveryAttempts);
		Assert.Equal(TimeSpan.FromSeconds(5), worker.GracefulStopTimeout);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("tenant-a")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddWorkflowClient_ResolvesTheApprovalClientAsTheSameInstance(string? serviceKey)
	{
		ServiceCollection services = new();
		if (serviceKey is null)
		{
			services.AddSingleton<IWorkflowStore>(new StubWorkflowStore());
		}
		else
		{
			services.AddKeyedSingleton<IWorkflowStore>(serviceKey, new StubWorkflowStore());
		}

		services.AddWorkflowClient(serviceKey);

		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Same(provider.GetRequiredKeyedService<WorkflowClient>(serviceKey), provider.GetRequiredKeyedService<IWorkflowApprovalClient>(serviceKey));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddWorkflowWorker_Keyed_OptionsAreNamedPerKey()
	{
		// Named options, not a shared singleton: two keyed workers configured differently must each see only
		// their own settings rather than the last AddWorkflowWorker call's options winning for both.
		ServiceCollection services = new();
		services.AddKeyedSingleton<IWorkflowStore>("tenant-a", new StubWorkflowStore());
		services.AddKeyedSingleton<IWorkflowStore>("tenant-b", new StubWorkflowStore());

		services.AddWorkflowWorker(serviceKey: "tenant-a", configureOptions: options => options.MaxConcurrentWorkflows = 5);
		services.AddWorkflowWorker(serviceKey: "tenant-b", configureOptions: options => options.MaxConcurrentWorkflows = 9);

		using ServiceProvider provider = services.BuildServiceProvider();
		WorkflowWorker workerA = provider.GetRequiredKeyedService<WorkflowWorker>("tenant-a");
		WorkflowWorker workerB = provider.GetRequiredKeyedService<WorkflowWorker>("tenant-b");

		Assert.Equal(5, workerA.MaxConcurrentWorkflows);
		Assert.Equal(9, workerB.MaxConcurrentWorkflows);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AddWorkflowWorker_InvalidOptions_FailsHostStartupRatherThanSurfacingLater()
	{
		using IHost host = new HostBuilder()
			.ConfigureServices(services =>
			{
				services.AddSingleton<IWorkflowStore>(new StubWorkflowStore());
				services.AddWorkflowWorker(configureOptions: options => options.MaxConcurrentWorkflows = 0);
			})
			.Build();

		await Assert.ThrowsAsync<OptionsValidationException>(
			() => host.StartAsync(TestContext.Current.CancellationToken)).ConfigureAwait(true);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AddWorkflowClient_NonKeyed_UsesTheRegisteredPayloadSerializer()
	{
		// WorkflowWorkerBuilder resolves a non-keyed IPayloadSerializer for the worker side; the client must agree,
		// or a host that swaps off JSON would write payloads the worker's own serializer can no longer read back.
		ServiceCollection services = new();
		StubWorkflowStore store = new();
		SpyPayloadSerializer spy = new();
		services.AddSingleton<IWorkflowStore>(store);
		services.AddSingleton<IPayloadSerializer>(spy);

		services.AddWorkflowClient();

		using ServiceProvider provider = services.BuildServiceProvider();
		WorkflowClient client = provider.GetRequiredService<WorkflowClient>();

		await client.StartWorkflowAsync("Payroll", null, new { amount = 10 }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.True(spy.SerializeCalled);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AddWorkflowClient_Keyed_UsesTheRegisteredPayloadSerializer()
	{
		// The serializer lookup is deliberately non-keyed even for a keyed client -- see AddWorkflowClient's remarks.
		ServiceCollection services = new();
		StubWorkflowStore store = new();
		SpyPayloadSerializer spy = new();
		services.AddKeyedSingleton<IWorkflowStore>("tenant-a", store);
		services.AddSingleton<IPayloadSerializer>(spy);

		services.AddWorkflowClient(serviceKey: "tenant-a");

		using ServiceProvider provider = services.BuildServiceProvider();
		WorkflowClient client = provider.GetRequiredKeyedService<WorkflowClient>("tenant-a");

		await client.StartWorkflowAsync("Payroll", null, new { amount = 10 }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.True(spy.SerializeCalled);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AddWorkflowClient_NoRegisteredSerializer_FallsBackToJson()
	{
		ServiceCollection services = new();
		StubWorkflowStore store = new();
		services.AddSingleton<IWorkflowStore>(store);

		services.AddWorkflowClient();

		using ServiceProvider provider = services.BuildServiceProvider();
		WorkflowClient client = provider.GetRequiredService<WorkflowClient>();

		await client.StartWorkflowAsync("Payroll", null, new { amount = 10 }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.NotNull(store.LastCreateRequest);
		JsonPayloadSerializer serializer = new();
		WorkflowMessage message = (WorkflowMessage)serializer.Deserialize(store.LastCreateRequest.StartMessagePayload, typeof(WorkflowMessage))!;
		ExecutionStartedRecord started = Assert.IsType<ExecutionStartedRecord>(message.Event);
		Assert.Equal("{\"amount\":10}", started.Input);
	}

	/// <summary>A minimal store sufficient to construct a <see cref="WorkflowWorker"/>; none of its members are invoked by these tests.</summary>
	private sealed class StubWorkflowStore : IWorkflowStore
	{
		public string HubName => "test-hub";

		public Task CheckpointWorkflowAsync(WorkflowStoreCheckpoint checkpoint, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task CompleteStepAsync(StepCompletion completion, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		/// <summary>The request most recently passed to <see cref="CreateWorkflowAsync"/>, for tests that need to observe what a client wrote.</summary>
		public CreateWorkflowRequest? LastCreateRequest { get; private set; }

		public Task CreateWorkflowAsync(CreateWorkflowRequest request, CancellationToken cancellationToken = default)
		{
			LastCreateRequest = request;
			return Task.CompletedTask;
		}

		public Task<WorkflowSnapshot?> GetWorkflowStateAsync(string instanceId, string? executionId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<IReadOnlyList<WorkflowSnapshot>> GetAllExecutionStatesAsync(string instanceId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<IReadOnlyList<WorkflowHistoryEnvelope>> GetHistoryEventsAsync(string instanceId, string executionId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<WorkflowQueryResult> QueryAsync(WorkflowQuery query, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<WorkflowCountResult> CountAsync(WorkflowQuery query, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<WorkflowPurgeResult> PurgeInstancesAsync(WorkflowPurgeFilter filter, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<WorkflowClaim?> TryClaimWorkflowAsync(WorkflowWorkItemKind kind, TimeSpan receiveTimeout, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<DateTime> RenewWorkflowLockAsync(string instanceId, string lockToken, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task AbandonWorkflowAsync(string instanceId, string lockToken, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task ReleaseWorkflowAsync(string instanceId, string lockToken, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<StepClaim?> TryClaimStepAsync(TimeSpan receiveTimeout, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<DateTime> RenewStepLockAsync(string messageId, string lockToken, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task AbandonStepAsync(string messageId, string lockToken, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task SendMessagesAsync(IReadOnlyList<WorkflowOutboundMessage> messages, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task CreateIfNotExistsAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task DeleteAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task StartAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task StopAsync(bool isForced, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}

	/// <summary>Wraps a real <see cref="JsonPayloadSerializer"/> while recording whether it was actually invoked.</summary>
	private sealed class SpyPayloadSerializer : IPayloadSerializer
	{
		private readonly JsonPayloadSerializer _inner = new();

		public bool SerializeCalled { get; private set; }

		public bool DeserializeCalled { get; private set; }

		public string? Serialize(object? value)
		{
			SerializeCalled = true;
			return _inner.Serialize(value);
		}

		public string? Serialize(object? value, bool formatted)
		{
			SerializeCalled = true;
			return _inner.Serialize(value, formatted);
		}

		public object? Deserialize(string? data, Type type)
		{
			DeserializeCalled = true;
			return _inner.Deserialize(data, type);
		}
	}
}
