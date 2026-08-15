// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// The abstract base of user step logic — one unit of work a workflow schedules and awaits.
/// </summary>
/// <remarks>
/// A step is the non-deterministic half of the programming model: unlike <see cref="WorkflowDefinition"/> it is
/// never replayed, runs at-least-once, and may freely call the outside world.
/// <c>Workflow</c>'s <c>StepBase&lt;TInput, TResult&gt;</c> derives from this,
/// supplying the typed serialization surface, so no typed overload is duplicated here.
/// </remarks>
public abstract class StepDefinition
{
	/// <summary>Executes the step.</summary>
	/// <param name="context">Describes the workflow instance on whose behalf this step is running.</param>
	/// <param name="input">The step's serialized input, or <see langword="null"/> if none was supplied.</param>
	/// <returns>A task that completes with the step's serialized output.</returns>
	/// <remarks>
	/// Throw <see cref="Exceptions.StepFailureException"/> to control the structured failure the workflow
	/// observes. Any other exception is captured automatically and reported as a failure with details derived
	/// from the exception, so a step never has to catch on the engine's behalf.
	/// </remarks>
	public abstract Task<string?> Run(StepRunContext context, string? input);
}
