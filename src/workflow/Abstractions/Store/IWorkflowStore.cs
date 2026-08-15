// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// The complete contract between the workflow engine and durable storage.
/// </summary>
/// <remarks>
/// One interface a provider implements to make the engine run on a new backing system. Composed from the
/// state/transport split plus lifecycle, with the three genuinely atomic operations declared here
/// because each spans both halves and cannot be expressed by either alone.
/// <para>
/// <strong>The payload boundary.</strong> Anything the store only ever writes and reads back verbatim crosses
/// this interface as an opaque envelope — history events, queued messages — so a provider never depends on the
/// engine's serializer. Anything the store reads <em>inside</em> crosses as a live model type:
/// <see cref="WorkflowSnapshot"/> is indexed, filtered and paginated by providers, and
/// <see cref="WorkflowStatus"/> maps onto a native enum. The mix is the rule, not an inconsistency left over
/// from something.
/// </para>
/// <para>
/// This is a <em>framework</em> SPI defined in Core and implemented by Infrastructure — the shape
/// <c>ILogger</c> and <c>IDistributedCache</c> take — rather than the domain plug-in pattern where contracts
/// live in Domain Abstractions. The deviation is deliberate; what the split actually
/// guaranteed, that a second provider is addable without touching anything above it, still holds, since swapping
/// providers remains one dependency-injection registration.
/// </para>
/// <para>
/// Providers translate their own driver failures into
/// <see cref="Exceptions.WorkflowStoreException"/> and its subclasses, so nothing above this boundary catches a
/// storage-specific exception type.
/// </para>
/// </remarks>
public interface IWorkflowStore : IWorkflowStateStore, IWorkflowMessageTransport, IWorkflowStoreLifecycle
{
	/// <summary>Atomically applies everything one dispatched batch changed.</summary>
	/// <param name="checkpoint">The history to append, messages to consume and enqueue, and state to publish.</param>
	/// <param name="cancellationToken">A token to observe while checkpointing.</param>
	/// <returns>A task that completes once the whole checkpoint is durable.</returns>
	/// <exception cref="Exceptions.LeaseLostException">The claim's lease had already expired or been reassigned, so nothing was applied.</exception>
	/// <exception cref="Exceptions.WorkflowStoreException">The underlying store call failed.</exception>
	/// <remarks>
	/// All-or-nothing. A partially applied checkpoint either repeats work already done or loses work already
	/// acknowledged — see <see cref="WorkflowStoreCheckpoint"/> for what has to commit together and why.
	/// <para>
	/// <strong>The lease check must be evaluated before any other effect is applied.</strong> Idempotent history
	/// insert only protects an exact replay of the same worker's own checkpoint; it does nothing about a racing
	/// checkpoint from a worker whose lease has already been reassigned. Fencing after the first write has
	/// already corrupted the execution by the time it rejects.
	/// </para>
	/// </remarks>
	Task CheckpointWorkflowAsync(WorkflowStoreCheckpoint checkpoint, CancellationToken cancellationToken = default);

	/// <summary>Atomically records a step's response and consumes the claim that produced it.</summary>
	/// <param name="completion">The response to enqueue and the claim to consume.</param>
	/// <param name="cancellationToken">A token to observe while completing.</param>
	/// <returns>A task that completes once both halves are durable.</returns>
	/// <exception cref="Exceptions.LeaseLostException">The claim's lease had already expired or been reassigned, so nothing was applied.</exception>
	/// <exception cref="Exceptions.WorkflowStoreException">The underlying store call failed.</exception>
	Task CompleteStepAsync(StepCompletion completion, CancellationToken cancellationToken = default);

	/// <summary>Atomically creates a workflow instance and enqueues the message that starts it.</summary>
	/// <param name="request">The instance to create and its start message.</param>
	/// <param name="cancellationToken">A token to observe while creating.</param>
	/// <returns>A task that completes once the instance exists and its start message is queued.</returns>
	/// <exception cref="Exceptions.WorkflowInstanceAlreadyExistsException">An instance with that id already exists in one of the request's dedupe statuses.</exception>
	/// <exception cref="Exceptions.WorkflowStoreException">The underlying store call failed.</exception>
	/// <remarks>
	/// A message sent to the id while no instance had it must not reach the new instance if it was already due when the
	/// instance was created, or, for a deferred start, due no later than the start: it would be delivered ahead of the
	/// start message, and a new instance is meant to open with its start. So the store drops such a message when it
	/// creates the instance, and the new instance's first claim holds its start message alone. A message that falls due
	/// later is kept and delivered after the start message. Replacing an existing instance
	/// (<see cref="CreateWorkflowRequest.DedupeStatuses"/>) drops every message the replaced one had. A message that
	/// commits only after the instance was created, from a sender that began before it, can still be claimed ahead of the
	/// start message: the engine copes with that by applying the start message first.
	/// </remarks>
	Task CreateWorkflowAsync(CreateWorkflowRequest request, CancellationToken cancellationToken = default);
}
