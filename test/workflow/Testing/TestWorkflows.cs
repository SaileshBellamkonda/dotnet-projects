// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Testing;

/// <summary>The steps the test workflows call.</summary>
internal interface IGreetingSteps
{
	[Step(Name = "Greet", Version = "1")]
	Task<Greeting> GreetAsync(Person input);

	[Step(Name = "GreetSlowly", Version = "1")]
	Task<Greeting> GreetSlowlyAsync(Person input);

	[Step(Name = "GreetOnSecondAttempt", Version = "1")]
	Task<Greeting> GreetOnSecondAttemptAsync(Person input);

	[Step(Name = "Hang", Version = "1")]
	Task<Greeting> HangAsync(Person input, CancellationToken cancellationToken = default);
}

/// <summary>Who a greeting is for.</summary>
internal sealed record Person : BaseInput
{
	public string Name { get; init; } = string.Empty;
}

/// <summary>What a greeting workflow returns.</summary>
internal sealed record Greeting : BaseResult
{
	public string Text { get; init; } = string.Empty;
}

/// <summary>The workflows and steps the tests run.</summary>
internal static class TestWorkflows
{
	/// <summary>Registers every workflow and step of the tests, with the service behind the steps.</summary>
	/// <param name="builder">The builder of the worker.</param>
	internal static void Register(IWorkflowWorkerBuilder builder)
	{
		builder.Services.AddSingleton<IGreetingSteps>(new GreetingSteps());
		RegisterWorkflows(builder);
		builder.AddAnnotatedStepsFromInterface<IGreetingSteps>();
	}

	/// <summary>Registers the workflows of the tests without any step.</summary>
	/// <param name="builder">The builder of the worker.</param>
	internal static void RegisterWorkflows(IWorkflowWorkerBuilder builder)
		=> builder
			.AddWorkflow(static _ => new GreetingWorkflow(), "Greeting", "1")
			.AddWorkflow(static _ => new ParentWorkflow(), "Parent", "1")
			.AddWorkflow(static _ => new RefusingWorkflow(), "Refusing", "1")
			.AddWorkflow(static _ => new ReminderWorkflow(), "Reminder", "1")
			.AddWorkflow(static _ => new StuckWorkflow(), "Stuck", "1");

	private sealed class GreetingWorkflow : WorkflowBase<Person, Greeting>
	{
		protected override async Task<Greeting> ExecuteAsync(WorkflowRunContext context, Person input)
			=> await context.CreateClient<IGreetingSteps>().GreetAsync(input).ConfigureAwait(true);
	}

	private sealed class ParentWorkflow : WorkflowBase<Person, Greeting>
	{
		protected override async Task<Greeting> ExecuteAsync(WorkflowRunContext context, Person input)
			=> await context.CreateSubWorkflow<Greeting>("Greeting", "1", instanceId: null, input).ConfigureAwait(true);
	}

	private sealed class RefusingWorkflow : WorkflowBase<Person, Greeting>
	{
		protected override Task<Greeting> ExecuteAsync(WorkflowRunContext context, Person input)
			=> throw new InvalidOperationException("Nobody is greeted here.");
	}

	// Greets a week after it was asked to.
	private sealed class ReminderWorkflow : WorkflowBase<Person, Greeting>
	{
		protected override async Task<Greeting> ExecuteAsync(WorkflowRunContext context, Person input)
		{
			await context.CreateTimer(context.CurrentUtcDateTime.AddDays(7), true).ConfigureAwait(true);
			return await context.CreateClient<IGreetingSteps>().GreetAsync(input).ConfigureAwait(true);
		}
	}

	private sealed class StuckWorkflow : WorkflowBase<Person, Greeting>
	{
		protected override async Task<Greeting> ExecuteAsync(WorkflowRunContext context, Person input)
			=> await context.CreateClient<IGreetingSteps>().HangAsync(input).ConfigureAwait(true);
	}

	private sealed class GreetingSteps : IGreetingSteps
	{
		private int _attempts;

		public Task<Greeting> GreetAsync(Person input)
			=> Task.FromResult(new Greeting { Text = $"Hello, {input.Name}" });

		// Takes real time, which a skipping clock must sit out.
		public async Task<Greeting> GreetSlowlyAsync(Person input)
		{
			await Task.Delay(TimeSpan.FromMilliseconds(300), TimeProvider.System).ConfigureAwait(false);
			return await GreetAsync(input).ConfigureAwait(false);
		}

		public Task<Greeting> GreetOnSecondAttemptAsync(Person input)
			=> Interlocked.Increment(ref _attempts) > 1 ? GreetAsync(input) : throw new InvalidOperationException("Not yet.");

		// Returns only when the worker is stopped.
		public async Task<Greeting> HangAsync(Person input, CancellationToken cancellationToken = default)
		{
			await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
			return new Greeting();
		}
	}
}
