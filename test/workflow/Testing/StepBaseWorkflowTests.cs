// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Testing;

/// <summary>Tests that a <see cref="StepBase{TInput, TResult}"/> step reads the input a workflow schedules it with.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class StepBaseWorkflowTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public async Task RunAsync_WorkflowCallingAStepBaseStep_PassesTheInputToTheStep()
	{
		WorkflowTestEnvironment environment = await WorkflowTestEnvironment.StartAsync(Register, cancellationToken: Ct).ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			ShoutResult? result = await environment.RunAsync<ShoutResult>("Caller", "1", new ShoutInput { Message = "hello" }, Ct).ConfigureAwait(true);

			Assert.Equal("HELLO", result?.Answer);
		}
	}

	private static void Register(IWorkflowWorkerBuilder builder)
		=> builder
			.AddWorkflow(static _ => new CallerWorkflow(), "Caller", "1")
			.AddStep(static _ => new ShoutStep(), "Shout", "1");

	private sealed record ShoutInput : BaseInput
	{
		public string Message { get; init; } = string.Empty;
	}

	private sealed record ShoutResult : BaseResult
	{
		public string Answer { get; init; } = string.Empty;
	}

	private sealed class CallerWorkflow : WorkflowBase<ShoutInput, ShoutResult>
	{
		protected override async Task<ShoutResult> ExecuteAsync(WorkflowRunContext context, ShoutInput input)
			=> await context.ScheduleStep<ShoutResult>("Shout", "1", input).ConfigureAwait(true);
	}

	private sealed class ShoutStep : StepBase<ShoutInput, ShoutResult>
	{
		protected override Task<ShoutResult> RunAsync(StepRunContext context, ShoutInput input)
			=> Task.FromResult(new ShoutResult { Answer = input.Message.ToUpperInvariant() });
	}
}
