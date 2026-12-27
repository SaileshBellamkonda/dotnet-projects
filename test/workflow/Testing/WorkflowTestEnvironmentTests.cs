// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Testing;

/// <summary>Tests that the environment runs workflows on the engine and tells when it has nothing left to do.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowTestEnvironmentTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public async Task RunAsync_OneStepWorkflow_ReturnsTheResultOfTheStep()
	{
		WorkflowTestEnvironment environment = await StartAsync().ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			Greeting? greeting = await environment.RunAsync<Greeting>("Greeting", "1", new Person { Name = "Ada" }, Ct).ConfigureAwait(true);

			Assert.Equal("Hello, Ada", greeting?.Text);
		}
	}

	[Fact]
	public async Task RunAsync_WorkflowWithASubWorkflow_ReturnsTheResultOfTheChild()
	{
		WorkflowTestEnvironment environment = await StartAsync().ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			Greeting? greeting = await environment.RunAsync<Greeting>("Parent", "1", new Person { Name = "Ada" }, Ct).ConfigureAwait(true);

			Assert.Equal("Hello, Ada", greeting?.Text);
		}
	}

	[Fact]
	public async Task RunAsync_WorkflowThatFails_ThrowsWithItsFailure()
	{
		WorkflowTestEnvironment environment = await StartAsync().ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			WorkflowTestException failure = await Assert.ThrowsAsync<WorkflowTestException>(
				() => environment.RunAsync<Greeting>("Refusing", "1", new Person { Name = "Ada" }, Ct)).ConfigureAwait(true);

			Assert.Contains("Refusing", failure.Message, StringComparison.Ordinal);
			Assert.Contains("Failed", failure.Message, StringComparison.Ordinal);
			Assert.Contains("Nobody is greeted here.", failure.Message, StringComparison.Ordinal);
		}
	}

	// Idle is when nothing can run now; a timer that waits is not work, and the clock stays.
	[Fact]
	public async Task RunToIdleAsync_WorkflowOnATimer_ReturnsWithTheInstanceWaiting()
	{
		WorkflowTestEnvironment environment = await StartAsync().ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			WorkflowInstanceId instance = await environment.Client.StartWorkflowAsync("Reminder", "1", new Person { Name = "Ada" }, Ct).ConfigureAwait(true);
			DateTimeOffset before = environment.UtcNow;

			await environment.RunToIdleAsync(Ct).ConfigureAwait(true);
			WorkflowSnapshot? state = await environment.Client.GetStateAsync(instance.InstanceId, cancellationToken: Ct).ConfigureAwait(true);

			Assert.Equal(WorkflowStatus.Running, state?.Status);
			Assert.InRange(environment.UtcNow, before, before + TimeSpan.FromHours(1));
		}
	}

	[Fact]
	public async Task RunToIdleAsync_StepThatDoesNotReturn_FailsAfterTheRealTimeLimit()
	{
		WorkflowTestEnvironment environment = await StartAsync(new WorkflowTestEnvironmentOptions { RealTimeout = TimeSpan.FromSeconds(1) }).ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			await environment.Client.StartWorkflowAsync("Stuck", "1", new Person(), Ct).ConfigureAwait(true);

			await Assert.ThrowsAsync<WorkflowTestException>(() => environment.RunToIdleAsync(Ct)).ConfigureAwait(true);
		}
	}

	[Fact]
	public async Task StartAsync_WithAStartTime_RunsTheEnvironmentOnThatClock()
	{
		DateTimeOffset start = new(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);
		WorkflowTestEnvironment environment = await StartAsync(new WorkflowTestEnvironmentOptions
		{
			StartTime = start,
			ConfigureServices = static services => services.AddSingleton(TimeProvider.System),
		}).ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			WorkflowInstanceId instance = await environment.Client.StartWorkflowAsync("Greeting", "1", new Person(), Ct).ConfigureAwait(true);
			WorkflowSnapshot state = await environment.WaitForCompletionAsync(instance.InstanceId, Ct).ConfigureAwait(true);

			// A TimeProvider the test registers does not replace the clock of the environment.
			Assert.InRange(environment.UtcNow, start, start.AddMinutes(5));
			Assert.InRange(state.CreatedTime, start.UtcDateTime, start.UtcDateTime.AddMinutes(5));
			Assert.Same(environment.Client, environment.Services.GetService(typeof(WorkflowClient)));
		}
	}

	[Fact]
	public async Task DisposeAsync_Twice_StopsTheWorkerOnce()
	{
		WorkflowTestEnvironment environment = await StartAsync().ConfigureAwait(true);
		WorkflowWorker worker = (WorkflowWorker)environment.Services.GetService(typeof(WorkflowWorker))!;

		await environment.DisposeAsync().ConfigureAwait(true);
		await environment.DisposeAsync().ConfigureAwait(true);

		Assert.False(worker.IsRunning);
		await Assert.ThrowsAsync<ObjectDisposedException>(() => environment.RunToIdleAsync(Ct)).ConfigureAwait(true);
	}

	private static Task<WorkflowTestEnvironment> StartAsync(WorkflowTestEnvironmentOptions? options = null)
		=> WorkflowTestEnvironment.StartAsync(TestWorkflows.Register, options, Ct);
}
