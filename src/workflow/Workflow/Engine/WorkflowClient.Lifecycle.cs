// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

public sealed partial class WorkflowClient
{
	/// <summary>Terminates a running instance.</summary>
	/// <param name="instanceId">The instance to terminate.</param>
	/// <param name="reason">Why it is being terminated, recorded in the instance's history.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task that completes once the terminate message is durably queued.</returns>
	/// <exception cref="ArgumentException"><paramref name="instanceId"/> is <see langword="null"/>, empty, or white space.</exception>
	/// <remarks>
	/// Asynchronous: the message is queued here and applied when the instance is next dispatched, so a completed
	/// task means the request was accepted, not that the workflow has stopped. Steps already in flight run to
	/// completion.
	/// </remarks>
	public async Task TerminateAsync(string instanceId, string reason, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);

		await SendToInstanceAsync(instanceId, new ExecutionTerminatedRecord { EventId = -1, Input = reason }, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Suspends a running instance, holding its messages until it is resumed.</summary>
	/// <param name="instanceId">The instance to suspend.</param>
	/// <param name="reason">Why it is being suspended, recorded in history.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task that completes once the suspend message is durably queued.</returns>
	/// <exception cref="ArgumentException"><paramref name="instanceId"/> is <see langword="null"/>, empty, or white space.</exception>
	/// <remarks>
	/// Asynchronous, like <see cref="TerminateAsync"/>: a completed task means the request was accepted, not that
	/// the instance has stopped. Messages arriving while suspended are held rather than dropped — the replay
	/// executor defers everything except resume and terminate, which is what makes a suspension recoverable.
	/// </remarks>
	public async Task SuspendAsync(string instanceId, string reason, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);

		await SendToInstanceAsync(instanceId, new ExecutionSuspendedRecord { EventId = -1, Reason = reason }, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Resumes a suspended instance, releasing the messages held while it was suspended.</summary>
	/// <param name="instanceId">The instance to resume.</param>
	/// <param name="reason">Why it is being resumed, recorded in history.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task that completes once the resume message is durably queued.</returns>
	/// <exception cref="ArgumentException"><paramref name="instanceId"/> is <see langword="null"/>, empty, or white space.</exception>
	/// <remarks>Resuming an instance that was never suspended is consumed and does nothing, rather than failing.</remarks>
	public async Task ResumeAsync(string instanceId, string reason, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);

		await SendToInstanceAsync(instanceId, new ExecutionResumedRecord { EventId = -1, Reason = reason }, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Raises an external event into a running instance.</summary>
	/// <param name="instanceId">The instance to raise the event into.</param>
	/// <param name="eventName">The event name the workflow is waiting on.</param>
	/// <param name="input">The event payload, serialized with this client's serializer.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task that completes once the event is durably queued.</returns>
	/// <exception cref="ArgumentException"><paramref name="instanceId"/> or <paramref name="eventName"/> is <see langword="null"/>, empty, or white space, or <paramref name="instanceId"/> breaks <see cref="InstanceIdRule"/> (the exception names <c>instanceId</c> and nothing is queued).</exception>
	/// <remarks>
	/// <strong>Fire-and-forget on the sending side.</strong> The receiving instance sees it two ways, in history
	/// order on its next turn: a <see cref="WorkflowBase{TInput, TResult}"/> always observes it through the
	/// synchronous <c>OnEvent</c>/<c>HandleExternalEvent</c> callback, and independently, the oldest outstanding
	/// <see cref="WorkflowRunContext.ReceiveEvent{T}"/> call for this name (if any) consumes it — or, if none is
	/// waiting yet, it is buffered until one calls <see cref="WorkflowRunContext.ReceiveEvent{T}"/> for this name.
	/// An event nothing ever calls <see cref="WorkflowRunContext.ReceiveEvent{T}"/> for is not an error — the
	/// sender cannot know what the workflow does with events, which is the whole reason they exist — but it does
	/// sit in that buffer for the life of the execution unless the workflow eventually drains it.
	/// <para>
	/// The trace context is captured here so the workflow's handling of the event links back to whoever raised it,
	/// matching what <see cref="RewindAsync"/> does. Without it a raised event begins a fresh, unattached trace.
	/// </para>
	/// <para>
	/// <strong>An id in <c>@name@key</c> form addresses a durable entity</strong>, and the event is then a signal, sent
	/// as <see cref="SignalEntityAsync"/> sends one: the message carries the instance row it needs, which the store writes
	/// only if the entity is absent, so the first event raised at an entity creates it rather than being dropped. An
	/// event creates nothing else. One raised at a workflow nobody has started waits in the store for an instance of that
	/// id, and starting one removes what was already due by then, so the event is lost rather than delivered, and
	/// cannot hold up the start.
	/// </para>
	/// </remarks>
	[SuppressMessage("Design", "CA1030:Use events where appropriate",
		Justification = "This raises a durable workflow event into a remote instance through the store; a CLR event is not a substitute for a queued message.")]
	public async Task RaiseEventAsync(string instanceId, string eventName, object? input, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
		InstanceIdRule.ThrowIfInvalid(instanceId, nameof(instanceId));
		ArgumentException.ThrowIfNullOrWhiteSpace(eventName);

		WorkflowInstanceBootstrap? bootstrap = EntityInstanceId.TryParse(instanceId, out string? entityName, out _)
			? CreateEntityBootstrap(entityName)
			: null;

		(string? traceParent, string? traceState) = EngineTracing.CaptureCurrent();
		await SendToInstanceAsync(
			instanceId,
			new EventRaisedRecord
			{
				EventId = -1,
				Name = eventName,
				Input = SerializeInput(input),
				TraceParent = traceParent,
				TraceState = traceState,
			},
			bootstrap,
			cancellationToken).ConfigureAwait(false);
	}
}
