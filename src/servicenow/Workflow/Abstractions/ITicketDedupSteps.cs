// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Workflow;

/// <summary>
/// Provides the contract of the ticket-dedup steps, which work with any ITSM product.
/// </summary>
/// <remarks>
/// <para>
/// The ticket-dedup workflow reaches the ITSM product only through this interface. A product implements it by deriving from the abstract base class of the
/// contract (which does the product-independent work: validating, comparing tickets, grouping duplicates, and projecting the requested fields) and supplying the
/// product-specific parts, then registering the implementation on the worker with the extension method of its implementation project.
/// </para>
/// <para>
/// Each method takes one request and returns one result, and a request is serialized into the workflow history. The <see cref="CancellationToken"/> of every method
/// observes a lost lease, the step timeout or a worker shutdown, cooperatively; the implementation passes it on to the ITSM product. An <see cref="OperationCanceledException"/> is a
/// cancellation only while that token is cancelled: a timeout of the product's own call is a failure. The find step only reads, so a workflow may
/// retry it. The resolve step changes tickets and must not be retried.
/// </para>
/// </remarks>
public interface ITicketDedupSteps
{
	/// <summary>
	/// Reads the tickets of the assignment groups and finds the duplicates among them.
	/// </summary>
	/// <param name="request">The groups, the filter, the comparison rule, and the options.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns the duplicates by primary, a summary for each group, and whether the find was partial.
	/// </returns>
	[Step(Name = ServiceNowWorkflowConstants.STEP_TICKET_FIND_DUPLICATES_NAME, Version = ServiceNowWorkflowConstants.STEP_TICKET_FIND_DUPLICATES_VERSION)]
	Task<TicketDuplicateFindResultV1> FindDuplicatesV1Async(TicketDuplicateFindRequestV1 request, CancellationToken cancellationToken = default);

	/// <summary>
	/// Resolves a batch of duplicate tickets.
	/// </summary>
	/// <param name="request">The duplicates, each with its primary, and what to set on them.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns one outcome for each duplicate. A ticket that cannot be updated is reported in its outcome and does not stop the batch.
	/// </returns>
	[Step(Name = ServiceNowWorkflowConstants.STEP_TICKET_RESOLVE_DUPLICATES_NAME, Version = ServiceNowWorkflowConstants.STEP_TICKET_RESOLVE_DUPLICATES_VERSION)]
	Task<TicketDuplicateResolveResultV1> ResolveDuplicatesV1Async(TicketDuplicateResolveRequestV1 request, CancellationToken cancellationToken = default);
}
