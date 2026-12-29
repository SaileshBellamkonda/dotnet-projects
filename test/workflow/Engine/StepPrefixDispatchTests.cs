// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Proves how a worker resolves a step when prefixes are registered: the exact name and version first, then the longest
/// matching prefix, else unregistered exactly as before. A published step name that nothing resolves is abandoned, not
/// failed, so that another worker can run it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class StepPrefixDispatchTests
{
	private static readonly WorkflowInstanceId _instance = new() { InstanceId = "i-1", ExecutionId = "e-1" };

	[Fact]
	public async Task ExactRegistration_WinsOverAPrefix()
	{
		using RunningWorker running = await RunningWorker.StartAsync(builder => builder
			.AddStepPrefix("Tools/", static (_, _) => new AnswerStep("prefix"))
			.AddStep(static _ => new AnswerStep("exact"), "Tools/crm/get", "V1")).ConfigureAwait(true);

		Assert.Equal("exact", await running.ResultAsync("Tools/crm/get", "V1").ConfigureAwait(true));
		Assert.Equal("prefix", await running.ResultAsync("Tools/crm/get", "V2").ConfigureAwait(true));
		Assert.Equal("prefix", await running.ResultAsync("Tools/crm/list", "V1").ConfigureAwait(true));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task LongestPrefix_Wins_WhateverTheOrderOfRegistration(bool longestFirst)
	{
		using RunningWorker running = await RunningWorker.StartAsync(builder =>
		{
			string[] prefixes = longestFirst ? ["Tools/crm/", "Tools/"] : ["Tools/", "Tools/crm/"];
			foreach (string prefix in prefixes)
			{
				builder.AddStepPrefix(prefix, (_, _) => new AnswerStep(prefix));
			}
		}).ConfigureAwait(true);

		Assert.Equal("Tools/crm/", await running.ResultAsync("Tools/crm/get", "V1").ConfigureAwait(true));
		Assert.Equal("Tools/", await running.ResultAsync("Tools/erp/get", "V1").ConfigureAwait(true));
	}

	[Fact]
	public async Task PrefixedStep_ReadsTheScheduledNameAndVersion()
	{
		using RunningWorker running = await RunningWorker.StartAsync(builder => builder
			.AddStepPrefix("Tools/", static (_, _) => new EchoNameStep())).ConfigureAwait(true);

		Assert.Equal("Tools/crm/get|V7", await running.ResultAsync("Tools/crm/get", "V7").ConfigureAwait(true));
	}

	[Theory]
	[InlineData("Other/get")]
	[InlineData("tools/crm/get")]
	[InlineData("Tools")]
	public async Task NameOutsideEveryPrefix_IsUnregisteredAsBefore(string name)
	{
		using RunningWorker running = await RunningWorker.StartAsync(builder => builder
			.AddStepPrefix("Tools/", static (_, _) => new AnswerStep("prefix"))).ConfigureAwait(true);

		StepFailedRecord failed = Assert.IsType<StepFailedRecord>(await running.DispatchAsync(name, "V1").ConfigureAwait(true));

		Assert.Equal($"Step '{name}' (version 'V1') is not registered with dispatcher 'steps'.", failed.Reason);
		Assert.Equal("System.Collections.Generic.KeyNotFoundException", failed.FailureDetails?.ErrorType);
		Assert.Equal($"No StepDefinition named '{name}' (version 'V1') is registered.", failed.FailureDetails?.ErrorMessage);
	}

	[Fact]
	public async Task BlankName_IsUnregisteredAsBefore()
	{
		using RunningWorker running = await RunningWorker.StartAsync(builder => builder
			.AddStepPrefix("Tools/", static (_, _) => new AnswerStep("prefix"))).ConfigureAwait(true);

		StepFailedRecord failed = Assert.IsType<StepFailedRecord>(await running.DispatchAsync(string.Empty, "V1").ConfigureAwait(true));

		Assert.Equal("System.ArgumentException", failed.FailureDetails?.ErrorType);
	}

	// A keyed name on this unkeyed worker is as unresolved as a bare one.
	[Theory]
	[InlineData("RestPublished/crm/get")]
	[InlineData("orders/RestPublished/crm/get")]
	public async Task UnresolvedPublishedName_IsAbandoned_AndRecordsNothing(string name)
	{
		using RunningWorker running = await RunningWorker.StartAsync(builder => builder
			.AddStepPrefix("Tools/", static (_, _) => new AnswerStep("prefix"))).ConfigureAwait(true);

		WorkAbortedException aborted = await Assert.ThrowsAsync<WorkAbortedException>(() => running.DispatchAsync(name, "V1")).ConfigureAwait(true);

		Assert.Equal($"Step '{name}' (version 'V1') is not registered with dispatcher 'steps'.", aborted.Message);
	}

	[Fact]
	public async Task UnresolvedPublishedName_IsAbandoned_EvenWhenAMiddlewareSwallowsTheAbort()
	{
		using RunningWorker running = await RunningWorker.StartAsync(builder => builder
			.AddStepDispatcherMiddleware(static async (_, next) =>
			{
				try
				{
					await next().ConfigureAwait(false);
				}
				catch (WorkAbortedException)
				{
					// What a middleware that catches everything would do.
				}
			})).ConfigureAwait(true);

		await Assert.ThrowsAsync<WorkAbortedException>(() => running.DispatchAsync("RestPublished/crm/get", "V1")).ConfigureAwait(true);
	}

	private sealed class AnswerStep(string answer) : StepDefinition
	{
		public override Task<string?> Run(StepRunContext context, string? input) => Task.FromResult<string?>(answer);
	}

	private sealed class EchoNameStep : StepDefinition
	{
		public override Task<string?> Run(StepRunContext context, string? input)
			=> Task.FromResult<string?>($"{context.StepName}|{context.StepVersion}");
	}

	/// <summary>A started worker built by the builder, whose step dispatcher is called directly.</summary>
	private sealed class RunningWorker(ServiceProvider provider, WorkflowWorker worker) : IDisposable
	{
		public static async Task<RunningWorker> StartAsync(Action<IWorkflowWorkerBuilder> configure)
		{
			ServiceCollection services = new();
			services.AddSingleton<IWorkflowStore>(new ScriptedWorkflowStore());
			services.AddWorkflowWorker(configure);
			ServiceProvider provider = services.BuildServiceProvider();

			WorkflowWorker worker = provider.GetRequiredService<WorkflowWorker>();
			await worker.StartAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
			return new RunningWorker(provider, worker);
		}

		public Task<WorkflowEvent> DispatchAsync(string name, string version)
			=> worker.CurrentStepDispatcher!.DispatchAsync(
				new StepWorkItem
				{
					Id = "wi-1",
					LockedUntilUtc = DateTime.MaxValue,
					Message = new WorkflowMessage
					{
						Instance = _instance,
						Event = new StepScheduledRecord { EventId = 7, Name = name, Version = version },
					},
				},
				TestContext.Current.CancellationToken);

		public async Task<string?> ResultAsync(string name, string version)
			=> Assert.IsType<StepCompletedRecord>(await DispatchAsync(name, version).ConfigureAwait(false)).Result;

		public void Dispose()
		{
			worker.Dispose();
			provider.Dispose();
		}
	}
}
