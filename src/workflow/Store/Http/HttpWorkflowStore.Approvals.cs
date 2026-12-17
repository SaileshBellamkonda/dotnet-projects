// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

internal sealed partial class HttpWorkflowStore
{
	#region IWorkflowApprovalStore

	/// <inheritdoc/>
	/// <exception cref="WorkflowStoreConfigurationException">The server cannot serve approvals.</exception>
	public async Task<WorkflowApproval?> GetApprovalAsync(string approvalId, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(approvalId);

		ApiResponse<WorkflowApproval> response = await ExecuteAsync(
			StoreMetrics.OPERATION_GET_APPROVAL,
			ct => client.GetApprovalAsync(HubName, approvalId, ct),
			cancellationToken).ConfigureAwait(false);

		return response.StatusCode switch
		{
			HttpStatusCode.NoContent => null,
			_ when response.IsSuccessStatusCode => response.Content,
			_ => throw TranslateApprovalFailure(response),
		};
	}

	/// <inheritdoc/>
	/// <exception cref="WorkflowStoreConfigurationException">The server cannot serve approvals.</exception>
	public async Task<WorkflowApprovalQueryResult> QueryApprovalsAsync(WorkflowApprovalQuery query, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(query);

		ApiResponse<WorkflowApprovalQueryResult> response = await ExecuteAsync(
			StoreMetrics.OPERATION_QUERY_APPROVALS,
			ct => client.QueryApprovalsAsync(HubName, query, ct),
			cancellationToken).ConfigureAwait(false);

		if (!response.IsSuccessStatusCode)
		{
			throw TranslateApprovalFailure(response);
		}

		return response.Content!;
	}

	/// <inheritdoc/>
	/// <exception cref="WorkflowStoreConfigurationException">The server cannot serve approvals.</exception>
	public async Task<WorkflowApprovalResolveResult> ResolveApprovalAsync(WorkflowStoreApprovalResolution resolution, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(resolution);

		ApiResponse<ResolveApprovalResponse> response = await ExecuteAsync(
			StoreMetrics.OPERATION_RESOLVE_APPROVAL,
			ct => client.ResolveApprovalAsync(HubName, resolution, ct),
			cancellationToken).ConfigureAwait(false);

		if (!response.IsSuccessStatusCode)
		{
			throw TranslateApprovalFailure(response);
		}

		return response.Content!.Result;
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="receiveTimeout"/> would meet or exceed <see cref="HttpWorkflowStoreOptions.HttpClientTimeout"/> — see that property's remarks.</exception>
	/// <exception cref="WorkflowStoreConfigurationException">The server cannot serve approvals.</exception>
	public async Task<WorkflowApprovalNoticeClaim?> TryClaimApprovalNoticeAsync(TimeSpan receiveTimeout, CancellationToken cancellationToken = default)
	{
		GuardReceiveTimeout(receiveTimeout);

		ApiResponse<WorkflowApprovalNoticeClaim> response = await ExecuteAsync(
			StoreMetrics.OPERATION_CLAIM_APPROVAL_NOTICE,
			ct => client.ClaimApprovalNoticeAsync(HubName, new ClaimApprovalNoticeRequest { ReceiveTimeout = receiveTimeout }, ct),
			cancellationToken).ConfigureAwait(false);

		return response.StatusCode switch
		{
			HttpStatusCode.NoContent => null,
			_ when response.IsSuccessStatusCode => response.Content,
			_ => throw TranslateApprovalFailure(response),
		};
	}

	/// <inheritdoc/>
	/// <exception cref="LeaseLostException">The notice was claimed again since, or no longer exists (the store plane's <c>409</c>).</exception>
	/// <exception cref="WorkflowStoreConfigurationException">The server cannot serve approvals.</exception>
	public async Task AcknowledgeApprovalNoticeAsync(string noticeId, string lockToken, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(noticeId);
		ArgumentException.ThrowIfNullOrWhiteSpace(lockToken);

		ApiResponse<string> response = await ExecuteAsync(
			StoreMetrics.OPERATION_ACKNOWLEDGE_APPROVAL_NOTICE,
			ct => client.AcknowledgeApprovalNoticeAsync(HubName, new ApprovalNoticeLockRequest { NoticeId = noticeId, LockToken = lockToken }, ct),
			cancellationToken).ConfigureAwait(false);

		if (!response.IsSuccessStatusCode)
		{
			throw response.StatusCode == HttpStatusCode.Conflict
				? TranslateLeaseFailure(response)
				: TranslateApprovalFailure(response);
		}
	}

	/// <inheritdoc/>
	/// <exception cref="WorkflowStoreConfigurationException">The server cannot serve approvals.</exception>
	public async Task AbandonApprovalNoticeAsync(string noticeId, string lockToken, TimeSpan retryDelay, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(noticeId);
		ArgumentException.ThrowIfNullOrWhiteSpace(lockToken);

		ApiResponse<string> response = await ExecuteAsync(
			StoreMetrics.OPERATION_ABANDON_APPROVAL_NOTICE,
			ct => client.AbandonApprovalNoticeAsync(HubName, new ApprovalNoticeLockRequest { NoticeId = noticeId, LockToken = lockToken, RetryDelay = retryDelay }, ct),
			cancellationToken).ConfigureAwait(false);

		if (!response.IsSuccessStatusCode)
		{
			throw TranslateApprovalFailure(response);
		}
	}

	#endregion
}
