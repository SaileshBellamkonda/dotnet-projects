// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// A workflow body has to stay on the thread that replays it, which CancelAsync leaves.
#pragma warning disable CA1849

namespace GoldBull.Workflow.Testing;

/// <summary>The steps of the workflows of the sweep.</summary>
internal interface ISweepSteps
{
	[Step(Name = "Sweep/Echo", Version = "1")]
	Task<Greeting> EchoAsync(Person input);

	[Step(Name = "Sweep/Fail", Version = "1")]
	Task<Greeting> FailAsync(Person input);

	[Step(Name = "Sweep/FailOnce", Version = "1")]
	Task<Greeting> FailOnceAsync(Person input);
}

/// <summary>One workflow for each kind of history the engine writes.</summary>
internal static class ReplaySweepWorkflows
{
	/// <summary>Registers the workflows, their steps and an entity.</summary>
	/// <param name="builder">The builder of the worker.</param>
	internal static void Register(IWorkflowWorkerBuilder builder)
	{
		builder.Services.AddSingleton<ISweepSteps>(new SweepSteps());
		builder
			.AddWorkflow(static _ => new FanOut(), "FanOut", "1")
			.AddWorkflow(static _ => new Timers(), "Timers", "1")
			.AddWorkflow(static _ => new Events(), "Events", "1")
			.AddWorkflow(static _ => new Calls(), "Calls", "1")
			.AddWorkflow(static _ => new Family(), "Family", "1")
			.AddWorkflow(static _ => new Entities(), "Entities", "1")
			.AddWorkflow(static _ => new Approvals(), "Approvals", "1")
			.AddWorkflow(static _ => new Hashing(), "Hashing", "1")
			.AddWorkflow(static _ => new Versioned(), "Versioned", "1")
			.AddWorkflow(static _ => new Looping(), "Looping", "1")
			.AddWorkflow(static _ => new Throwing(), "Throwing", "1")
			.AddWorkflow(static _ => new FailingStep(), "FailingStep", "1")
			.AddWorkflow(static _ => new FailingOnce(), "FailingOnce", "1")
			.AddWorkflow(static _ => new Retrying(), "Retrying", "1")
			.AddWorkflow(static _ => new Expiring(), "Expiring", "1")
			.AddEntity(static _ => new Counter(), "counter")
			.AddAnnotatedStepsFromInterface<ISweepSteps>();
	}

	private static Person Named(string name) => new() { Name = name };

	private sealed class FanOut : WorkflowBase<Person, Greeting>
	{
		protected override async Task<Greeting> ExecuteAsync(WorkflowRunContext context, Person input)
		{
			ISweepSteps steps = context.CreateClient<ISweepSteps>();
			Greeting[] all = await Task.WhenAll(steps.EchoAsync(Named("a")), steps.EchoAsync(Named("b")), steps.EchoAsync(Named("c"))).ConfigureAwait(true);
			Greeting last = await steps.EchoAsync(input).ConfigureAwait(true);
			return new Greeting { Text = string.Join(',', all.Append(last).Select(static one => one.Text)) };
		}
	}

	private sealed class Timers : WorkflowBase<Person, Greeting>
	{
		protected override async Task<Greeting> ExecuteAsync(WorkflowRunContext context, Person input)
		{
			ISweepSteps steps = context.CreateClient<ISweepSteps>();
			await context.CreateTimer(context.CurrentUtcDateTime.AddDays(1), true).ConfigureAwait(true);

			// A timer that loses a race, canceled once and left running once.
			using CancellationTokenSource cancel = new();
			Task<bool> canceled = context.CreateTimer(context.CurrentUtcDateTime.AddHours(1), true, cancel.Token);
			await Task.WhenAny(steps.EchoAsync(input), canceled).ConfigureAwait(true);
			cancel.Cancel();
			Task<bool> left = context.CreateTimer(context.CurrentUtcDateTime.AddMinutes(1), true);
			await Task.WhenAny(steps.EchoAsync(input), left).ConfigureAwait(true);
			await context.CreateTimer(context.CurrentUtcDateTime.AddDays(1), true).ConfigureAwait(true);
			return await steps.EchoAsync(input).ConfigureAwait(true);
		}
	}

