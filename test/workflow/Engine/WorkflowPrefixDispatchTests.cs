// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Testing;

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Proves how a worker runs a workflow when prefixes are registered: the exact name and version first, then the longest
/// matching prefix, else unregistered as before. The run reads its whole name and version, and keeps being answered
/// through a rerun, a rewind, a sub-workflow start, a new execution of itself and a second start.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowPrefixDispatchTests
{
	private const string PREFIX = "Definition/";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public async Task ExactRegistration_WinsOverAPrefix()
	{
		WorkflowTestEnvironment environment = await StartAsync(static builder => builder
			.AddWorkflowPrefix(PREFIX, static (_, _) => new DescribingWorkflow("prefix"))
			.AddWorkflow(static _ => new DescribingWorkflow("exact"), "Definition/orders", "V1")).ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			Assert.Equal("exact|Definition/orders|V1", await RunAsync(environment, "Definition/orders", "V1").ConfigureAwait(true));
			Assert.Equal("prefix|Definition/orders|V2", await RunAsync(environment, "Definition/orders", "V2").ConfigureAwait(true));
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task LongestPrefix_Wins_WhateverTheOrderOfRegistration(bool longestFirst)
	{
		WorkflowTestEnvironment environment = await StartAsync(builder =>
		{
			string[] prefixes = longestFirst ? ["Definition/billing/", PREFIX] : [PREFIX, "Definition/billing/"];
			foreach (string prefix in prefixes)
			{
				builder.AddWorkflowPrefix(prefix, (_, _) => new DescribingWorkflow(prefix));
			}
		}).ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			Assert.Equal("Definition/billing/|Definition/billing/run|V1", await RunAsync(environment, "Definition/billing/run", "V1").ConfigureAwait(true));
			Assert.Equal("Definition/|Definition/orders|V1", await RunAsync(environment, "Definition/orders", "V1").ConfigureAwait(true));
		}
	}

	[Fact]
	public async Task UnkeyedWorker_GivesThePrefixFactoryNoServiceKey()
	{
		ConcurrentQueue<string?> keys = new();
		WorkflowTestEnvironment environment = await StartAsync(builder => builder.AddWorkflowPrefix(PREFIX, (_, key) =>
		{
			keys.Enqueue(key);
			return new DescribingWorkflow("prefix");
		})).ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			await RunAsync(environment, "Definition/orders", "V1").ConfigureAwait(true);

			Assert.NotEmpty(keys);
			Assert.All(keys, Assert.Null);
		}
	}

	// An unregistered run is left for another worker, and the environment names what is missing.
	[Theory]
	[InlineData("Other/orders")]
	[InlineData("definition/orders")]
	[InlineData("Definition")]
	public async Task NameOutsideEveryPrefix_IsUnregisteredAsBefore(string name)
	{
		WorkflowTestEnvironment environment = await WorkflowTestEnvironment.StartAsync(
			static builder => builder.AddWorkflowPrefix(PREFIX, static (_, _) => new DescribingWorkflow("prefix")),
			new WorkflowTestEnvironmentOptions { RealTimeout = TimeSpan.FromSeconds(1) },
			Ct).ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			WorkflowTestException failure = await Assert.ThrowsAsync<WorkflowTestException>(
				() => environment.RunAsync<string>(name, "V1", "go", Ct)).ConfigureAwait(true);

			Assert.Contains($"No workflow '{name}' (version 'V1') is registered", failure.Message, StringComparison.Ordinal);
		}
	}

	// The factory of a prefix answers a sub-workflow start as it answers a client's.
	[Fact]
	public async Task SubWorkflowUnderAPrefix_RunsThePrefixWorkflow()
	{
		WorkflowTestEnvironment environment = await StartAsync(static builder => builder
			.AddWorkflowPrefix(PREFIX, static (_, _) => new DescribingWorkflow("prefix"))
			.AddWorkflow(static _ => new CallingWorkflow("Definition/child", "V2"), "Parent", "V1")).ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			Assert.Equal("prefix|Definition/child|V2", await RunAsync(environment, "Parent", "V1").ConfigureAwait(true));
		}
	}

	[Fact]
	public async Task ContinueAsNewWithAnotherVersion_ReadsTheNewVersion()
	{
		WorkflowTestEnvironment environment = await StartAsync(static builder => builder
			.AddWorkflowPrefix(PREFIX, static (_, _) => new DescribingWorkflow("prefix"))).ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			string? result = await environment.RunAsync<string>("Definition/orders", "V1", DescribingWorkflow.AGAIN, Ct).ConfigureAwait(true);

			Assert.Equal("prefix|Definition/orders|V2", result);
		}
	}

	// A restart is a new instance of the recorded name and version.
	[Fact]
	public async Task StartedAgainFromTheRecordedNameAndVersion_RunsThePrefixWorkflow()
	{
		WorkflowTestEnvironment environment = await StartAsync(static builder => builder
			.AddWorkflowPrefix(PREFIX, static (_, _) => new DescribingWorkflow("prefix"))).ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			WorkflowSnapshot first = await CompleteAsync(environment, "Definition/orders", "V3").ConfigureAwait(true);

			Assert.Equal("prefix|Definition/orders|V3", await RunAsync(environment, first.Name, first.Version).ConfigureAwait(true));
		}
	}

	[Fact]
	public async Task Rerun_OfAPrefixRun_RunsThePrefixWorkflowAgain()
	{
		CountingStep step = new(failures: 0);
		WorkflowTestEnvironment environment = await StartAsync(builder => builder
			.AddStep(_ => step, "Count", "V1")
			.AddWorkflowPrefix(PREFIX, static (_, _) => new CountingWorkflow())).ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			WorkflowSnapshot first = await CompleteAsync(environment, "Definition/orders", "V1").ConfigureAwait(true);
			IWorkflowStore store = (IWorkflowStore)environment.Services.GetService(typeof(IWorkflowStore))!;
			IReadOnlyList<WorkflowHistoryEnvelope> records = await store.GetHistoryEventsAsync(first.Instance.InstanceId, first.Instance.ExecutionId!, Ct).ConfigureAwait(true);
			long scheduled = records.Last(static record => record.Payload.Contains("\"StepScheduled\"", StringComparison.Ordinal)).SequenceNumber;

			await environment.Client.RerunFromAsync(first.Instance.InstanceId, first.Instance.ExecutionId!, scheduled, "again", Ct).ConfigureAwait(true);
			await environment.RunToIdleAsync(Ct).ConfigureAwait(true);
			WorkflowSnapshot second = await environment.WaitForCompletionAsync(first.Instance.InstanceId, Ct).ConfigureAwait(true);

			Assert.NotEqual(first.Instance.ExecutionId, second.Instance.ExecutionId);
			Assert.Equal(WorkflowStatus.Completed, second.Status);
			Assert.Equal("\"Definition/orders|V1\"", second.Output);
			Assert.Equal(2, step.Calls);
		}
	}

	[Fact]
	public async Task Rewind_OfAFailedPrefixRun_CompletesIt()
	{
		CountingStep step = new(failures: 1);
		WorkflowTestEnvironment environment = await StartAsync(builder => builder
			.AddStep(_ => step, "Count", "V1")
			.AddWorkflowPrefix(PREFIX, static (_, _) => new CountingWorkflow())).ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			WorkflowSnapshot failed = await CompleteAsync(environment, "Definition/orders", "V1").ConfigureAwait(true);
			Assert.Equal(WorkflowStatus.Failed, failed.Status);

			await environment.Client.RewindAsync(failed.Instance.InstanceId, "try again", Ct).ConfigureAwait(true);
			await environment.RunToIdleAsync(Ct).ConfigureAwait(true);
			WorkflowSnapshot rewound = await environment.WaitForCompletionAsync(failed.Instance.InstanceId, Ct).ConfigureAwait(true);

			Assert.Equal(WorkflowStatus.Completed, rewound.Status);
			Assert.Equal("\"Definition/orders|V1\"", rewound.Output);
		}
	}

	// A worker that has another prefix only cannot resolve the run, so it fails it once it was delivered too often.
	[Fact]
	public async Task WorkerWithoutThePrefix_FailsTheRunAtItsMaximumOfDeliveries()
	{
		ExecutionCompletedRecord completion = await PoisonedAsync().ConfigureAwait(true);

		Assert.Equal(WorkflowStatus.Failed, completion.Status);
		Assert.Equal(typeof(PoisonedWorkItemException).FullName, completion.FailureDetails?.ErrorType);
		Assert.Equal("No WorkflowDefinition named 'Definition/orders' (version 'V1') is registered.", completion.FailureDetails?.InnerFailure?.ErrorMessage);
	}

	private static async Task<ExecutionCompletedRecord> PoisonedAsync()
	{
		RegisteredInstanceCatalog<WorkflowDefinition> catalog = new();
		catalog.AddPrefix(new InstanceFactory<WorkflowDefinition>("Other/", version: null, static _ => new DescribingWorkflow("prefix")));
		WorkflowInstanceId instance = new() { InstanceId = "i-1", ExecutionId = "e-1" };
		WorkflowWorkItem? workItem = new()
		{
			InstanceId = instance.InstanceId,
			DequeueCount = 10,
			ReplayState = new WorkflowReplayState(),
			NewMessages =
			[
				new WorkflowMessage { Event = new ExecutionStartedRecord { EventId = -1, Name = "Definition/orders", Version = "V1", Instance = instance }, Instance = instance },
			],
		};
		TaskCompletionSource<WorkflowCheckpointRequest> checkpointed = new();
		using WorkflowDispatcher dispatcher = new(
			"dispatcher",
			(_, _) => Task.FromResult<WorkflowWorkItem?>(Interlocked.Exchange(ref workItem, null)),
			request =>
			{
				checkpointed.TrySetResult(request);
				return Task.CompletedTask;
			},
			catalog)
		{
			MaxDeliveryAttempts = 10,
		};

		await dispatcher.StartAsync(Ct).ConfigureAwait(true);
		WorkflowCheckpointRequest request = await checkpointed.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct).ConfigureAwait(true);
		await dispatcher.StopAsync(forced: true, Ct).ConfigureAwait(true);

		return Assert.IsType<ExecutionCompletedRecord>(Assert.Single(request.ReplayState.NewEvents, static added => added is ExecutionCompletedRecord));
	}

	private static Task<WorkflowTestEnvironment> StartAsync(Action<IWorkflowWorkerBuilder> register)
		=> WorkflowTestEnvironment.StartAsync(register, cancellationToken: Ct);

	private static Task<string?> RunAsync(WorkflowTestEnvironment environment, string name, string? version)
		=> environment.RunAsync<string>(name, version, "go", Ct);

	private static async Task<WorkflowSnapshot> CompleteAsync(WorkflowTestEnvironment environment, string name, string version)
	{
		WorkflowInstanceId instance = await environment.Client.StartWorkflowAsync(name, version, "go", Ct).ConfigureAwait(true);
		return await environment.WaitForCompletionAsync(instance.InstanceId, Ct).ConfigureAwait(true);
	}

	/// <summary>A workflow that takes a string and returns one, both as the serializer of the run writes them.</summary>
	private abstract class TextWorkflow : WorkflowDefinition
	{
		public sealed override async Task<string?> Execute(WorkflowRunContext context, string? input)
		{
			string text = (string?)context.PayloadSerializer.Deserialize(input, typeof(string)) ?? string.Empty;
			return context.PayloadSerializer.Serialize(await RunAsync(context, text).ConfigureAwait(true));
		}

		protected abstract Task<string> RunAsync(WorkflowRunContext context, string input);
	}

	private sealed class DescribingWorkflow(string tag) : TextWorkflow
	{
		internal const string AGAIN = "again";

		protected override Task<string> RunAsync(WorkflowRunContext context, string input)
		{
			if (input == AGAIN)
			{
				context.ContinueAsNew("go", newVersion: "V2");
			}

			return Task.FromResult($"{tag}|{context.Name}|{context.Version}");
		}
	}

	private sealed class CallingWorkflow(string name, string version) : TextWorkflow
	{
		protected override async Task<string> RunAsync(WorkflowRunContext context, string input)
			=> await context.CreateSubWorkflow<string>(name, version, instanceId: null, input).ConfigureAwait(true);
	}

	private sealed class CountingWorkflow : TextWorkflow
	{
		protected override async Task<string> RunAsync(WorkflowRunContext context, string input)
		{
			await context.ScheduleStep<string>("Count", "V1").ConfigureAwait(true);
			return $"{context.Name}|{context.Version}";
		}
	}

	private sealed class CountingStep(int failures) : StepDefinition
	{
		private int _calls;

		public int Calls => Volatile.Read(ref _calls);

		public override Task<string?> Run(StepRunContext context, string? input)
			=> Interlocked.Increment(ref _calls) <= failures
				? Task.FromException<string?>(new InvalidOperationException("Not yet."))
				: Task.FromResult<string?>("\"counted\"");
	}
}
