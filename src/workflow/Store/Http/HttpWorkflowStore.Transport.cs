// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

internal sealed partial class HttpWorkflowStore
{
	#region IWorkflowMessageTransport

	/// <inheritdoc/>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="receiveTimeout"/> would meet or exceed <see cref="HttpWorkflowStoreOptions.HttpClientTimeout"/> — see that property's remarks.</exception>
	public async Task<WorkflowClaim?> TryClaimWorkflowAsync(WorkflowWorkItemKind kind, TimeSpan receiveTimeout, CancellationToken cancellationToken = default)
	{
		GuardReceiveTimeout(receiveTimeout);

		ApiResponse<WorkflowClaim> response = await ExecuteAsync(
			StoreMetrics.OPERATION_CLAIM_WORKFLOW,
			ct => client.ClaimWorkflowAsync(HubName, new ClaimWorkflowRequest { Kind = kind, ReceiveTimeout = receiveTimeout }, ct),
			cancellationToken).ConfigureAwait(false);

		return response.StatusCode switch
		{
			HttpStatusCode.NoContent => null,
			_ when response.IsSuccessStatusCode => response.Content,
			_ => throw TranslateFailure(response),
		};
	}

	/// <inheritdoc/>
	public async Task<DateTime> RenewWorkflowLockAsync(string instanceId, string lockToken, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
		ArgumentException.ThrowIfNullOrWhiteSpace(lockToken);

		ApiResponse<RenewLockResponse> response = await ExecuteAsync(
			StoreMetrics.OPERATION_RENEW_WORKFLOW_LOCK,
			ct => client.RenewWorkflowLockAsync(HubName, new WorkflowLockRequest { InstanceId = instanceId, LockToken = lockToken }, ct),
			cancellationToken).ConfigureAwait(false);

		if (!response.IsSuccessStatusCode)
		{
			throw TranslateLeaseFailure(response);
		}

		return response.Content!.LockedUntil;
	}

	/// <inheritdoc/>
	public async Task AbandonWorkflowAsync(string instanceId, string lockToken, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
		ArgumentException.ThrowIfNullOrWhiteSpace(lockToken);

		ApiResponse<string> response = await ExecuteAsync(
			StoreMetrics.OPERATION_ABANDON_WORKFLOW,
			ct => client.AbandonWorkflowAsync(HubName, new WorkflowLockRequest { InstanceId = instanceId, LockToken = lockToken }, ct),
			cancellationToken).ConfigureAwait(false);

		if (!response.IsSuccessStatusCode)
		{
			throw TranslateFailure(response);
		}
	}

	/// <inheritdoc/>
	public async Task AbandonWorkflowAsync(string instanceId, string lockToken, TimeSpan retryDelay, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
		ArgumentException.ThrowIfNullOrWhiteSpace(lockToken);

		ApiResponse<string> response = await ExecuteAsync(
			StoreMetrics.OPERATION_ABANDON_WORKFLOW,
			ct => client.AbandonWorkflowAsync(HubName, new WorkflowLockRequest { InstanceId = instanceId, LockToken = lockToken, RetryDelay = retryDelay }, ct),
			cancellationToken).ConfigureAwait(false);

		if (!response.IsSuccessStatusCode)
		{
			throw TranslateFailure(response);
		}
	}

