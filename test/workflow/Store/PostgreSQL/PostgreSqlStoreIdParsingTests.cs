// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Proves a lock token, message id or notice id that is not one of this store's is answered with the exception its operation
/// documents, before any database call.
/// </summary>
/// <remarks>Nothing listens on the data source's port, so a call that reached the database would fail on the connection.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PostgreSqlStoreIdParsingTests : IAsyncDisposable
{
	private const string BAD = "not-a-guid";

	private static readonly string _id = Guid.NewGuid().ToString();

	private readonly NpgsqlDataSource _dataSource = NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Username=nobody;Password=nothing");
	private readonly PostgreSqlWorkflowStore _store;

	/// <summary>Initializes a new instance of the <see cref="PostgreSqlStoreIdParsingTests"/> class.</summary>
	public PostgreSqlStoreIdParsingTests()
		=> _store = new PostgreSqlWorkflowStore(
			_dataSource,
			Options.Create(new PostgreSqlWorkflowStoreOptions { HubName = "parsing", EnableListenNotify = false }),
			NullLogger<PostgreSqlWorkflowStore>.Instance);

	private IWorkflowStore Store => _store;

	private IWorkflowApprovalStore Approvals => _store;

	/// <inheritdoc />
	public async ValueTask DisposeAsync()
	{
		await _store.DisposeAsync().ConfigureAwait(false);
		await _dataSource.DisposeAsync().ConfigureAwait(false);
	}

	/// <summary>Verifies that renewing with a malformed token is a lost lease.</summary>
	[Fact]
	public async Task Renew_WithAMalformedToken_IsALostLease()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;

		await Assert.ThrowsAsync<LeaseLostException>(() => Store.RenewWorkflowLockAsync("instance", BAD, cancellationToken)).ConfigureAwait(true);
		await Assert.ThrowsAsync<LeaseLostException>(() => Store.RenewStepLockAsync(_id, BAD, cancellationToken)).ConfigureAwait(true);
	}

	/// <summary>Verifies that completing with a malformed token is a lost lease.</summary>
	[Fact]
	public async Task Complete_WithAMalformedToken_IsALostLease()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;

		await Assert.ThrowsAsync<LeaseLostException>(() => Store.CompleteStepAsync(Completion(_id, BAD), cancellationToken)).ConfigureAwait(true);
		await Assert.ThrowsAsync<LeaseLostException>(() => Store.CheckpointWorkflowAsync(Checkpoint(BAD, _id), cancellationToken)).ConfigureAwait(true);
	}

	/// <summary>Verifies that acknowledging a notice with a malformed token is a lost lease.</summary>
	[Fact]
	public async Task Acknowledge_WithAMalformedToken_IsALostLease()
		=> await Assert.ThrowsAsync<LeaseLostException>(() => Approvals.AcknowledgeApprovalNoticeAsync(_id, BAD, TestContext.Current.CancellationToken)).ConfigureAwait(true);

	/// <summary>Verifies that giving up a claim with a malformed token does nothing: no such lease is held.</summary>
	[Fact]
	public async Task AbandonAndRelease_WithAMalformedToken_DoNothing()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;

		await Store.AbandonWorkflowAsync("instance", BAD, cancellationToken).ConfigureAwait(true);
		await Store.AbandonWorkflowAsync("instance", BAD, TimeSpan.FromSeconds(1), cancellationToken).ConfigureAwait(true);
		await Store.ReleaseWorkflowAsync("instance", BAD, cancellationToken).ConfigureAwait(true);
		await Store.AbandonStepAsync(_id, BAD, cancellationToken).ConfigureAwait(true);
		await Store.AbandonStepAsync(_id, BAD, TimeSpan.FromSeconds(1), cancellationToken).ConfigureAwait(true);
		await Approvals.AbandonApprovalNoticeAsync(_id, BAD, TimeSpan.Zero, cancellationToken).ConfigureAwait(true);
	}

	/// <summary>Verifies that a malformed message id is refused by name on every step operation.</summary>
	[Fact]
	public async Task StepOperations_WithAMalformedMessageId_NameTheParameter()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;

		await AssertArgumentAsync("messageId", () => Store.RenewStepLockAsync(BAD, _id, cancellationToken)).ConfigureAwait(true);
		await AssertArgumentAsync("messageId", () => Store.AbandonStepAsync(BAD, _id, cancellationToken)).ConfigureAwait(true);
		await AssertArgumentAsync("messageId", () => Store.AbandonStepAsync(BAD, _id, TimeSpan.Zero, cancellationToken)).ConfigureAwait(true);
		await AssertArgumentAsync("completion", () => Store.CompleteStepAsync(Completion(BAD, _id), cancellationToken)).ConfigureAwait(true);
		await AssertArgumentAsync("checkpoint", () => Store.CheckpointWorkflowAsync(Checkpoint(_id, BAD), cancellationToken)).ConfigureAwait(true);
	}

	/// <summary>Verifies that a malformed notice id is refused by name.</summary>
	[Fact]
	public async Task NoticeOperations_WithAMalformedNoticeId_NameTheParameter()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;

		await AssertArgumentAsync("noticeId", () => Approvals.AcknowledgeApprovalNoticeAsync(BAD, _id, cancellationToken)).ConfigureAwait(true);
		await AssertArgumentAsync("noticeId", () => Approvals.AbandonApprovalNoticeAsync(BAD, _id, TimeSpan.Zero, cancellationToken)).ConfigureAwait(true);
	}

	private static async Task AssertArgumentAsync(string parameterName, Func<Task> operation)
	{
		ArgumentException thrown = await Assert.ThrowsAsync<ArgumentException>(operation).ConfigureAwait(true);

		Assert.Equal(parameterName, thrown.ParamName);
	}

	private static StepCompletion Completion(string messageId, string lockToken) => new()
	{
		MessageId = messageId,
		LockToken = lockToken,
		Response = new WorkflowOutboundMessage { TargetInstanceId = "instance", Payload = "{}" },
	};

	private static WorkflowStoreCheckpoint Checkpoint(string lockToken, string consumedMessageId) => new()
	{
		InstanceId = "instance",
		ExecutionId = "execution",
		ExecutionCreatedAt = DateTime.UtcNow,
		LockToken = lockToken,
		NewHistoryEvents = [],
		ConsumedMessageIds = [consumedMessageId],
		WorkflowMessages = [],
		TimerMessages = [],
		StepMessages = [],
	};
}
