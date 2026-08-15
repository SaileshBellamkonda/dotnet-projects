// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine.Command;

/// <summary>
/// The abstract base of every action a workflow's execution can request of the dispatcher.
/// </summary>
/// <remarks>
/// This type carries no JSON-discriminator machinery: actions are an in-process return value
/// of <see cref="WorkflowReplayExecutor"/> (never independently persisted or serialized — the dispatcher
/// translates each one into a <see cref="WorkflowEvent"/>/<c>WorkflowMessage</c>, which <em>is</em> what
/// crosses the wire), so callers pattern-match on the concrete C# type directly rather than a
/// type-discriminator enum property.
/// </remarks>
public abstract class WorkflowAction
{
	/// <summary>Gets or sets this action's position within its workflow turn's action sequence.</summary>
	/// <value>The same monotonically increasing identifier used as the corresponding history event's <see cref="WorkflowEvent.EventId"/> once checkpointed.</value>
	/// <remarks>
	/// Settable, not <c>init</c>-only: a continue-as-new completion action (<see cref="Command.CompleteWorkflowAction"/>)
	/// is built when <see cref="WorkflowRunContext.ContinueAsNew(object?, string?, bool, bool)"/> is called, before its final
	/// sequence position is known — <see cref="Id"/> is assigned only once it is actually redeemed as the
	/// execution's completion action.
	/// </remarks>
	public required int Id { get; set; }
}
