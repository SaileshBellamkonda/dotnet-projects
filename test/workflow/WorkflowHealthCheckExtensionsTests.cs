// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow;

/// <summary>
/// Proves <see cref="WorkflowHealthCheckExtensions.AddWorkflowWorkerHealthCheck"/> resolves the correct
/// <see cref="WorkflowWorker"/> — keyed when a <c>serviceKey</c> is supplied, non-keyed otherwise — mirroring
/// <see cref="WorkflowServiceCollectionExtensionsTests"/>'s own coverage of <see cref="WorkflowServiceCollectionExtensions.AddWorkflowWorker"/>.
/// </summary>
public sealed class WorkflowHealthCheckExtensionsTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddWorkflowWorkerHealthCheck_NullBuilder_Throws()
		=> Assert.Throws<ArgumentNullException>(() => WorkflowHealthCheckExtensions.AddWorkflowWorkerHealthCheck(null!, "workflow-worker"));

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddWorkflowWorkerHealthCheck_NullName_Throws()
	{
		ServiceCollection services = new();
		IHealthChecksBuilder builder = services.AddHealthChecks();

		Assert.Throws<ArgumentNullException>(() => builder.AddWorkflowWorkerHealthCheck(null!));
	}

	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddWorkflowWorkerHealthCheck_WhitespaceName_Throws(string name)
	{
		ServiceCollection services = new();
		IHealthChecksBuilder builder = services.AddHealthChecks();

		Assert.Throws<ArgumentException>(() => builder.AddWorkflowWorkerHealthCheck(name));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AddWorkflowWorkerHealthCheck_NonKeyed_ResolvesAgainstTheNonKeyedWorker()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ServiceCollection services = new();
		services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
		using WorkflowWorker worker = NewWorker();
		services.AddSingleton(worker);
		services.AddHealthChecks().AddWorkflowWorkerHealthCheck("workflow-worker");

		using ServiceProvider provider = services.BuildServiceProvider();
		HealthReport report = await provider.GetRequiredService<HealthCheckService>().CheckHealthAsync(ct).ConfigureAwait(true);

		Assert.Equal(HealthStatus.Unhealthy, report.Entries["workflow-worker"].Status);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AddWorkflowWorkerHealthCheck_NonKeyed_DoesNotFallBackToAKeyedWorker()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ServiceCollection services = new();
		services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
		using WorkflowWorker worker = NewWorker();
		services.AddKeyedSingleton("tenant-a", worker);
		services.AddHealthChecks().AddWorkflowWorkerHealthCheck("workflow-worker");

		using ServiceProvider provider = services.BuildServiceProvider();

		await Assert.ThrowsAsync<InvalidOperationException>(
			() => provider.GetRequiredService<HealthCheckService>().CheckHealthAsync(ct)).ConfigureAwait(true);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AddWorkflowWorkerHealthCheck_Keyed_ResolvesAgainstTheMatchingKey()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ServiceCollection services = new();
		services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
		using WorkflowWorker workerA = NewWorker();
		using WorkflowWorker workerB = NewWorker();
		services.AddKeyedSingleton("tenant-a", workerA);
		services.AddKeyedSingleton("tenant-b", workerB);
		services.AddHealthChecks()
			.AddWorkflowWorkerHealthCheck("worker-a", serviceKey: "tenant-a")
			.AddWorkflowWorkerHealthCheck("worker-b", serviceKey: "tenant-b");

		await workerA.StartAsync(ct).ConfigureAwait(true);
		try
		{
			using ServiceProvider provider = services.BuildServiceProvider();
			HealthReport report = await provider.GetRequiredService<HealthCheckService>().CheckHealthAsync(ct).ConfigureAwait(true);

			Assert.Equal(HealthStatus.Healthy, report.Entries["worker-a"].Status);
			Assert.Equal(HealthStatus.Unhealthy, report.Entries["worker-b"].Status);
		}
		finally
		{
			await workerA.StopAsync(forced: true, ct).ConfigureAwait(true);
		}
	}

	private static WorkflowWorker NewWorker() => new(IdleWorkflowDispatcher, IdleStepDispatcher);

	private static WorkflowDispatcher IdleWorkflowDispatcher(RegisteredInstanceCatalog<WorkflowDefinition> catalog)
		=> new("workflows", (_, _) => Task.FromResult<WorkflowWorkItem?>(null), _ => Task.CompletedTask, catalog);

	private static StepDispatcher IdleStepDispatcher(RegisteredInstanceCatalog<StepDefinition> catalog)
		=> new("steps", (_, _) => Task.FromResult<StepWorkItem?>(null), (_, _) => Task.CompletedTask, catalog);
}
