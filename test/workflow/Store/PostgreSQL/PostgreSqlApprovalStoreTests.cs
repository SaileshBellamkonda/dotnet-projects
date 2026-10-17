// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Looks beneath the approval facet at what the schema keeps: the provider-agnostic cases of
/// <see cref="Conformance.WorkflowStoreConformanceTests"/> cannot tell whether a row is gone or merely unreachable, and
/// cannot reach the table's own constraints.
/// </summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="PostgreSqlCollection"/>.</param>
[Collection(nameof(PostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "The executed text is fixed and literal; every value is parameterized.")]
public sealed class PostgreSqlApprovalStoreTests(PostgreSqlContainerFixture fixture) : IAsyncLifetime
{
	private PostgreSqlWorkflowStore _store = null!;

	private IWorkflowStore Store => _store;

	/// <inheritdoc/>
	public async ValueTask InitializeAsync()
	{
		PostgreSqlWorkflowStoreOptions options = new()
		{
			HubName = $"approvals-{Guid.NewGuid():N}",
			EnableListenNotify = false,
		};

		_store = new PostgreSqlWorkflowStore(fixture.DataSource, Options.Create(options), NullLogger<PostgreSqlWorkflowStore>.Instance);
		await _store.CreateIfNotExistsAsync().ConfigureAwait(false);
		await _store.StartAsync().ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		await _store.StopAsync(isForced: true).ConfigureAwait(false);
		await _store.DeleteAsync().ConfigureAwait(false);
		await _store.DisposeAsync().ConfigureAwait(false);
		GC.SuppressFinalize(this);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DeleteAsync_LeavesNoApprovalOrNoticeRows()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await OpenApprovalAsync(WorkflowStatus.Running, ct).ConfigureAwait(true);
		Assert.Equal((1L, 1L), await CountRowsAsync(ct).ConfigureAwait(true));

		await Store.DeleteAsync(ct).ConfigureAwait(true);

		Assert.Equal((0L, 0L), await CountRowsAsync(ct).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PurgeInstancesAsync_LeavesNoApprovalOrNoticeRows()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;

		// A terminal checkpoint that opens an approval leaves it pending, and purgeable.
		(string instanceId, DateTime createdAt) = await OpenApprovalAsync(WorkflowStatus.Completed, ct).ConfigureAwait(true);

		await Store.PurgeInstancesAsync(
			new WorkflowPurgeFilter { CreatedTimeFrom = createdAt.AddMinutes(-1), RuntimeStatus = [WorkflowStatus.Completed], InstanceIds = [instanceId] },
			ct).ConfigureAwait(true);

		Assert.Equal((0L, 0L), await CountRowsAsync(ct).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheApprovalsTable_RefusesADenialWithoutAReason()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await OpenApprovalAsync(WorkflowStatus.Running, ct).ConfigureAwait(true);

		NpgsqlCommand deny = fixture.DataSource.CreateCommand(
			"UPDATE WORKFLOW.APPROVALS SET STATUS = 'Denied', REASON = '  ', COMPLETED_AT = CURRENT_TIMESTAMP WHERE HUB = @HUB");
		await using (deny.ConfigureAwait(true))
		{
			deny.Parameters.AddWithValue("HUB", _store.HubName);

			PostgresException exception = await Assert.ThrowsAsync<PostgresException>(() => deny.ExecuteNonQueryAsync(ct)).ConfigureAwait(true);

			Assert.Equal("23514", exception.SqlState);
			Assert.Equal("chk_approvals_denied_reason", exception.ConstraintName);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ResolveApproval_WithANullDecision_IsNotAllowedAndChangesNothing()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		(string instanceId, _) = await OpenApprovalAsync(WorkflowStatus.Running, ct).ConfigureAwait(true);

		string result = await ResolveAsync(null, instanceId, ct).ConfigureAwait(true);

		Assert.Equal("NotAllowed", result);
		Assert.Equal("Pending", await ApprovalStatusAsync(ct).ConfigureAwait(true));
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ResolveApproval_WithoutATarget_IsNotAllowedAndChangesNothing(string? target)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await OpenApprovalAsync(WorkflowStatus.Running, ct).ConfigureAwait(true);

		string result = await ResolveAsync("Approve", target, ct).ConfigureAwait(true);

		Assert.Equal("NotAllowed", result);
		Assert.Equal("Pending", await ApprovalStatusAsync(ct).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ResolveApproval_AddressedToAnotherInstance_IsNotAllowedAndChangesNothing()
	{
		// The procedure locks the instance that asked, so another target would be written without its lock and out of the
		// order every routine takes instance rows in.
		CancellationToken ct = TestContext.Current.CancellationToken;
		await OpenApprovalAsync(WorkflowStatus.Running, ct).ConfigureAwait(true);
		(string other, _) = await OpenApprovalAsync(WorkflowStatus.Running, ct).ConfigureAwait(true);

		// The helper decides the first approval of the hub it reads, so the target is the instance of the other one.
		NpgsqlCommand find = fixture.DataSource.CreateCommand("SELECT approval_id FROM workflow.approvals WHERE hub = @hub AND instance_id <> @other");
		string approvalId;
		await using (find.ConfigureAwait(true))
		{
			_ = find.Parameters.AddWithValue("hub", _store.HubName);
			_ = find.Parameters.AddWithValue("other", other);
			approvalId = (string)(await find.ExecuteScalarAsync(ct).ConfigureAwait(true))!;
		}

		NpgsqlCommand resolve = fixture.DataSource.CreateCommand(
			"CALL workflow.sp_resolve_approval(@hub, @approval, 'Approve', NULL, NULL, @target, 'decision', NULL, NULL)");
		await using (resolve.ConfigureAwait(true))
		{
			_ = resolve.Parameters.AddWithValue("hub", _store.HubName);
			_ = resolve.Parameters.AddWithValue("approval", approvalId);
			_ = resolve.Parameters.AddWithValue("target", other);

			Assert.Equal("NotAllowed", await resolve.ExecuteScalarAsync(ct).ConfigureAwait(true));
		}

		NpgsqlCommand state = fixture.DataSource.CreateCommand("""
			SELECT (SELECT status FROM workflow.approvals WHERE hub = @hub AND approval_id = @approval)
				|| ' ' || (SELECT count(*) FROM workflow.messages WHERE hub = @hub AND payload = 'decision')
			""");
		await using (state.ConfigureAwait(true))
		{
			_ = state.Parameters.AddWithValue("hub", _store.HubName);
			_ = state.Parameters.AddWithValue("approval", approvalId);

			Assert.Equal("Pending 0", await state.ExecuteScalarAsync(ct).ConfigureAwait(true));
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AbandonApprovalNotice_WithANullDelay_LeavesTheNoticeClaimableAtOnce()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await OpenApprovalAsync(WorkflowStatus.Running, ct).ConfigureAwait(true);
		IWorkflowApprovalStore approvals = _store;
		WorkflowApprovalNoticeClaim claim = (await approvals.TryClaimApprovalNoticeAsync(TimeSpan.Zero, ct).ConfigureAwait(true))!;

		NpgsqlCommand abandon = fixture.DataSource.CreateCommand("CALL workflow.sp_abandon_approval_notice(@hub, @notice, @token, NULL)");
		await using (abandon.ConfigureAwait(true))
		{
			_ = abandon.Parameters.AddWithValue("hub", _store.HubName);
			_ = abandon.Parameters.AddWithValue("notice", Guid.Parse(claim.NoticeId));
			_ = abandon.Parameters.AddWithValue("token", Guid.Parse(claim.LockToken));
			_ = await abandon.ExecuteNonQueryAsync(ct).ConfigureAwait(true);
		}

		WorkflowApprovalNoticeClaim? again = await approvals.TryClaimApprovalNoticeAsync(TimeSpan.Zero, ct).ConfigureAwait(true);

		Assert.Equal(claim.NoticeId, again?.NoticeId);
	}

	[Theory]
	[InlineData("p_continuation_requested_at => CURRENT_TIMESTAMP")]
	[InlineData("p_continuation_approval_id => 'a'")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task QueryApprovals_WithHalfACursor_IsRefused(string cursor)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;

		NpgsqlCommand query = fixture.DataSource.CreateCommand($"SELECT * FROM workflow.fn_query_approvals(@hub, {cursor})");
		await using (query.ConfigureAwait(true))
		{
			_ = query.Parameters.AddWithValue("hub", _store.HubName);

			PostgresException exception = await Assert.ThrowsAsync<PostgresException>(() => query.ExecuteNonQueryAsync(ct)).ConfigureAwait(true);

			Assert.Equal("22023", exception.SqlState);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task QueryApprovals_PageSizeAboveTheLimit_ReturnsAThousandAndContinues()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await InsertApprovalsAsync(1001, ct).ConfigureAwait(true);
		IWorkflowApprovalStore approvals = _store;

		WorkflowApprovalQueryResult first = await approvals.QueryApprovalsAsync(new WorkflowApprovalQuery { PageSize = 5000 }, ct).ConfigureAwait(true);
		WorkflowApprovalQueryResult second = await approvals.QueryApprovalsAsync(
			new WorkflowApprovalQuery { PageSize = 5000, ContinuationToken = first.ContinuationToken }, ct).ConfigureAwait(true);

		Assert.Equal(1000, first.Approvals.Count);
		Assert.NotNull(first.ContinuationToken);
		Assert.Single(second.Approvals);
		Assert.Null(second.ContinuationToken);
	}

	[Theory]
	[InlineData(null, 100L)]
	[InlineData(0, 1L)]
	[InlineData(-5, 1L)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task QueryApprovals_AMissingOrNonPositivePageSize_IsBounded(int? pageSize, long expected)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await InsertApprovalsAsync(101, ct).ConfigureAwait(true);

		NpgsqlCommand query = fixture.DataSource.CreateCommand("SELECT count(*) FROM workflow.fn_query_approvals(@hub, p_page_size => @size)");
		await using (query.ConfigureAwait(true))
		{
			_ = query.Parameters.AddWithValue("hub", _store.HubName);
			_ = query.Parameters.AddWithValue("size", NpgsqlDbType.Integer, pageSize.HasValue ? pageSize.Value : DBNull.Value);

			Assert.Equal(expected, await query.ExecuteScalarAsync(ct).ConfigureAwait(true));
		}
	}

	/// <summary>Decides the hub's one approval through the procedure itself, which accepts what the store never sends.</summary>
	private async Task<string> ResolveAsync(string? decision, string? target, CancellationToken cancellationToken)
	{
		string approvalId;
		NpgsqlCommand find = fixture.DataSource.CreateCommand("SELECT approval_id FROM workflow.approvals WHERE hub = @hub");
		await using (find.ConfigureAwait(false))
		{
			_ = find.Parameters.AddWithValue("hub", _store.HubName);
			approvalId = (string)(await find.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;
		}

		NpgsqlCommand resolve = fixture.DataSource.CreateCommand(
			"CALL workflow.sp_resolve_approval(@hub, @approval, @decision, 'a reason', NULL, @target, 'decision', NULL, NULL)");
		await using (resolve.ConfigureAwait(false))
		{
			_ = resolve.Parameters.AddWithValue("hub", _store.HubName);
			_ = resolve.Parameters.AddWithValue("approval", approvalId);
			_ = resolve.Parameters.AddWithValue("decision", NpgsqlDbType.Text, (object?)decision ?? DBNull.Value);
			_ = resolve.Parameters.AddWithValue("target", NpgsqlDbType.Text, (object?)target ?? DBNull.Value);
			return (string)(await resolve.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;
		}
	}

	private async Task<string> ApprovalStatusAsync(CancellationToken cancellationToken)
	{
		NpgsqlCommand status = fixture.DataSource.CreateCommand("SELECT status FROM workflow.approvals WHERE hub = @hub");
		await using (status.ConfigureAwait(false))
		{
			_ = status.Parameters.AddWithValue("hub", _store.HubName);
			return (string)(await status.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;
		}
	}

	private async Task InsertApprovalsAsync(int count, CancellationToken cancellationToken)
	{
		NpgsqlCommand insert = fixture.DataSource.CreateCommand("""
			INSERT INTO workflow.approvals (hub, approval_id, instance_id, execution_id, task_scheduled_id, group_name, description, requested_at, expires_at)
			SELECT @hub, 'page-' || g, 'instance', 'execution', g, 'operations', 'paging', CURRENT_TIMESTAMP, CURRENT_TIMESTAMP + INTERVAL '1 hour'
			FROM generate_series(1, @count) AS g
			""");
		await using (insert.ConfigureAwait(false))
		{
			_ = insert.Parameters.AddWithValue("hub", _store.HubName);
			_ = insert.Parameters.AddWithValue("count", count);
			_ = await insert.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>Creates an instance and checkpoints its first turn, opening one approval.</summary>
	private async Task<(string InstanceId, DateTime CreatedAt)> OpenApprovalAsync(WorkflowStatus status, CancellationToken cancellationToken)
	{
		string instanceId = $"approval-{Guid.NewGuid():N}";
		string executionId = Guid.NewGuid().ToString("N");
		DateTime createdAt = DateTime.UtcNow;

		await Store.CreateWorkflowAsync(new CreateWorkflowRequest
		{
			InstanceId = instanceId,
			ExecutionId = executionId,
			ExecutionCreatedAt = createdAt,
			Name = "ApprovalRowsTestWorkflow",
			Version = "1.0",
			StartMessagePayload = """{"eventType":"ExecutionStarted"}""",
			DedupeStatuses = [],
		}, cancellationToken).ConfigureAwait(false);

		WorkflowClaim claim = (await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), cancellationToken).ConfigureAwait(false))!;

		await Store.CheckpointWorkflowAsync(new WorkflowStoreCheckpoint
		{
			InstanceId = instanceId,
			ExecutionId = executionId,
			ExecutionCreatedAt = createdAt,
			LockToken = claim.LockToken,
			NewHistoryEvents = [],
			ConsumedMessageIds = [.. claim.Messages.Select(message => message.MessageId)],
			WorkflowMessages = [],
			TimerMessages = [],
			StepMessages = [],
			Approvals = new WorkflowStoreApprovalChanges
			{
				Opened =
				[
					new WorkflowStoreApprovalOpening
					{
						Approval = new WorkflowApprovalRequest
						{
							ApprovalId = Guid.NewGuid().ToString("N"),
							InstanceId = instanceId,
							ExecutionId = executionId,
							TaskScheduledId = 0,
							GroupName = "operations",
							Description = "Rows test approval",
							RequestedAt = createdAt,
							ExpiresAt = createdAt.AddHours(1),
						},
						TimeoutMessage = new WorkflowOutboundMessage
						{
							TargetInstanceId = instanceId,
							Payload = """{"eventType":"ApprovalResolved","decision":"TimeOut"}""",
							AvailableAt = createdAt.AddHours(1),
						},
					},
				],
				Closed = [],
			},
			State = new WorkflowSnapshot
			{
				Instance = new WorkflowInstanceId { InstanceId = instanceId, ExecutionId = executionId },
				Name = "ApprovalRowsTestWorkflow",
				Version = "1.0",
				Status = status,
				CreatedTime = createdAt,
				LastUpdatedTime = DateTime.UtcNow,
				CompletedTime = status == WorkflowStatus.Completed ? DateTime.UtcNow : null,
			},
		}, cancellationToken).ConfigureAwait(false);

		return (instanceId, createdAt);
	}

	private async Task<(long Approvals, long Notices)> CountRowsAsync(CancellationToken cancellationToken)
	{
		NpgsqlCommand count = fixture.DataSource.CreateCommand("""
			SELECT
				(SELECT COUNT(*) FROM WORKFLOW.APPROVALS WHERE HUB = @HUB),
				(SELECT COUNT(*) FROM WORKFLOW.APPROVAL_NOTICES WHERE HUB = @HUB)
			""");
		await using (count.ConfigureAwait(false))
		{
			count.Parameters.AddWithValue("HUB", _store.HubName);
			NpgsqlDataReader reader = await count.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
			await using (reader.ConfigureAwait(false))
			{
				await reader.ReadAsync(cancellationToken).ConfigureAwait(false);
				return (reader.GetInt64(0), reader.GetInt64(1));
			}
		}
	}
}
