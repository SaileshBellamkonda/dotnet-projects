// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.Approvals;

/// <summary>Answers every <see cref="IWorkflowApprovalApiClient"/> call with a settable response and records the call.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "Exposed through a protected property on the public ApprovalsUiTestContext base class.")]
public sealed class FakeWorkflowApprovalApiClient : IWorkflowApprovalApiClient
{
	/// <summary>Gets the calls made, as <c>operation:taskHub:argument</c>.</summary>
	[SuppressMessage("Design", "CA1002:Do not expose generic lists", Justification = "Test-only fake; a test asserts against this list directly.")]
	public List<string> Calls { get; } = [];

	/// <summary>Gets or sets the response <see cref="ListApprovalsAsync"/> returns.</summary>
	public ApiResponse<WorkflowApprovalPageResponse> ListResponse { get; set; } = Page();

	/// <summary>Gets or sets the response <see cref="GetApprovalAsync"/> returns.</summary>
	public ApiResponse<WorkflowApprovalResponse> GetResponse { get; set; } = Respond<WorkflowApprovalResponse>(HttpStatusCode.NotFound);

	/// <summary>Gets or sets the response <see cref="DecideApprovalAsync"/> returns.</summary>
	public ApiResponse<string> DecideResponse { get; set; } = Respond(HttpStatusCode.Accepted, string.Empty);

	/// <summary>Gets the request of the last decision, or <see langword="null"/> before the first.</summary>
	/// <summary>Gets or sets an answer the decision calls wait for instead of <see cref="DecideResponse"/>.</summary>
	public Task<ApiResponse<string>>? DecidePending { get; set; }

	public DecideApprovalRequest? LastDecision { get; private set; }

	/// <summary>Gets the statuses the last list asked for.</summary>
	public IReadOnlyList<string>? LastStatuses { get; private set; }

	/// <summary>Gets the groups the last list asked for.</summary>
	public IReadOnlyList<string>? LastGroupNames { get; private set; }

	/// <summary>Gets the instance the last list asked for.</summary>
	public string? LastInstanceId { get; private set; }

	/// <summary>Gets the continuation token of the last list.</summary>
	public string? LastContinuationToken { get; private set; }

	/// <summary>Builds one approval, pending and far from its expiry unless changed.</summary>
	/// <param name="approvalId">The id.</param>
	/// <param name="status">The published name of the status.</param>
	/// <returns>The approval.</returns>
	public static WorkflowApprovalResponse Approval(string approvalId = "a-1", string status = "Pending") => new()
	{
		ApprovalId = approvalId,
		InstanceId = "order-42",
		ExecutionId = "e1",
		TaskScheduledId = 0,
		GroupName = "finance",
		Description = "Pay invoice 42?",
		RequestedAt = new DateTimeOffset(2026, 1, 2, 3, 0, 0, TimeSpan.Zero),
		ExpiresAt = new DateTimeOffset(2999, 1, 3, 3, 0, 0, TimeSpan.Zero),
		Status = status,
	};

	/// <summary>Builds a page of approvals.</summary>
	/// <param name="approvals">The approvals.</param>
	/// <returns>The response.</returns>
	public static ApiResponse<WorkflowApprovalPageResponse> Page(params WorkflowApprovalResponse[] approvals)
		=> Respond(HttpStatusCode.OK, new WorkflowApprovalPageResponse { Approvals = approvals });

	/// <summary>Builds a response with a status and content.</summary>
	/// <typeparam name="T">The content type.</typeparam>
	/// <param name="status">The status.</param>
	/// <param name="content">The content; none for a failure.</param>
	/// <returns>The response.</returns>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
		Justification = "Ownership transfers to the returned ApiResponse<T>.")]
	public static ApiResponse<T> Respond<T>(HttpStatusCode status, T? content = default)
		=> new(new HttpResponseMessage(status) { RequestMessage = new HttpRequestMessage() }, content!, new RefitSettings());

	/// <inheritdoc/>
	public Task<ApiResponse<WorkflowApprovalPageResponse>> ListApprovalsAsync(
		string taskHub,
		string[]? status = null,
		string[]? groupName = null,
		string? instanceId = null,
		int? pageSize = null,
		string? continuationToken = null,
		CancellationToken cancellationToken = default)
	{
		Calls.Add($"list:{taskHub}");
		LastStatuses = status;
		LastGroupNames = groupName;
		LastInstanceId = instanceId;
		LastContinuationToken = continuationToken;
		return Task.FromResult(ListResponse);
	}

	/// <inheritdoc/>
	public Task<ApiResponse<WorkflowApprovalResponse>> GetApprovalAsync(string taskHub, string approvalId, CancellationToken cancellationToken = default)
	{
		Calls.Add($"get:{taskHub}:{approvalId}");
		return Task.FromResult(GetResponse);
	}

	/// <inheritdoc/>
	public Task<ApiResponse<string>> DecideApprovalAsync(string taskHub, string approvalId, DecideApprovalRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		Calls.Add($"decide:{taskHub}:{approvalId}");
		LastDecision = request;
		return DecidePending ?? Task.FromResult(DecideResponse);
	}
}
