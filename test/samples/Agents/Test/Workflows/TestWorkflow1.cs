// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Agent.Test.Models;
using GoldBull.Agent.Test.Steps;

namespace GoldBull.Agent.Test.Workflows;

/// <summary>
/// A second test workflow, distinct from <see cref="TestWorkflow"/>: exercises
/// <see cref="ITestSteps.StepV3Async{T}"/> (generic JSON deserialization) and threads its result into a
/// follow-up step call.
/// </summary>
/// <remarks>
/// The original scratch harness this was adapted from declared its versioned bodies as <c>[Workflow]</c>-decorated
/// <em>static methods</em> on a plain class — a shape <c>Workflow</c>'s first-party hosting layer has never
/// supported (<c>AddAnnotatedFrom</c>/<c>AddAnnotatedWorkflowsFrom</c> both require the attribute on a
/// concrete <see cref="WorkflowDefinition"/> <em>type</em>, matching every real workflow in this repo,
/// <see cref="TestWorkflow"/> and <c>CleanupWorkflowV2</c> included) — so it could never have run
/// against this hosting layer as originally written. Rewritten here as an ordinary class-based workflow, the
/// only shape the registration path actually supports. Its <c>V2</c>/<c>V3</c> siblings (external HTTP/database
/// steps) are deliberately not carried over yet — see this project's README-equivalent tracked follow-up.
/// </remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Workflow class is instantiated by Workflow framework")]
[Workflow(Name = nameof(TestWorkflow1), Version = "V1")]
internal sealed class TestWorkflow1 : WorkflowBase<TestWorkflowInput, EmptyResult>
{
	/// <summary>
	/// Deserializes a JSON payload via the generic step, then feeds the result's <c>ServiceName</c> into a
	/// follow-up call.
	/// </summary>
	/// <param name="context">The workflow context.</param>
	/// <param name="input">The test workflow input.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns an <see cref="EmptyResult"/>.</returns>
	protected override async Task<EmptyResult> ExecuteAsync(WorkflowRunContext context, TestWorkflowInput input)
	{
		ArgumentNullException.ThrowIfNull(context);

		ITestSteps client1 = context.CreateClient<ITestSteps>("service1");

		TestModel01? response = await client1.StepV3Async<TestModel01>("""
				{
					"ServiceName": "service1",
					"Start": "2025-12-31T23:59:59Z",
					"Flags": 0
				}
				""").ConfigureAwait(true);

		if (response is null)
		{
			throw new InvalidOperationException($"{nameof(client1.StepV3Async)} unexpectedly returned null.");
		}

		_ = await client1.StepV1Async(new(response.ServiceName, DateTime.UtcNow, TestFlags.SkipContent)).ConfigureAwait(true);

		return new();
	}
}