	/// <inheritdoc/>
	public async Task ReleaseWorkflowAsync(string instanceId, string lockToken, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
		ArgumentException.ThrowIfNullOrWhiteSpace(lockToken);

		ApiResponse<string> response = await ExecuteAsync(
			StoreMetrics.OPERATION_RELEASE_WORKFLOW,
			ct => client.ReleaseWorkflowAsync(HubName, new WorkflowLockRequest { InstanceId = instanceId, LockToken = lockToken }, ct),
			cancellationToken).ConfigureAwait(false);

		if (!response.IsSuccessStatusCode)
		{
			throw TranslateFailure(response);
		}
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="receiveTimeout"/> would meet or exceed <see cref="HttpWorkflowStoreOptions.HttpClientTimeout"/> — see that property's remarks.</exception>
	public async Task<StepClaim?> TryClaimStepAsync(TimeSpan receiveTimeout, CancellationToken cancellationToken = default)
	{
		GuardReceiveTimeout(receiveTimeout);

		ApiResponse<StepClaim> response = await ExecuteAsync(
			StoreMetrics.OPERATION_CLAIM_STEP,
			ct => client.ClaimStepAsync(HubName, new ClaimStepRequest { ReceiveTimeout = receiveTimeout }, ct),
			cancellationToken).ConfigureAwait(false);

		return response.StatusCode switch
		{
			HttpStatusCode.NoContent => null,
			_ when response.IsSuccessStatusCode => response.Content,
			_ => throw TranslateFailure(response),
		};
	}

	/// <inheritdoc/>
	public async Task<DateTime> RenewStepLockAsync(string messageId, string lockToken, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(messageId);
		ArgumentException.ThrowIfNullOrWhiteSpace(lockToken);

		ApiResponse<RenewLockResponse> response = await ExecuteAsync(
			StoreMetrics.OPERATION_RENEW_STEP_LOCK,
			ct => client.RenewStepLockAsync(HubName, new StepLockRequest { MessageId = messageId, LockToken = lockToken }, ct),
			cancellationToken).ConfigureAwait(false);

		if (!response.IsSuccessStatusCode)
		{
			throw TranslateLeaseFailure(response);
		}

		return response.Content!.LockedUntil;
	}

	/// <inheritdoc/>
	public async Task AbandonStepAsync(string messageId, string lockToken, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(messageId);
		ArgumentException.ThrowIfNullOrWhiteSpace(lockToken);

		ApiResponse<string> response = await ExecuteAsync(
			StoreMetrics.OPERATION_ABANDON_STEP,
			ct => client.AbandonStepAsync(HubName, new StepLockRequest { MessageId = messageId, LockToken = lockToken }, ct),
			cancellationToken).ConfigureAwait(false);

		if (!response.IsSuccessStatusCode)
		{
			throw TranslateFailure(response);
		}
	}

	/// <inheritdoc/>
	public async Task AbandonStepAsync(string messageId, string lockToken, TimeSpan retryDelay, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(messageId);
		ArgumentException.ThrowIfNullOrWhiteSpace(lockToken);

		ApiResponse<string> response = await ExecuteAsync(
			StoreMetrics.OPERATION_ABANDON_STEP,
			ct => client.AbandonStepAsync(HubName, new StepLockRequest { MessageId = messageId, LockToken = lockToken, RetryDelay = retryDelay }, ct),
			cancellationToken).ConfigureAwait(false);

		if (!response.IsSuccessStatusCode)
		{
			throw TranslateFailure(response);
		}
	}

	/// <inheritdoc/>
	/// <remarks>
	/// Messages with a limit, a priority or a fairness key take a route of their own, which only a server that enforces
	/// them has. Otherwise messages that ask a finished instance to run again take another, which only a server that
	/// delivers them has.
	/// </remarks>
	/// <exception cref="WorkflowStoreConfigurationException">The server cannot enforce the limits of a message or deliver its request to run again; nothing was sent.</exception>
	public async Task SendMessagesAsync(IReadOnlyList<WorkflowOutboundMessage> messages, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(messages);

		if (messages.Count == 0)
		{
			return;
		}

		bool carriesLimits = CarriesStepLimits(messages);
		bool asksToRunAgain = messages.Any(static message => message.RevivesForRerun);
		ApiResponse<string> response = await ExecuteAsync(
			StoreMetrics.OPERATION_SEND_MESSAGES,
			ct => carriesLimits
				? client.SendLimitMessagesAsync(HubName, messages, ct)
				: asksToRunAgain
					? client.SendRerunMessagesAsync(HubName, messages, ct)
					: client.SendMessagesAsync(HubName, messages, ct),
			cancellationToken).ConfigureAwait(false);

		if (!response.IsSuccessStatusCode)
		{
			throw carriesLimits ? TranslateLimitFailure(response)
				: asksToRunAgain ? TranslateRerunFailure(response)
				: TranslateFailure(response);
		}
	}

	/// <inheritdoc/>
	/// <remarks>
	/// Always <see langword="true"/>, since this class cannot know what the server's store offers until it sends. A server
	/// that predates the route answers <c>404</c>, and one whose store cannot revive answers <c>501</c>; both surface from
	/// <see cref="SendMessagesAsync"/> with nothing sent.
	/// </remarks>
	public bool CanReviveForRerun => true;

	/// <inheritdoc/>
	/// <remarks>
	/// Always <see langword="true"/>, as <see cref="CanReviveForRerun"/> is and for the same reason: a server that cannot
	/// enforce a limit refuses the call that carries it. This class does not implement <see cref="IWorkflowLimitStore"/>.
	/// </remarks>
	public bool SupportsStepLimits => true;

	/// <summary>Determines whether a message has a limit, a priority or a fairness key, which decides its route.</summary>
	/// <param name="messages">The messages.</param>
	/// <returns><see langword="true"/> when one of them does.</returns>
	private static bool CarriesStepLimits(IReadOnlyList<WorkflowOutboundMessage> messages)
		=> messages.Any(static message => message.Limit is not null || message.Priority != WorkflowStepPriority.Normal || message.FairnessKey is not null);

	#endregion
}
