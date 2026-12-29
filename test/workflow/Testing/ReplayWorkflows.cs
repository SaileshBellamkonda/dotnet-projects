// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Testing;

/// <summary>The steps of the order workflow and of its changed copies.</summary>
internal interface IOrderSteps
{
	[Step(Name = "Reserve", Version = "1")]
	Task<Greeting> ReserveAsync(Person input);

	[Step(Name = "Charge", Version = "1")]
	Task<Greeting> ChargeAsync(Person input);

	[Step(Name = "Bill", Version = "1")]
	Task<Greeting> BillAsync(Person input);

	[Step(Name = "Notify", Version = "1")]
	Task<Greeting> NotifyAsync(Person input);
}

/// <summary>How a copy of the order workflow differs from the one the histories are recorded with.</summary>
internal enum OrderChange
{
	None,
	RenamedStep,
	TimerInPlaceOfStep,
	ExtraStepAtTheEnd,
	RemovedStep,
	DifferentResult,
	Fails,
	NewVersionKeyAtTheEnd,
}

/// <summary>One workflow that reserves and charges, its changed copies, and the recording of a history.</summary>
internal static class ReplayWorkflows
{
	internal const string NAME = "Order";

	/// <summary>Registers the order workflow with a change, under the name and version of the original.</summary>
	/// <param name="change">The change, or <see cref="OrderChange.None"/> for the original.</param>
	/// <returns>The registration.</returns>
	internal static Action<IWorkflowWorkerBuilder> Register(OrderChange change = OrderChange.None)
		=> builder => builder.AddWorkflow(_ => new OrderWorkflow(change), NAME, "1");

	/// <summary>Runs the original workflow in an environment and takes its history.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the history of the completed run.</returns>
	internal static async Task<WorkflowHistory> RecordAsync(CancellationToken cancellationToken)
	{
		WorkflowTestEnvironment environment = await WorkflowTestEnvironment.StartAsync(RegisterWithSteps, cancellationToken: cancellationToken).ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			WorkflowInstanceId instance = await environment.Client.StartWorkflowAsync(NAME, "1", new Person { Name = "Ada" }, cancellationToken).ConfigureAwait(true);
			await environment.WaitForCompletionAsync(instance.InstanceId, cancellationToken).ConfigureAwait(true);
			return await environment.ExportHistoryAsync(instance.InstanceId, cancellationToken).ConfigureAwait(true);
		}
	}

	internal static void RegisterWithSteps(IWorkflowWorkerBuilder builder)
	{
		builder.Services.AddSingleton<IOrderSteps>(new OrderSteps());
		Register()(builder);
		builder.AddAnnotatedStepsFromInterface<IOrderSteps>();
	}

	private sealed class OrderWorkflow(OrderChange change) : WorkflowBase<Person, Greeting>
	{
		protected override async Task<Greeting> ExecuteAsync(WorkflowRunContext context, Person input)
		{
			IOrderSteps steps = context.CreateClient<IOrderSteps>();
			Greeting reserved = await steps.ReserveAsync(input).ConfigureAwait(true);
			if (change == OrderChange.RemovedStep)
			{
				return reserved;
			}

			if (change == OrderChange.TimerInPlaceOfStep)
			{
				await context.CreateTimer(context.CurrentUtcDateTime.AddDays(1), true).ConfigureAwait(true);
				return reserved;
			}

			Greeting charged = change == OrderChange.RenamedStep
				? await steps.BillAsync(input).ConfigureAwait(true)
				: await steps.ChargeAsync(input).ConfigureAwait(true);
			if (change == OrderChange.ExtraStepAtTheEnd)
			{
				await steps.NotifyAsync(input).ConfigureAwait(true);
			}

			if (change == OrderChange.NewVersionKeyAtTheEnd)
			{
				_ = context.GetVersion("receipt", "2");
			}

			if (change == OrderChange.Fails)
			{
				throw new InvalidOperationException("No longer possible.");
			}

			return change == OrderChange.DifferentResult
				? new Greeting { Text = "changed" }
				: new Greeting { Text = $"{reserved.Text}, {charged.Text}" };
		}
	}

	private sealed class OrderSteps : IOrderSteps
	{
		public Task<Greeting> ReserveAsync(Person input) => Task.FromResult(new Greeting { Text = $"reserved for {input.Name}" });

		public Task<Greeting> ChargeAsync(Person input) => Task.FromResult(new Greeting { Text = "charged" });

		public Task<Greeting> BillAsync(Person input) => Task.FromResult(new Greeting { Text = "billed" });

		public Task<Greeting> NotifyAsync(Person input) => Task.FromResult(new Greeting { Text = "notified" });
	}
}
