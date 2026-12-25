// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui;

/// <summary>
/// Stands in for the schedule routes: answers what a test sets and records the calls.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "Exposed by a protected property of the public test base.")]
public sealed class FakeWorkflowScheduleApiClient : IWorkflowScheduleApiClient
{
	/// <summary>Gets the calls made, one text for each.</summary>
	[SuppressMessage("Design", "CA1002:Do not expose generic lists", Justification = "Test-only fake; a test appends to and asserts against this list directly.")]
	public List<string> Calls { get; } = [];

	/// <summary>Gets or sets the answer of the list.</summary>
	public ApiResponse<WorkflowSchedulePageResponse> ListResponse { get; set; } = FakeWorkflowApiClient.Ok(new WorkflowSchedulePageResponse { Schedules = [] });

	/// <summary>Gets or sets the answer of a read of one schedule.</summary>
	public ApiResponse<WorkflowScheduleResponse> GetResponse { get; set; } = FakeWorkflowApiClient.NotFound<WorkflowScheduleResponse>();

	/// <summary>Gets or sets the answer of a create, an update, a pause and a resume.</summary>
	public ApiResponse<WorkflowScheduleResponse> WriteResponse { get; set; } = FakeWorkflowApiClient.Ok(Sample("nightly"));

	/// <summary>Gets or sets the answer of a delete.</summary>
	public ApiResponse<string> DeleteResponse { get; set; } = FakeWorkflowApiClient.Ok(string.Empty);

	/// <summary>Gets or sets the answer of a trigger.</summary>
	public ApiResponse<WorkflowScheduleStartResponse> TriggerResponse { get; set; }
		= FakeWorkflowApiClient.Ok(new WorkflowScheduleStartResponse { InstanceId = "nightly@manual", Status = "Created" });

	/// <summary>Gets or sets the answer of a backfill.</summary>
	public ApiResponse<WorkflowScheduleBackfillResponse> BackfillResponse { get; set; }
		= FakeWorkflowApiClient.Ok(new WorkflowScheduleBackfillResponse { Starts = [] });

	/// <summary>Gets or sets the answer of both previews.</summary>
	public ApiResponse<WorkflowSchedulePreviewResponse> PreviewResponse { get; set; }
		= FakeWorkflowApiClient.Ok(new WorkflowSchedulePreviewResponse { DueTimes = [] });

	/// <summary>Gets the request ids of the triggers, in order.</summary>
	[SuppressMessage("Design", "CA1002:Do not expose generic lists", Justification = "Test-only fake; a test asserts against this list directly.")]
	public List<string?> TriggerRequestIds { get; } = [];

	/// <summary>Gets the last backfill request.</summary>
	public BackfillWorkflowScheduleRequest? LastBackfill { get; private set; }

	/// <summary>Gets the last definition that was created, updated or previewed.</summary>
	public WorkflowScheduleDefinitionModel? LastDefinition { get; private set; }

	/// <summary>Gets the last update request.</summary>
	public UpdateWorkflowScheduleRequest? LastUpdate { get; private set; }

	/// <summary>Builds a schedule as the API answers it.</summary>
	public static WorkflowScheduleResponse Sample(string id) => new()
	{
		Definition = new WorkflowScheduleDefinitionModel { Id = id, WorkflowName = "Report", Cron = "0 2 * * *" },
		Revision = 3,
		NextDueAt = new DateTime(2026, 12, 26, 2, 0, 0, DateTimeKind.Utc),
		CreatedAt = new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc),
		CreatedBy = "ada",
		UpdatedAt = new DateTime(2026, 12, 2, 8, 0, 0, DateTimeKind.Utc),
		UpdatedBy = "grace",
	};

	/// <inheritdoc/>
	public Task<ApiResponse<WorkflowSchedulePageResponse>> ListSchedulesAsync(string taskHub, string? name = null, int? pageSize = null, string? continuationToken = null, CancellationToken cancellationToken = default)
		=> Answer($"list:{taskHub}:{continuationToken}", ListResponse);

	/// <inheritdoc/>
	public Task<ApiResponse<WorkflowScheduleResponse>> CreateScheduleAsync(string taskHub, WorkflowScheduleDefinitionModel definition, CancellationToken cancellationToken = default)
	{
		LastDefinition = definition;
		return Answer($"create:{taskHub}", WriteResponse);
	}

	/// <inheritdoc/>
	public Task<ApiResponse<WorkflowScheduleResponse>> GetScheduleAsync(string taskHub, string scheduleId, CancellationToken cancellationToken = default)
		=> Answer($"get:{taskHub}:{scheduleId}", GetResponse);

	/// <inheritdoc/>
	public Task<ApiResponse<WorkflowScheduleResponse>> UpdateScheduleAsync(string taskHub, string scheduleId, UpdateWorkflowScheduleRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		LastUpdate = request;
		LastDefinition = request.Definition;
		return Answer($"update:{taskHub}:{scheduleId}", WriteResponse);
	}

	/// <inheritdoc/>
	public Task<ApiResponse<string>> DeleteScheduleAsync(string taskHub, string scheduleId, CancellationToken cancellationToken = default)
		=> Answer($"delete:{taskHub}:{scheduleId}", DeleteResponse);

	/// <inheritdoc/>
	public Task<ApiResponse<WorkflowScheduleResponse>> PauseScheduleAsync(string taskHub, string scheduleId, CancellationToken cancellationToken = default)
		=> Answer($"pause:{taskHub}:{scheduleId}", WriteResponse);

	/// <inheritdoc/>
	public Task<ApiResponse<WorkflowScheduleResponse>> ResumeScheduleAsync(string taskHub, string scheduleId, CancellationToken cancellationToken = default)
		=> Answer($"resume:{taskHub}:{scheduleId}", WriteResponse);

	/// <inheritdoc/>
	public Task<ApiResponse<WorkflowScheduleStartResponse>> TriggerScheduleAsync(string taskHub, string scheduleId, TriggerWorkflowScheduleRequest? request = null, CancellationToken cancellationToken = default)
	{
		TriggerRequestIds.Add(request?.RequestId);
		return Answer($"trigger:{taskHub}:{scheduleId}", TriggerResponse);
	}

	/// <inheritdoc/>
	public Task<ApiResponse<WorkflowScheduleBackfillResponse>> BackfillScheduleAsync(string taskHub, string scheduleId, BackfillWorkflowScheduleRequest request, CancellationToken cancellationToken = default)
	{
		LastBackfill = request;
		return Answer($"backfill:{taskHub}:{scheduleId}", BackfillResponse);
	}

	/// <inheritdoc/>
	public Task<ApiResponse<WorkflowSchedulePreviewResponse>> PreviewScheduleAsync(string taskHub, string scheduleId, int count, CancellationToken cancellationToken = default)
		=> Answer($"preview:{taskHub}:{scheduleId}", PreviewResponse);

	/// <inheritdoc/>
	public Task<ApiResponse<WorkflowSchedulePreviewResponse>> PreviewScheduleDefinitionAsync(string taskHub, PreviewWorkflowScheduleRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		LastDefinition = request.Definition;
		return Answer($"preview-definition:{taskHub}", PreviewResponse);
	}

	private Task<T> Answer<T>(string call, T answer)
	{
		Calls.Add(call);
		return Task.FromResult(answer);
	}
}