	private sealed class Events : WorkflowBase<Person, Greeting>
	{
		protected override async Task<Greeting> ExecuteAsync(WorkflowRunContext context, Person input)
		{
			string first = await context.ReceiveEvent<string>("first").ConfigureAwait(true);

			// One receive that times out, and one that is given up when a timer comes first.
			try
			{
				await context.ReceiveEvent<string>("late", TimeSpan.FromHours(1)).ConfigureAwait(true);
			}
			catch (EventReceiveTimeoutException)
			{
				first += " late";
			}

			using CancellationTokenSource giveUp = new();
			Task<string> never = context.ReceiveEvent<string>("never", timeout: null, giveUp.Token);
			await Task.WhenAny(never, context.CreateTimer(context.CurrentUtcDateTime.AddMinutes(1), true)).ConfigureAwait(true);
			giveUp.Cancel();

			string second = await context.ReceiveEvent<string>("second").ConfigureAwait(true);
			return await context.CreateClient<ISweepSteps>().EchoAsync(Named($"{first} {second}")).ConfigureAwait(true);
		}
	}

	private sealed class Calls : WorkflowBase<Person, Greeting>
	{
		protected override async Task<Greeting> ExecuteAsync(WorkflowRunContext context, Person input)
		{
			ISweepSteps steps = context.CreateClient<ISweepSteps>();
			context.SendEvent("somebody-else", "hello", input);
			context.SignalEntity("counter", "calls", "add");
			context.SignalEntityAt("counter", "calls", "add", context.CurrentUtcDateTime.AddHours(1));
			_ = steps.EchoAsync(Named("nobody waits"));
			Greeting greeting = await steps.EchoAsync(input).ConfigureAwait(true);
			context.SendEvent("somebody-else", "goodbye", eventData: null, context.CurrentUtcDateTime.AddHours(1));
			return greeting;
		}
	}

	private sealed class Family : WorkflowBase<Person, Greeting>
	{
		protected override async Task<Greeting> ExecuteAsync(WorkflowRunContext context, Person input)
		{
			Greeting child = await context.CreateSubWorkflow<Greeting>("FanOut", "1", instanceId: null, input).ConfigureAwait(true);
			try
			{
				await context.CreateSubWorkflow<Greeting>("Throwing", "1", instanceId: null, input).ConfigureAwait(true);
			}
			catch (SubWorkflowFailedException)
			{
				// Expected: the failed child is part of the history.
			}

			await context.CreateSubWorkflow<Greeting>("Hashing", "1", instanceId: null, input, new SubWorkflowOptions { IsHidden = true }).ConfigureAwait(true);
			return child;
		}
	}

	private sealed class Entities : WorkflowBase<Person, Greeting>
	{
		protected override async Task<Greeting> ExecuteAsync(WorkflowRunContext context, Person input)
		{
			int count = await context.CallEntityAsync<int>("counter", "one", "add").ConfigureAwait(true);
			try
			{
				await context.CallEntityAsync<int>("counter", "one", "fail").ConfigureAwait(true);
			}
			catch (EntityCallFailedException)
			{
				// Expected: the failed operation is part of the history.
			}

			IAsyncDisposable held = await context.LockEntitiesAsync(("counter", "one"), ("counter", "two")).ConfigureAwait(true);
			await using (held.ConfigureAwait(true))
			{
				count += await context.CallEntityAsync<int>("counter", "two", "add").ConfigureAwait(true);
			}

			// Left held: the end of the workflow releases it.
			_ = await context.LockEntitiesAsync(("counter", "three")).ConfigureAwait(true);
			return new Greeting { Text = $"{count}" };
		}
	}

	private sealed class Approvals : WorkflowBase<Person, Greeting>
	{
		protected override async Task<Greeting> ExecuteAsync(WorkflowRunContext context, Person input)
		{
			ApprovalResult decided = await context.RequestApproval("leads", "Greet them?", TimeSpan.FromDays(30)).ConfigureAwait(true);
			ApprovalResult expired = await context.RequestApproval("leads", "Still?", TimeSpan.FromHours(1)).ConfigureAwait(true);

			using CancellationTokenSource giveUp = new();
			Task<ApprovalResult> unwanted = context.RequestApproval("leads", "Never mind.", TimeSpan.FromDays(30), giveUp.Token);
			await Task.WhenAny(unwanted, context.CreateTimer(context.CurrentUtcDateTime.AddMinutes(1), true)).ConfigureAwait(true);
			giveUp.Cancel();
			await context.CreateTimer(context.CurrentUtcDateTime.AddMinutes(1), true).ConfigureAwait(true);
			return new Greeting { Text = $"{decided.Decision} {expired.Decision}" };
		}
	}

