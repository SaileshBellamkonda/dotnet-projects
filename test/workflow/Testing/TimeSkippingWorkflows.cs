// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// CancelAsync runs callbacks on another thread, and a workflow body has to stay on the one that replays it.
#pragma warning disable CA1849

namespace GoldBull.Workflow.Testing;

/// <summary>Workflows that wait for times and events, and the scheduler, on top of <see cref="TestWorkflows"/>.</summary>
internal static class TimeSkippingWorkflows
{
	/// <summary>Registers the workflows of <see cref="TestWorkflows"/>, the ones below and a scheduler.</summary>
	/// <param name="builder">The builder of the worker.</param>
	internal static void Register(IWorkflowWorkerBuilder builder)
	{
		TestWorkflows.Register(builder);
		builder.Services.AddWorkflowScheduler();
		builder
			.AddWorkflow(static _ => new PersistentWorkflow(), "Persistent", "1")
			.AddWorkflow(static _ => new SignallingWorkflow(), "Signalling", "1")
			.AddWorkflow(static _ => new RacingWorkflow(), "Racing", "1")
			.AddWorkflow(static _ => new ListeningWorkflow(), "Listening", "1")
			.AddWorkflow(static _ => new WaitingWorkflow(), "Waiting", "1")
			.AddWorkflow(static _ => new ApprovalWorkflow(), "Approval", "1")
			.AddWorkflow(static _ => new StagedWorkflow(), "Staged", "1");
	}

	// Calls a step that fails once, and tries again a day later.
	private sealed class PersistentWorkflow : WorkflowBase<Person, Greeting>
	{
		protected override async Task<Greeting> ExecuteAsync(WorkflowRunContext context, Person input)
		{
			StepCallOptions options = new() { Retry = new StepRetryPolicy(TimeSpan.FromDays(1), maxAttempts: 2) };
			return await context.CreateClient<IGreetingSteps>(options).GreetOnSecondAttemptAsync(input).ConfigureAwait(true);
		}
	}

	// Signals an entity and then waits a week before it greets.
	private sealed class SignallingWorkflow : WorkflowBase<Person, Greeting>
	{
		protected override async Task<Greeting> ExecuteAsync(WorkflowRunContext context, Person input)
		{
			context.SignalEntity("counter", "one", "Add");
			await context.CreateTimer(context.CurrentUtcDateTime.AddDays(7), true).ConfigureAwait(true);
			return await context.CreateClient<IGreetingSteps>().GreetAsync(input).ConfigureAwait(true);
		}
	}

	private sealed class RacingWorkflow : WorkflowBase<Person, Greeting>
	{
		protected override async Task<Greeting> ExecuteAsync(WorkflowRunContext context, Person input)
		{
			using CancellationTokenSource cancel = new();
			Task<Greeting> step = context.CreateClient<IGreetingSteps>().GreetSlowlyAsync(input);
			Task<bool> timer = context.CreateTimer(context.CurrentUtcDateTime.AddMinutes(1), true, cancel.Token);
			if (await Task.WhenAny(step, timer).ConfigureAwait(true) != step)
			{
				return new Greeting { Text = "too slow" };
			}

			cancel.Cancel();
			return await step.ConfigureAwait(true);
		}
	}

	// Gives an event a day to arrive, then waits two more days.
	private sealed class ListeningWorkflow : WorkflowBase<Person, Greeting>
	{
		private readonly TaskCompletionSource<bool> _heard = new();

		protected override async Task<Greeting> ExecuteAsync(WorkflowRunContext context, Person input)
		{
			using CancellationTokenSource cancel = new();
			Task<bool> deadline = context.CreateTimer(context.CurrentUtcDateTime.AddDays(1), false, cancel.Token);
			bool heard = await (await Task.WhenAny(_heard.Task, deadline).ConfigureAwait(true)).ConfigureAwait(true);
			cancel.Cancel();

			await context.CreateTimer(context.CurrentUtcDateTime.AddDays(2), true).ConfigureAwait(true);
			return new Greeting { Text = heard ? "heard" : "missed" };
		}

		protected override void OnEvent(string name, string? input) => _heard.TrySetResult(true);
	}

	// Waits for an event that no test raises.
	private sealed class WaitingWorkflow : WorkflowBase<Person, Greeting>
	{
		private readonly TaskCompletionSource<Greeting> _heard = new();

		protected override Task<Greeting> ExecuteAsync(WorkflowRunContext context, Person input) => _heard.Task;

		protected override void OnEvent(string name, string? input) => _heard.TrySetResult(new Greeting());
	}

	private sealed class ApprovalWorkflow : WorkflowBase<Person, Greeting>
	{
		protected override async Task<Greeting> ExecuteAsync(WorkflowRunContext context, Person input)
		{
			ApprovalResult result = await context.RequestApproval("leads", "Greet them?", TimeSpan.FromDays(2)).ConfigureAwait(true);
			return new Greeting { Text = result.Decision.ToString() };
		}
	}

	// Three timers at once, set out of order. The status lists the day on which the workflow saw each one fire.
	private sealed class StagedWorkflow : WorkflowBase<Person, Greeting>
	{
		private readonly List<int> _days = [];

		protected override async Task<Greeting> ExecuteAsync(WorkflowRunContext context, Person input)
		{
			DateTime start = context.CurrentUtcDateTime;
			List<Task<bool>> timers =
			[
				context.CreateTimer(start.AddDays(4), true),
				context.CreateTimer(start.AddDays(1), true),
				context.CreateTimer(start.AddDays(3), true),
			];

			while (timers.Count > 0)
			{
				timers.Remove(await Task.WhenAny(timers).ConfigureAwait(true));
				_days.Add((int)Math.Round((context.CurrentUtcDateTime - start).TotalDays));
			}

			return new Greeting();
		}

		protected override object? OnGetStatus() => string.Join(',', _days);
	}
}
