// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// The abstract base of user workflow logic — what <see cref="WorkflowReplayExecutor"/> replays.
/// </summary>
/// <remarks>
/// <c>Workflow</c>'s <c>WorkflowBase&lt;TInput, TResult&gt;</c> derives from this directly,
/// supplying the typed convenience/exception-wrapping surface — not duplicated here, since this repo already owns that layer.
/// </remarks>
public abstract class WorkflowDefinition
{
	/// <summary>Executes the workflow.</summary>
	/// <param name="context">The context through which the workflow schedules work and observes replay state.</param>
	/// <param name="input">The workflow's serialized input, or <see langword="null"/> if none was supplied.</param>
	/// <returns>A task that completes with the workflow's serialized output once it finishes.</returns>
	public abstract Task<string?> Execute(WorkflowRunContext context, string? input);

	/// <summary>Delivers an external event raised into this workflow instance while it is running.</summary>
	/// <param name="context">The context the event was raised against.</param>
	/// <param name="name">The event's name.</param>
	/// <param name="input">The event's serialized payload, or <see langword="null"/> if none was supplied.</param>
	/// <remarks>
	/// The engine's push-style external-event delivery primitive — called for <em>every</em> raised event,
	/// independently of and in addition to <see cref="WorkflowRunContext.ReceiveEvent{T}"/>'s pull-style,
	/// per-name-buffered await. Not named <c>RaiseEvent</c>, which collides with
	/// the reserved "raise event" language keyword pattern flagged by CA1716/CA1030 in non-C# CLS consumers.
	/// Default implementation does nothing; override to react to events by name.
	/// </remarks>
	public virtual void HandleExternalEvent(WorkflowRunContext context, string name, string? input)
	{
	}

	/// <summary>Gets the workflow's current custom status text.</summary>
	/// <returns>A free-form status string, or <see langword="null"/> if none is set.</returns>
	/// <remarks>Default implementation returns <see langword="null"/>; override to expose progress reporting.</remarks>
	public virtual string? GetStatus() => null;
}
