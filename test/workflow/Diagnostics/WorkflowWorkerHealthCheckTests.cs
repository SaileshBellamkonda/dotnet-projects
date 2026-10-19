// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Diagnostics;

/// <summary>
/// Proves <see cref="WorkflowWorkerHealthCheck"/> tracks <see cref="WorkflowWorker.IsRunning"/> across a full
/// start/stop cycle, not just its value at construction time.
/// </summary>
public sealed class WorkflowWorkerHealthCheckTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckHealthAsync_BeforeStart_IsUnhealthy()
	{
		using WorkflowWorker worker = NewWorker();
		WorkflowWorkerHealthCheck check = new(worker);

		HealthCheckResult result = await check.CheckHealthAsync(NewContext(), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HealthStatus.Unhealthy, result.Status);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckHealthAsync_AfterStart_IsHealthy()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		using WorkflowWorker worker = NewWorker();
		WorkflowWorkerHealthCheck check = new(worker);

		await worker.StartAsync(ct).ConfigureAwait(true);
		try
		{
			HealthCheckResult result = await check.CheckHealthAsync(NewContext(), ct).ConfigureAwait(true);

			Assert.Equal(HealthStatus.Healthy, result.Status);
		}
		finally
		{
			await worker.StopAsync(forced: true, ct).ConfigureAwait(true);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckHealthAsync_AfterStop_IsUnhealthyAgain()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		using WorkflowWorker worker = NewWorker();
		WorkflowWorkerHealthCheck check = new(worker);

		await worker.StartAsync(ct).ConfigureAwait(true);
		await worker.StopAsync(forced: true, ct).ConfigureAwait(true);

		HealthCheckResult result = await check.CheckHealthAsync(NewContext(), ct).ConfigureAwait(true);

		Assert.Equal(HealthStatus.Unhealthy, result.Status);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckHealthAsync_NullContext_Throws()
	{
		using WorkflowWorker worker = NewWorker();
		WorkflowWorkerHealthCheck check = new(worker);

		await Assert.ThrowsAsync<ArgumentNullException>(() => check.CheckHealthAsync(null!, TestContext.Current.CancellationToken)).ConfigureAwait(true);
	}

	private static HealthCheckContext NewContext() => new()
	{
		Registration = new HealthCheckRegistration("workflow-worker", new NoOpHealthCheck(), failureStatus: null, tags: null),
	};

	private static WorkflowWorker NewWorker() => new(IdleWorkflowDispatcher, IdleStepDispatcher);

	private static WorkflowDispatcher IdleWorkflowDispatcher(RegisteredInstanceCatalog<WorkflowDefinition> catalog)
		=> new("workflows", (_, _) => Task.FromResult<WorkflowWorkItem?>(null), _ => Task.CompletedTask, catalog);

	private static StepDispatcher IdleStepDispatcher(RegisteredInstanceCatalog<StepDefinition> catalog)
		=> new("steps", (_, _) => Task.FromResult<StepWorkItem?>(null), (_, _) => Task.CompletedTask, catalog);

	/// <summary>A placeholder <see cref="IHealthCheck"/> — <see cref="HealthCheckRegistration"/> requires an instance, but it is never invoked in these tests.</summary>
	private sealed class NoOpHealthCheck : IHealthCheck
	{
		public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}
}