	private sealed class Hashing : WorkflowBase<Person, Greeting>
	{
		protected override async Task<Greeting> ExecuteAsync(WorkflowRunContext context, Person input)
		{
			string first = await context.HashAsync("order").ConfigureAwait(true);
			Greeting echoed = await context.CreateClient<ISweepSteps>().EchoAsync(input).ConfigureAwait(true);
			string second = await context.HashAsync("order", input).ConfigureAwait(true);
			string third = await context.HashAsync("order", input).ConfigureAwait(true);
			return new Greeting { Text = $"{first} {echoed.Text} {second} {third}" };
		}
	}

	private sealed class Versioned : WorkflowBase<Person, Greeting>
	{
		protected override async Task<Greeting> ExecuteAsync(WorkflowRunContext context, Person input)
		{
			ISweepSteps steps = context.CreateClient<ISweepSteps>();
			string start = context.GetVersion("greeting", "2");
			await steps.EchoAsync(input).ConfigureAwait(true);
			string again = context.GetVersion("greeting", "2");
			string other = context.GetVersion("other", "1");
			await context.CreateTimer(context.CurrentUtcDateTime.AddMinutes(1), true).ConfigureAwait(true);
			string late = context.GetVersion("late", "1");
			return await steps.EchoAsync(Named($"{start}{again}{other}{late}")).ConfigureAwait(true);
		}
	}

	// Runs three generations. The input counts them.
	private sealed class Looping : WorkflowBase<Person, Greeting>
	{
		protected override async Task<Greeting> ExecuteAsync(WorkflowRunContext context, Person input)
		{
			await context.CreateClient<ISweepSteps>().EchoAsync(input).ConfigureAwait(true);
			if (input.Name.Length < 3)
			{
				context.ContinueAsNew(Named(input.Name + "."), carryUnreceivedEvents: true, carryVersions: true);
				return new Greeting();
			}

			string note = await context.ReceiveEvent<string>("note").ConfigureAwait(true);
			return new Greeting { Text = note };
		}
	}

	private sealed class Throwing : WorkflowBase<Person, Greeting>
	{
		protected override async Task<Greeting> ExecuteAsync(WorkflowRunContext context, Person input)
		{
			await context.CreateClient<ISweepSteps>().EchoAsync(input).ConfigureAwait(true);
			throw new InvalidOperationException("Always.");
		}
	}

	private sealed class FailingStep : WorkflowBase<Person, Greeting>
	{
		protected override async Task<Greeting> ExecuteAsync(WorkflowRunContext context, Person input)
			=> await context.CreateClient<ISweepSteps>().FailAsync(input).ConfigureAwait(true);
	}

	private sealed class FailingOnce : WorkflowBase<Person, Greeting>
	{
		protected override async Task<Greeting> ExecuteAsync(WorkflowRunContext context, Person input)
		{
			ISweepSteps steps = context.CreateClient<ISweepSteps>();
			await steps.EchoAsync(input).ConfigureAwait(true);
			return await steps.FailOnceAsync(input).ConfigureAwait(true);
		}
	}

	private sealed class Retrying : WorkflowBase<Person, Greeting>
	{
		protected override async Task<Greeting> ExecuteAsync(WorkflowRunContext context, Person input)
		{
			StepCallOptions options = new() { Retry = new StepRetryPolicy(TimeSpan.FromHours(1), maxAttempts: 3) };
			return await context.CreateClient<ISweepSteps>(options).FailOnceAsync(input).ConfigureAwait(true);
		}
	}

	private sealed class Expiring : WorkflowBase<Person, Greeting>
	{
		protected override async Task<Greeting> ExecuteAsync(WorkflowRunContext context, Person input)
		{
			context.SetDeadline(context.CurrentUtcDateTime.AddDays(1));
			await context.CreateClient<ISweepSteps>().EchoAsync(input).ConfigureAwait(true);
			return new Greeting { Text = await context.ReceiveEvent<string>("never").ConfigureAwait(true) };
		}
	}

	private sealed class Count
	{
		public int Value { get; set; }
	}

	private sealed class Counter : EntityBase<Count>
	{
		protected override Task<object?> ExecuteOperationAsync(string operationName, string? input)
		{
			if (operationName != "add")
			{
				throw new InvalidOperationException("No such operation.");
			}

			State ??= new Count();
			return Task.FromResult<object?>(++State.Value);
		}
	}

	private sealed class SweepSteps : ISweepSteps
	{
		private int _attempts;

		public Task<Greeting> EchoAsync(Person input) => Task.FromResult(new Greeting { Text = input.Name });

		public Task<Greeting> FailAsync(Person input) => throw new InvalidOperationException("Always.");

		public Task<Greeting> FailOnceAsync(Person input)
			=> Interlocked.Increment(ref _attempts) > 1 ? EchoAsync(input) : throw new InvalidOperationException("Not yet.");
	}
}
