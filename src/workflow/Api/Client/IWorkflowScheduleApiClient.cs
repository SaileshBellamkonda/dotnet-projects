// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Client;

/// <summary>
/// Defines the HTTP client interface for the workflow REST API's schedule routes: managing the schedules that start
/// workflows.
/// </summary>
/// <remarks>
/// <strong>Separate from <see cref="IWorkflowApiClient"/> because the routes are opt-in.</strong> A host maps them only by
/// choosing to (<c>MapWorkflowScheduleApi</c>); read <see cref="WorkflowApiFeatureNames.SCHEDULES"/> in
/// <see cref="EntrypointResponse.Features"/> before offering them. Where they are not mapped, every operation answers
/// <c>404</c>, as an unknown hub does.
/// <para>
/// Every method returns <see cref="ApiResponse{T}"/> for the same reason <see cref="IWorkflowApiClient"/> does, and
/// answers <c>501</c> where the hub's store keeps no schedules. Reading and previewing need the
/// <see cref="WorkflowApiPolicyNames.SCHEDULES_READ"/> scope; everything else needs
/// <see cref="WorkflowApiPolicyNames.SCHEDULES_MANAGE"/>.
/// </para>
/// </remarks>
[Headers("Accept: application/json")]
public interface IWorkflowScheduleApiClient
{
	/// <summary>Lists schedules, ordered by id.</summary>
	/// <param name="taskHub">The task hub of the schedule.</param>
	/// <param name="name">Restricts results to the schedules of workflow names that match; omit for all.</param>
	/// <param name="pageSize">Rows per page. The server clamps this.</param>
	/// <param name="continuationToken">The token from a prior page, or <see langword="null"/> for the first.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task completing with one page, or <c>400</c> for a token the server did not issue.</returns>
	[Get("/v1/api/{taskHub}/schedules")]
	Task<ApiResponse<WorkflowSchedulePageResponse>> ListSchedulesAsync(string taskHub, [Query] string? name = null, [Query] int? pageSize = null, [Query] string? continuationToken = null, CancellationToken cancellationToken = default);

