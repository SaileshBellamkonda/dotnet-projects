// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Testing;

/// <summary>Tests that a step can be replaced by a fake, and that the environment records the calls of steps.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class StepFakeTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public async Task RunAsync_WithoutAFake_RecordsTheCallOfTheRealStep()
	{
		WorkflowTestEnvironment environment = await WorkflowTestEnvironment.StartAsync(TestWorkflows.Register, cancellationToken: Ct).ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			Assert.Empty(environment.StepCalls);
			WorkflowInstanceId instance = await environment.Client.StartWorkflowAsync("Greeting", "1", new Person { Name = "Ada" }, Ct).ConfigureAwait(true);
			await environment.WaitForCompletionAsync(instance.InstanceId, Ct).ConfigureAwait(true);

			StepCall call = Assert.Single(environment.StepCalls);
			Assert.Equal("Greet", call.Name);
			Assert.Equal("1", call.Version);
			Assert.Equal(instance.InstanceId, call.InstanceId);
			Assert.Contains("Ada", call.Input, StringComparison.Ordinal);
		}
	}

	// The fake is registered after the real service, so dependency injection resolves the fake.
	[Fact]
	public async Task RunAsync_WithAFakeServiceBehindTheStepInterface_RunsTheFake()
	{
		WorkflowTestEnvironment environment = await WorkflowTestEnvironment.StartAsync(
			TestWorkflows.Register,
			new WorkflowTestEnvironmentOptions { ConfigureServices = static services => services.AddSingleton<IGreetingSteps>(new FakeGreetingSteps()) },
			Ct).ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			Greeting? greeting = await environment.RunAsync<Greeting>("Greeting", "1", new Person { Name = "Ada" }, Ct).ConfigureAwait(true);

			Assert.Equal("Faked for Ada", greeting?.Text);
			Assert.Equal("Greet", Assert.Single(environment.StepCalls).Name);
		}
	}

	// No step of that name exists here, as for a step another service runs.
	[Fact]
	public async Task RunAsync_TwoInstancesWithAFakeByName_EachGetsItsOwnCall()
	{
		WorkflowTestEnvironment environment = await WorkflowTestEnvironment.StartAsync(
			static builder =>
			{
				TestWorkflows.RegisterWorkflows(builder);
				builder.AddFakeStep("Greet", "1", static call => new Greeting { Text = $"{call.InstanceId} {call.Input}" });
			},
			cancellationToken: Ct).ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			WorkflowInstanceId ada = await environment.Client.StartWorkflowAsync("Greeting", "1", new Person { Name = "Ada" }, Ct).ConfigureAwait(true);
			WorkflowInstanceId bob = await environment.Client.StartWorkflowAsync("Greeting", "1", new Person { Name = "Bob" }, Ct).ConfigureAwait(true);

			WorkflowSnapshot first = await environment.WaitForCompletionAsync(ada.InstanceId, Ct).ConfigureAwait(true);
			WorkflowSnapshot second = await environment.WaitForCompletionAsync(bob.InstanceId, Ct).ConfigureAwait(true);

			// The input of the call is the JSON array of the arguments of the step.
			Assert.Contains($"{ada.InstanceId} [{{", first.Output, StringComparison.Ordinal);
			Assert.Contains("Ada", first.Output, StringComparison.Ordinal);
			Assert.Contains($"{bob.InstanceId} [{{", second.Output, StringComparison.Ordinal);
			Assert.Contains("Bob", second.Output, StringComparison.Ordinal);
			Assert.Equal(
				new[] { ada.InstanceId, bob.InstanceId }.Order(StringComparer.Ordinal),
				environment.StepCalls.Select(call => call.InstanceId).Order(StringComparer.Ordinal));
		}
	}

	[Fact]
	public async Task RunAsync_FakeThatThrowsTwice_IsRetriedAsTheRealStepWouldBe()
	{
		int attempts = 0;
		WorkflowTestEnvironment environment = await WorkflowTestEnvironment.StartAsync(
			builder =>
			{
				builder.AddWorkflow(static _ => new RetryingWorkflow(), "Retrying", "1");
				builder.AddFakeStep("Greet", "1", _ => Interlocked.Increment(ref attempts) > 2
					? new Greeting { Text = "at last" }
					: throw new InvalidOperationException("Not yet."));
			},
			cancellationToken: Ct).ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			DateTimeOffset before = environment.UtcNow;

			Greeting? greeting = await environment.RunAsync<Greeting>("Retrying", "1", new Person { Name = "Ada" }, Ct).ConfigureAwait(true);

			// Three attempts an hour apart.
			Assert.Equal("at last", greeting?.Text);
			Assert.Equal(3, environment.StepCalls.Count);
			Assert.InRange(environment.UtcNow - before, TimeSpan.FromHours(2), TimeSpan.FromHours(3));
		}
	}

	[Fact]
	public async Task StartAsync_WithAFakeForAStepThatIsRegistered_Throws()
		=> await Assert.ThrowsAsync<InvalidOperationException>(() => WorkflowTestEnvironment.StartAsync(
			static builder =>
			{
				TestWorkflows.Register(builder);
				builder.AddFakeStep("Greet", "1", static _ => new Greeting());
			},
			cancellationToken: Ct)).ConfigureAwait(true);

	private sealed class RetryingWorkflow : WorkflowBase<Person, Greeting>
	{
		protected override async Task<Greeting> ExecuteAsync(WorkflowRunContext context, Person input)
		{
			StepCallOptions options = new() { Retry = new StepRetryPolicy(TimeSpan.FromHours(1), maxAttempts: 3) };
			return await context.CreateClient<IGreetingSteps>(options).GreetAsync(input).ConfigureAwait(true);
		}
	}

	private sealed class FakeGreetingSteps : IGreetingSteps
	{
		public Task<Greeting> GreetAsync(Person input) => Task.FromResult(new Greeting { Text = $"Faked for {input.Name}" });

		public Task<Greeting> GreetSlowlyAsync(Person input) => GreetAsync(input);

		public Task<Greeting> GreetOnSecondAttemptAsync(Person input) => GreetAsync(input);

		public Task<Greeting> HangAsync(Person input, CancellationToken cancellationToken = default) => GreetAsync(input);
	}
}
