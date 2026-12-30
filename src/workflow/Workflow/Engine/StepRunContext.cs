// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// The ambient context supplied to a <see cref="StepDefinition"/> for one execution.
/// </summary>
/// <remarks>
/// Deliberately minimal: a step is not replayed, so it needs none of the determinism machinery
/// <see cref="WorkflowRunContext"/> carries. It exists so a step can attribute work to the instance that
/// scheduled it — for logging, tracing and tenancy — without being handed the dispatcher itself.
/// </remarks>
public sealed class StepRunContext
{
	/// <summary>Gets the workflow instance on whose behalf this step is running.</summary>
	public required WorkflowInstanceId Instance { get; init; }

	/// <summary>Gets the name the running step is registered under, a service key prefix included, such as <c>key/Name</c>.</summary>
	/// <remarks>Not required: it is <see langword="null"/> for a step run directly, as in a unit test.</remarks>
	public string? StepName { get; init; }

	/// <summary>Gets the version of the running step.</summary>
	/// <remarks>Not required: it is <see langword="null"/> for a step run directly, as in a unit test.</remarks>
	public string? StepVersion { get; init; }

	/// <summary>Gets how often the work item of this step has been claimed, this claim included.</summary>
	/// <value>1 on the first delivery, or 0 for a step run directly, as in a unit test.</value>
	/// <remarks>Above 1, an earlier claim may have run the step in part, for example on a worker that stopped before it recorded the result.</remarks>
	public int DeliveryCount { get; init; }

	/// <summary>Gets the delivery limit of the worker that runs the step.</summary>
	/// <value>The limit, or 0 when there is none or the step is run directly.</value>
	/// <remarks>A published step (see <see cref="WorkflowPublishedSteps"/>) can run with a <see cref="DeliveryCount"/> above it.</remarks>
	public int MaxDeliveryAttempts { get; init; }

	/// <summary>Gets the token a step's own work should observe, cancelled on a lost lease or a worker shutdown. Defaults to <see cref="CancellationToken.None"/>.</summary>
	/// <remarks>
	/// Not required: a step run directly (e.g. in a unit test) rather than through <see cref="StepDispatcher"/>
	/// has nothing to cancel it. Cooperative, not a hard kill — a step that never checks it simply keeps running
	/// past the point its result is no longer wanted. Scoped to one call: a step must never cache or forward this
	/// token past its own <see cref="StepDefinition.Run"/> — see <c>StepClientProxy</c>'s own remarks on why
	/// tokens never cross a client-proxy call's turn boundary.
	/// </remarks>
	public CancellationToken CancellationToken { get; init; }

	/// <summary>Gets the serializer this step uses for its input and result. Defaults to <see cref="JsonPayloadSerializer.Default"/>.</summary>
	/// <remarks>
	/// <see cref="StepDispatcher"/> sets it to the engine's configured <see cref="IPayloadSerializer"/> (the one
	/// registered in dependency injection). <c>StepBase</c> reads it when the derived class did not pass a
	/// serializer to its constructor. Not required: a step run directly (e.g. in a unit test) gets the default JSON
	/// serializer, which is what a default deployment uses.
	/// </remarks>
	public IPayloadSerializer PayloadSerializer { get; init; } = JsonPayloadSerializer.Default;
}