	/// <summary>Creates a schedule.</summary>
	/// <param name="taskHub">The task hub of the schedule.</param>
	/// <param name="definition">What the schedule starts and when.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task completing with <c>201</c> and the schedule; <c>400</c> for a definition that breaks a rule; or <c>409</c> when the id is taken or the hub holds its limit of schedules.</returns>
	[Post("/v1/api/{taskHub}/schedules")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<WorkflowScheduleResponse>> CreateScheduleAsync(string taskHub, [Body] WorkflowScheduleDefinitionModel definition, CancellationToken cancellationToken = default);

	/// <summary>Reads one schedule.</summary>
	/// <param name="taskHub">The task hub of the schedule.</param>
	/// <param name="scheduleId">The id of the schedule.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task completing with the schedule, or <c>404</c> when there is none the caller may see.</returns>
	[Get("/v1/api/{taskHub}/schedules/{scheduleId}")]
	Task<ApiResponse<WorkflowScheduleResponse>> GetScheduleAsync(string taskHub, string scheduleId, CancellationToken cancellationToken = default);

	/// <summary>Replaces the definition of a schedule.</summary>
	/// <param name="taskHub">The task hub of the schedule.</param>
	/// <param name="scheduleId">The id of the schedule.</param>
	/// <param name="request">The new definition and the revision it was read at.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task completing with the changed schedule; <c>400</c> for a definition that breaks a rule or names another id; <c>409</c> when the schedule is at another revision; or <c>404</c> when there is none the caller may see.</returns>
	[Put("/v1/api/{taskHub}/schedules/{scheduleId}")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<WorkflowScheduleResponse>> UpdateScheduleAsync(string taskHub, string scheduleId, [Body] UpdateWorkflowScheduleRequest request, CancellationToken cancellationToken = default);

	/// <summary>Deletes a schedule. The instances it started are left alone.</summary>
	/// <param name="taskHub">The task hub of the schedule.</param>
	/// <param name="scheduleId">The id of the schedule.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task completing with <c>204</c>; <c>409</c> when it was changed in the meantime; or <c>404</c> when there is none the caller may see.</returns>
	[Delete("/v1/api/{taskHub}/schedules/{scheduleId}")]
	Task<ApiResponse<string>> DeleteScheduleAsync(string taskHub, string scheduleId, CancellationToken cancellationToken = default);

	/// <summary>Pauses a schedule.</summary>
	/// <param name="taskHub">The task hub of the schedule.</param>
	/// <param name="scheduleId">The id of the schedule.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task completing with the paused schedule; <c>409</c> when it was changed in the meantime; or <c>404</c> when there is none the caller may see.</returns>
	/// <remarks>Nothing that falls due during a pause is caught up.</remarks>
	[Post("/v1/api/{taskHub}/schedules/{scheduleId}/pause")]
	Task<ApiResponse<WorkflowScheduleResponse>> PauseScheduleAsync(string taskHub, string scheduleId, CancellationToken cancellationToken = default);

	/// <summary>Resumes a paused schedule.</summary>
	/// <param name="taskHub">The task hub of the schedule.</param>
	/// <param name="scheduleId">The id of the schedule.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task completing with the schedule; <c>409</c> when it was changed in the meantime; or <c>404</c> when there is none the caller may see.</returns>
	[Post("/v1/api/{taskHub}/schedules/{scheduleId}/resume")]
	Task<ApiResponse<WorkflowScheduleResponse>> ResumeScheduleAsync(string taskHub, string scheduleId, CancellationToken cancellationToken = default);

	/// <summary>Starts an instance of a schedule now, whatever its overlap policy and also while it is paused.</summary>
	/// <param name="taskHub">The task hub of the schedule.</param>
	/// <param name="scheduleId">The id of the schedule.</param>
	/// <param name="request">The id of the request, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task completing with the outcome; <c>400</c> for an unusable request id; <c>409</c> when another instance holds the id or the schedule was changed in the meantime; or <c>404</c> when there is none the caller may see.</returns>
	[Post("/v1/api/{taskHub}/schedules/{scheduleId}/trigger")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<WorkflowScheduleStartResponse>> TriggerScheduleAsync(string taskHub, string scheduleId, [Body] TriggerWorkflowScheduleRequest? request = null, CancellationToken cancellationToken = default);

	/// <summary>Starts the due times of a past range.</summary>
	/// <param name="taskHub">The task hub of the schedule.</param>
	/// <param name="scheduleId">The id of the schedule.</param>
	/// <param name="request">The range.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task completing with the outcomes; <c>400</c> for a range that ends after now or holds more than 100 due times; <c>409</c> when another instance holds the id of one, although the others were started, or when the schedule was changed in the meantime and nothing was started; or <c>404</c> when there is none the caller may see.</returns>
	[Post("/v1/api/{taskHub}/schedules/{scheduleId}/backfill")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<WorkflowScheduleBackfillResponse>> BackfillScheduleAsync(string taskHub, string scheduleId, [Body] BackfillWorkflowScheduleRequest request, CancellationToken cancellationToken = default);

	/// <summary>Gives the next due times of a stored schedule.</summary>
	/// <param name="taskHub">The task hub of the schedule.</param>
	/// <param name="scheduleId">The id of the schedule.</param>
	/// <param name="count">How many, from 1 to 100.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task completing with the due times; <c>400</c> for a count out of range; or <c>404</c> when there is none the caller may see.</returns>
	[Get("/v1/api/{taskHub}/schedules/{scheduleId}/preview")]
	Task<ApiResponse<WorkflowSchedulePreviewResponse>> PreviewScheduleAsync(string taskHub, string scheduleId, [Query] int count, CancellationToken cancellationToken = default);

	/// <summary>Gives the next due times of a definition without storing it.</summary>
	/// <param name="taskHub">The task hub of the schedule.</param>
	/// <param name="request">The definition and how many due times.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task completing with the due times, or <c>400</c> for a definition that breaks a rule or a count out of range.</returns>
	[Post("/v1/api/{taskHub}/schedules/preview")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<WorkflowSchedulePreviewResponse>> PreviewScheduleDefinitionAsync(string taskHub, [Body] PreviewWorkflowScheduleRequest request, CancellationToken cancellationToken = default);
}
