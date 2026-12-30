// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

using GoldBull.Workflow.Store;

namespace GoldBull.Workflow.Steps.Rest.Published;

// What the opt-in registers, what the worker registry lists, and when a worker does not start.
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PublishedWorkerTests
{
	// Longer than any other delay of the worker, so that only the registry heartbeat waits this long and the test fires it.
	private static readonly TimeSpan _heartbeat = TimeSpan.FromMinutes(37);

	[Theory]
	[InlineData(null, "")]
	[InlineData("orders", "orders/")]
	public async Task TheCatalogue_ListsTheActiveVersions_AndFollowsChangesAtTheNextHeartbeat(string? serviceKey, string prefix)
	{
		using PublishedHost host = new();
		await host.PublishAsync(PublishedHost.Document(operations: ["get", "list"])).ConfigureAwait(true);
		await host.PublishAsync(PublishedHost.Document("broken", path: "https://elsewhere.invalid/x"), "broken").ConfigureAwait(true);
		(IPublishingTestStore store, FaultingStore control) = FaultingStore.Around(host.Store());
		HeartbeatClock clock = new(_heartbeat);
		ServiceProvider provider = await host.StartAsync(host.Connection("crm"), services =>
		{
			services.AddSingleton<TimeProvider>(clock);
			if (serviceKey is null)
			{
				services.AddSingleton<IWorkflowStore>(store);
			}
			else
			{
				services.AddKeyedSingleton<IWorkflowStore>(serviceKey, store);
			}

			services.AddWorkflowWorker(builder => builder.AddRestPublishedConnectors(serviceKey), serviceKey, options => options.HeartbeatInterval = _heartbeat);
		}).ConfigureAwait(true);

		WorkflowWorkerInfo first = await UntilAsync(host, clock, worker => worker.Steps.Count == 2).ConfigureAwait(true);
		await host.PublishAsync(PublishedHost.Document("new"), "new").ConfigureAwait(true);
		await host.SetStatusAsync(WorkflowConnectorStatus.Retired).ConfigureAwait(true);
		WorkflowWorkerInfo second = await UntilAsync(host, clock, worker => worker.Steps is [{ Name: var name }] && name.Contains("/new/", StringComparison.Ordinal))
			.ConfigureAwait(true);
		await host.SetStatusAsync(WorkflowConnectorStatus.Blocked, "new").ConfigureAwait(true);
		await UntilAsync(host, clock, worker => worker.Steps.Count == 0).ConfigureAwait(true);

		Assert.Equal([prefix + "RestPublished/crm/get", prefix + "RestPublished/crm/list"], first.Steps.Select(step => step.Name).Order(StringComparer.Ordinal));
		WorkflowStepDescriptor get = first.Steps.Single(step => step.Name == prefix + "RestPublished/crm/get");
		Assert.Equal(("V1", "Get items", true), (get.Version, get.Label, get.ConnectionsMarked));
		Assert.Contains("\"x-connection\":\"http\"", get.InputSchema, StringComparison.Ordinal);
		Assert.Single(second.Steps);

		// One read for each of the three documents, however many heartbeats listed them.
		Assert.Equal(3, control.Reads.Count);
		Assert.Contains(first.Definitions, workflow => workflow.Name == prefix + WorkflowPublishedSteps.TEST_WORKFLOW_NAME && workflow.Version == "V1");
		Assert.Contains(host.Log, line => line.Contains("'broken'", StringComparison.Ordinal));
		Assert.DoesNotContain(host.Log, line => line.Contains("elsewhere.invalid", StringComparison.Ordinal));
	}

	// The names with the key count against the registry's limit of 255 characters, so this operation can be listed unkeyed only.
	[Fact]
	public async Task AnOperationWhoseKeyedNameIsTooLong_IsLeftOutOfTheCatalogue()
	{
		using PublishedHost host = new();
		string operation = new('o', 128);
		string key = new('k', 120);
		await host.PublishAsync(PublishedHost.Document(operations: ["get", operation])).ConfigureAwait(true);
		HeartbeatClock clock = new(_heartbeat);
		await host.StartAsync(host.Connection("crm"), services =>
		{
			services.AddSingleton<TimeProvider>(clock);
			services.AddKeyedSingleton(key, host.Store());
			services.AddWorkflowWorker(builder => builder.AddRestPublishedConnectors(key), key, options => options.HeartbeatInterval = _heartbeat);
		}).ConfigureAwait(true);

		WorkflowWorkerInfo worker = await UntilAsync(host, clock, info => info.Steps.Count > 0).ConfigureAwait(true);

		Assert.Equal([key + "/RestPublished/crm/get"], worker.Steps.Select(step => step.Name));
	}

	[Theory]
	[InlineData(null)]
	[InlineData("orders")]
	public async Task TheTestWorkflow_RunsTheOperationOfItsOwnKey(string? serviceKey)
	{
		using PublishedHost host = new();
		await host.PublishAsync(PublishedHost.Document()).ConfigureAwait(true);
		string prefix = serviceKey is null ? string.Empty : serviceKey + "/";
		ServiceProvider provider = await host.StartAsync(host.Connection("crm", prefix + PublishedHost.STEP), services =>
		{
			if (serviceKey is null)
			{
				services.AddSingleton(host.Store());
			}
			else
			{
				services.AddKeyedSingleton(serviceKey, host.Store());
			}

			services.AddWorkflowWorker(builder => builder.AddRestPublishedConnectors(serviceKey), serviceKey, PublishedHost.Fast);
			services.AddWorkflowClient(serviceKey);
		}).ConfigureAwait(true);
		WorkflowClient client = serviceKey is null ? provider.GetRequiredService<WorkflowClient>() : provider.GetRequiredKeyedService<WorkflowClient>(serviceKey);

		WorkflowInstanceId started = await client.StartWorkflowAsync(
			prefix + WorkflowPublishedSteps.TEST_WORKFLOW_NAME,
			WorkflowPublishedSteps.TEST_WORKFLOW_VERSION,
			JsonElement.Parse("""{"connector":"crm","version":1,"operation":"get","connection":"crm","arguments":{}}"""),
			host.Token).ConfigureAwait(true);
		(WorkflowSnapshot state, _) = await host.FinishedAsync(client, host.Store(), started).ConfigureAwait(true);

		Assert.Equal(WorkflowStatus.Completed, state.Status);
		Assert.Contains("200", state.Output, StringComparison.Ordinal);
		Assert.Single(host.Server.Requests);
	}

	// A part of the input that holds a slash would make another step name than the three it stands for.
	[Theory]
	[InlineData("""{"connector":"crm/get","version":1,"operation":"x","connection":"crm"}""")]
	[InlineData("""{"connector":"crm","version":1,"operation":"get/x","connection":"crm"}""")]
	[InlineData("""{"connector":"crm","version":0,"operation":"get","connection":"crm"}""")]
	[InlineData("""{"connector":"crm","version":1,"operation":"get"}""")]
	[InlineData("""[1]""")]
	public async Task TheTestWorkflow_RefusesAnInputThatNamesNoOperation(string input)
	{
		using PublishedHost host = new();
		await host.PublishAsync(PublishedHost.Document()).ConfigureAwait(true);
		ServiceProvider provider = await host.StartWorkerAsync(host.Connection("crm", "*")).ConfigureAwait(true);
		WorkflowClient client = provider.GetRequiredService<WorkflowClient>();

		WorkflowInstanceId started = await client.StartWorkflowAsync(
			WorkflowPublishedSteps.TEST_WORKFLOW_NAME, "V1", JsonElement.Parse(input), host.Token).ConfigureAwait(true);
		(WorkflowSnapshot state, _) = await host.FinishedAsync(client, host.Store(), started).ConfigureAwait(true);

		Assert.Equal(WorkflowStatus.Failed, state.Status);
		Assert.Empty(host.Server.Requests);
	}

	// Two hubs publish one name with different documents, and each worker runs its own.
	[Fact]
	public async Task KeyedWorkersOfTwoHubs_EachRunTheirOwnDocument()
	{
		using PublishedHost host = new();
		await host.PublishAsync(PublishedHost.Document(path: "v1/orders"), hub: "orders").ConfigureAwait(true);
		await host.PublishAsync(PublishedHost.Document(path: "v1/billing"), hub: "billing").ConfigureAwait(true);
		ServiceProvider provider = await host.StartAsync(host.Connection("crm", "*"), services =>
		{
			foreach (string key in (string[])["orders", "billing"])
			{
				services.AddKeyedSingleton(key, host.Store(key));
				services.AddWorkflowWorker(
					builder => builder.AddRestPublishedConnectors(key).AddAnnotatedWorkflowsFrom(typeof(CallPublished)), key, PublishedHost.Fast);
				services.AddWorkflowClient(key);
			}
		}).ConfigureAwait(true);

		await host.CallAsync(provider, "orders/" + PublishedHost.STEP, serviceKey: "orders").ConfigureAwait(true);
		await host.CallAsync(provider, "billing/" + PublishedHost.STEP, serviceKey: "billing").ConfigureAwait(true);

		Assert.Collection(host.Server.Requests,
			request => Assert.Contains("v1/orders", request.ToString(), StringComparison.Ordinal),
			request => Assert.Contains("v1/billing", request.ToString(), StringComparison.Ordinal));
	}

	// A worker without the opt-in abandons the step, and the one beside it on the same store runs it.
	[Fact]
	public async Task AWorkerWithoutTheOptIn_LeavesTheStepToOneThatHasIt()
	{
		using PublishedHost host = new();
		await host.PublishAsync(PublishedHost.Document()).ConfigureAwait(true);
		ServiceProvider without = await host.StartAsync(host.Connection("crm", PublishedHost.STEP), services =>
		{
			services.AddSingleton(host.Store());
			services.AddWorkflowWorker(builder => builder.AddAnnotatedWorkflowsFrom(typeof(CallPublished)), configureOptions: PublishedHost.Fast);
			services.AddWorkflowClient();
		}).ConfigureAwait(true);
		WorkflowClient client = without.GetRequiredService<WorkflowClient>();
		WorkflowInstanceId started = await client.StartWorkflowAsync(
			"Rest/CallPublished", "V1", new CallPublished.Input { Step = PublishedHost.STEP, Version = "V1", Connection = "crm" }, host.Token).ConfigureAwait(true);

		// Only now, so that the other worker has had the step to itself.
		while (!host.Log.Any(line => line.Contains("Abandon", StringComparison.OrdinalIgnoreCase)))
		{
			await Task.Delay(20, host.Token).ConfigureAwait(true);
		}

		await host.StartWorkerAsync(host.Connection("crm", PublishedHost.STEP)).ConfigureAwait(true);
		(WorkflowSnapshot state, _) = await host.FinishedAsync(client, host.Store(), started).ConfigureAwait(true);

		Assert.Equal(WorkflowStatus.Completed, state.Status);
		Assert.Single(host.Server.Requests);
	}

	// The key of the opt-in picks the store and names the steps, so it has to be the worker's own.
	[Theory]
	[InlineData(null, "orders")]
	[InlineData("orders", null)]
	[InlineData("orders", "billing")]
	public void AnOptInKeyThatIsNotTheWorkers_StopsTheStart(string? workerKey, string? optInKey)
	{
		ServiceCollection services = new();

		InvalidOperationException refused = Assert.Throws<InvalidOperationException>(
			() => services.AddWorkflowWorker(builder => builder.AddRestPublishedConnectors(optInKey), workerKey));

		Assert.Contains("service key", refused.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task AStoreWithoutTheReadFacet_StopsTheStart()
	{
		using PublishedHost host = new();

		InvalidOperationException refused = await Assert.ThrowsAsync<InvalidOperationException>(
			() => host.StartAsync(host.Connection("crm"), services =>
			{
				services.AddSingleton(FaultingStore.WithoutFacets(host.Store()));
				services.AddWorkflowWorker(builder => builder.AddRestPublishedConnectors());
			})).ConfigureAwait(true);

		Assert.Contains(nameof(IWorkflowConnectorStore), refused.Message, StringComparison.Ordinal);
	}

	private static async Task<WorkflowWorkerInfo> UntilAsync(PublishedHost host, HeartbeatClock clock, Func<WorkflowWorkerInfo, bool> listed)
	{
		IWorkflowWorkerRegistry registry = (IWorkflowWorkerRegistry)host.Store();
		while (true)
		{
			if ((await registry.ListWorkersAsync(host.Token).ConfigureAwait(false))!.SingleOrDefault(listed) is { } worker)
			{
				return worker;
			}

			clock.Fire();
			await Task.Delay(20, host.Token).ConfigureAwait(false);
		}
	}

	// Real time for everything but the heartbeat, which waits until the test fires it.
	private sealed class HeartbeatClock(TimeSpan heartbeat) : TimeProvider
	{
		private readonly ConcurrentQueue<Action> _waiting = new();

		public void Fire()
		{
			// Only what waits now: a timer that fires can ask for the next heartbeat on this thread.
			for (int count = _waiting.Count; count > 0 && _waiting.TryDequeue(out Action? fire); count--)
			{
				fire();
			}
		}

		public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
		{
			if (dueTime != heartbeat)
			{
				return base.CreateTimer(callback, state, dueTime, period);
			}

			_waiting.Enqueue(() => callback(state));
			return base.CreateTimer(static _ => { }, null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
		}
	}
}
