// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Client;

public partial interface IWorkflowApiClient
{
	/// <summary>Starts a workflow instance.</summary>
	/// <param name="taskHub">The task hub to start it in.</param>
	/// <param name="request">What to start.</param>
	/// <param name="cancellationToken">A token to observe while starting.</param>
	/// <returns>A task completing with the new instance's identity, or <c>409</c> when the id is taken.</returns>
	[Post("/v1/api/{taskHub}/workflows")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<StartWorkflowResponse>> StartWorkflowAsync(string taskHub, [Body] StartWorkflowRequest request, CancellationToken cancellationToken = default);

	/// <summary>Requests termination of a workflow instance.</summary>
	/// <param name="taskHub">The task hub holding the instance.</param>
	/// <param name="instanceId">The instance to terminate.</param>
	/// <param name="request">The reason, recorded in history.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task completing with <c>202</c> once the request is queued.</returns>
	/// <remarks>Accepted, not applied: the instance may still be mid-turn when this returns.</remarks>
	[Post("/v1/api/{taskHub}/workflows/{instanceId}/terminate")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<string>> TerminateWorkflowAsync(string taskHub, string instanceId, [Body] ControlRequest request, CancellationToken cancellationToken = default);

	/// <summary>Suspends a running workflow instance.</summary>
	/// <param name="taskHub">The task hub holding the instance.</param>
	/// <param name="instanceId">The instance to suspend.</param>
	/// <param name="request">The reason, recorded in history.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task completing with <c>202</c> once the request is queued.</returns>
	[Post("/v1/api/{taskHub}/workflows/{instanceId}/suspend")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<string>> SuspendWorkflowAsync(string taskHub, string instanceId, [Body] ControlRequest request, CancellationToken cancellationToken = default);

	/// <summary>Resumes a suspended workflow instance.</summary>
	/// <param name="taskHub">The task hub holding the instance.</param>
	/// <param name="instanceId">The instance to resume.</param>
	/// <param name="request">The reason, recorded in history.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task completing with <c>202</c> once the request is queued.</returns>
	[Post("/v1/api/{taskHub}/workflows/{instanceId}/resume")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<string>> ResumeWorkflowAsync(string taskHub, string instanceId, [Body] ControlRequest request, CancellationToken cancellationToken = default);

	/// <summary>Rewinds a failed workflow instance so it can be retried.</summary>
	/// <param name="taskHub">The task hub holding the instance.</param>
	/// <param name="instanceId">The instance to rewind.</param>
	/// <param name="request">The reason, recorded in the new execution's history.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task completing with <c>202</c> once the request is queued.</returns>
	/// <remarks>Takes effect only on an instance that is not running.</remarks>
	[Post("/v1/api/{taskHub}/workflows/{instanceId}/rewind")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<string>> RewindWorkflowAsync(string taskHub, string instanceId, [Body] ControlRequest request, CancellationToken cancellationToken = default);

	/// <summary>Reports what running a finished execution again from one of its tasks would do, without doing it.</summary>
	/// <param name="taskHub">The task hub holding the instance.</param>
	/// <param name="instanceId">The finished instance.</param>
	/// <param name="expectedExecutionId">The execution the task was picked in.</param>
	/// <param name="sequenceNumber">The <see cref="WorkflowHistoryEventResponse.SequenceNumber"/> of the record that scheduled the picked task.</param>
	/// <param name="cancellationToken">A token to observe while reading.</param>
	/// <returns>
	/// A task completing with what would happen, or with the response <see cref="RerunWorkflowAsync"/> would be refused
	/// with: <c>404</c>, <c>409</c> or <c>501</c>.
	/// </returns>
	/// <remarks>
	/// Read from the persisted history: what reached the instance after it finished is not seen, and the worker, which
	/// also replays the history with the registered workflow, may still refuse. Needs both
	/// <see cref="WorkflowApiPolicyNames.WORKFLOWS_READ"/> and <see cref="WorkflowApiPolicyNames.WORKFLOWS_CONTROL"/>,
	/// where <see cref="RerunWorkflowAsync"/> needs the second only.
	/// </remarks>
	[Get("/v1/api/{taskHub}/workflows/{instanceId}/rerun/preview")]
	Task<ApiResponse<RerunPreviewResponse>> PreviewRerunWorkflowAsync(
		string taskHub,
		string instanceId,
		[Query] string expectedExecutionId,
		[Query] long sequenceNumber,
		CancellationToken cancellationToken = default);

	/// <summary>Asks for a finished execution to be run again from one of its tasks, in a new execution.</summary>
	/// <param name="taskHub">The task hub holding the instance.</param>
	/// <param name="instanceId">The finished instance.</param>
	/// <param name="request">The picked task, the execution it was picked in, and the reason.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>
	/// A task completing with <c>202</c> once the request is queued; <c>404</c> for an unknown instance; <c>400</c> without
	/// an execution id; <c>409</c> when the instance is not completed, failed or terminated, has moved on from the
	/// execution, or the task cannot be run again; or <c>501</c> when the deployment cannot run an execution again.
	/// </returns>
	/// <remarks>
	/// The picked task and everything recorded in a later turn run again, side effects included. Accepted, not applied:
	/// the worker may still refuse, which it only logs. A <c>409</c> or <c>501</c> problem names the reason in its
	/// <c>refusal</c> member when there is one. Offer this only where <see cref="EntrypointResponse.Features"/> reports
	/// <see cref="WorkflowApiFeatureNames.WORKFLOW_RERUN"/>.
	/// </remarks>
	[Post("/v1/api/{taskHub}/workflows/{instanceId}/rerun")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<string>> RerunWorkflowAsync(string taskHub, string instanceId, [Body] RerunWorkflowRequest request, CancellationToken cancellationToken = default);

	/// <summary>Requests termination of several workflow instances.</summary>
	/// <param name="taskHub">The task hub holding the instances.</param>
	/// <param name="request">The instances and the reason, recorded in each one's history.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task completing with one outcome per id, or a <c>400</c> response for no ids or more than 100.</returns>
	/// <remarks>
	/// An <c>Accepted</c> outcome means queued, not applied. Waits for the long request timeout
	/// (<see cref="WorkflowApiClientOptions.LongRequestTimeout"/>): the API reads and queues the instances one after the other, up to 100.
	/// </remarks>
	[Post("/v1/api/{taskHub}/workflows/terminate")]
	[Headers("Content-Type: application/json", WorkflowApiTimeoutHandler.LONG_REQUEST_MARKER)]
	Task<ApiResponse<BulkControlResponse>> TerminateWorkflowsAsync(string taskHub, [Body] BulkControlRequest request, CancellationToken cancellationToken = default);

	/// <summary>Suspends several running workflow instances.</summary>
	/// <param name="taskHub">The task hub holding the instances.</param>
	/// <param name="request">The instances and the reason, recorded in each one's history.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task completing with one outcome per id, or a <c>400</c> response for no ids or more than 100.</returns>
	/// <remarks>
	/// An <c>Accepted</c> outcome means queued, not applied. Waits for the long request timeout
	/// (<see cref="WorkflowApiClientOptions.LongRequestTimeout"/>): the API reads and queues the instances one after the other, up to 100.
	/// </remarks>
	[Post("/v1/api/{taskHub}/workflows/suspend")]
	[Headers("Content-Type: application/json", WorkflowApiTimeoutHandler.LONG_REQUEST_MARKER)]
	Task<ApiResponse<BulkControlResponse>> SuspendWorkflowsAsync(string taskHub, [Body] BulkControlRequest request, CancellationToken cancellationToken = default);

	/// <summary>Resumes several suspended workflow instances.</summary>
	/// <param name="taskHub">The task hub holding the instances.</param>
	/// <param name="request">The instances and the reason, recorded in each one's history.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task completing with one outcome per id, or a <c>400</c> response for no ids or more than 100.</returns>
	/// <remarks>
	/// An <c>Accepted</c> outcome means queued, not applied. Waits for the long request timeout
	/// (<see cref="WorkflowApiClientOptions.LongRequestTimeout"/>): the API reads and queues the instances one after the other, up to 100.
	/// </remarks>
	[Post("/v1/api/{taskHub}/workflows/resume")]
	[Headers("Content-Type: application/json", WorkflowApiTimeoutHandler.LONG_REQUEST_MARKER)]
	Task<ApiResponse<BulkControlResponse>> ResumeWorkflowsAsync(string taskHub, [Body] BulkControlRequest request, CancellationToken cancellationToken = default);

	/// <summary>Starts a new instance with a finished instance's name, version, input, tags and visibility.</summary>
	/// <param name="taskHub">The task hub holding the instance.</param>
	/// <param name="instanceId">The finished instance to run again. It is not changed.</param>
	/// <param name="request">The new instance's id and, optionally, another input.</param>
	/// <param name="cancellationToken">A token to observe while starting.</param>
	/// <returns>
	/// A task completing with the new instance's identity; <c>404</c> for an unknown instance; <c>400</c> for an input
	/// without <see cref="RestartWorkflowRequest.OverrideInput"/> or an unusable new id; or <c>409</c> when the instance
	/// has not finished, is a sub-workflow or an entity, has no recorded input to reuse, or the new id is taken.
	/// </returns>
	/// <remarks>
	/// The caller needs both <see cref="WorkflowApiPolicyNames.WORKFLOWS_CREATE"/> and
	/// <see cref="WorkflowApiPolicyNames.WORKFLOWS_CONTROL"/>. A deadline and a deferred start are not carried over.
	/// </remarks>
	[Post("/v1/api/{taskHub}/workflows/{instanceId}/restart")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<StartWorkflowResponse>> RestartWorkflowAsync(
		string taskHub,
		string instanceId,
		[Body] RestartWorkflowRequest request,
		CancellationToken cancellationToken = default);

	/// <summary>Raises an external event into a workflow instance.</summary>
	/// <param name="taskHub">The task hub holding the instance.</param>
	/// <param name="instanceId">The instance to raise the event into.</param>
	/// <param name="eventName">The event name the workflow is waiting on.</param>
	/// <param name="input">The event payload, forwarded byte-exact.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task completing with <c>202</c> once the event is queued, or with <c>409</c>, sending nothing, for an entity id.</returns>
	/// <remarks>
	/// Does not require anyone to be waiting. An event raised early is buffered until the workflow reaches its
	/// await; one raised for a name nothing waits on is recorded and never consumed. Neither is an error.
	/// <para>
	/// An id in <c>@name@key</c> form addresses a durable entity, and the API answers it <c>409</c>: an event raised at an
	/// entity would create it and choose its operation, which the signal policy guards, and this route has the
	/// raise-event policy only. Use <see cref="SignalEntityAsync"/>. An event raised at a workflow nobody has started is
	/// accepted, and is not delivered to an instance started under that id later if it was already due by then.
	/// </para>
	/// </remarks>
	[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1030:Use events where appropriate",
		Justification = "This raises a durable workflow event over HTTP; a CLR event is not a substitute for a queued message.")]
	[Post("/v1/api/{taskHub}/workflows/{instanceId}/raiseEvent/{eventName}")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<string>> RaiseWorkflowEventAsync(
		string taskHub,
		string instanceId,
		string eventName,
		[Body] JsonElement? input,
		CancellationToken cancellationToken = default);

	/// <summary>Purges a single workflow instance and its history.</summary>
	/// <param name="taskHub">The task hub holding the instance.</param>
	/// <param name="instanceId">The instance to purge.</param>
	/// <param name="cancellationToken">A token to observe while purging.</param>
	/// <returns>A task completing with what was deleted, <c>404</c> if absent, or <c>409</c> if it is not terminal.</returns>
	/// <remarks>Unrecoverable. A non-terminal instance is spared, not deleted — terminate it first.</remarks>
	[Delete("/v1/api/{taskHub}/workflows/{instanceId}")]
	Task<ApiResponse<PurgeResponse>> PurgeWorkflowAsync(string taskHub, string instanceId, CancellationToken cancellationToken = default);

	/// <summary>Purges every workflow instance matching a filter, with its history.</summary>
	/// <param name="taskHub">The task hub to purge within.</param>
	/// <param name="request">Which instances to delete.</param>
	/// <param name="cancellationToken">A token to observe while purging.</param>
	/// <returns>
	/// A task completing with how many instances were deleted, or a <c>400</c> response when the statuses are empty or not
	/// all terminal, or the limit is negative.
	/// </returns>
	/// <remarks>
	/// Unrecoverable. Waits for the long request timeout (<see cref="WorkflowApiClientOptions.LongRequestTimeout"/>): one
	/// call deletes every match, up to the request's limit, from every live partition.
	/// </remarks>
	[Post("/v1/api/{taskHub}/workflows/purge")]
	[Headers("Content-Type: application/json", WorkflowApiTimeoutHandler.LONG_REQUEST_MARKER)]
	Task<ApiResponse<PurgeResponse>> PurgeWorkflowsAsync(
		string taskHub,
		[Body] PurgeWorkflowsRequest request,
		CancellationToken cancellationToken = default);
}
