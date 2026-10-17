// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Proves that every path of this provider that creates or replaces an instance stores the hidden flag it was given, and
/// that the paths that only move an instance on leave the flag as it is. Each test reads the column itself, so none
/// depends on how a read of the store reports it.
/// </summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="PostgreSqlCollection"/>.</param>
[Collection(nameof(PostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class PostgreSqlHiddenInstanceTests(PostgreSqlContainerFixture fixture) : IAsyncLifetime
{
	private const string NAME = "HiddenWorkflow";

	private const string VERSION = "1.0";

	private PostgreSqlWorkflowStore _store = null!;

	/// <summary>Gets the store under test. Every SPI member is implemented explicitly, so it is only reachable through the interface.</summary>
	private IWorkflowStore Store => _store;

	/// <inheritdoc/>
	public async ValueTask InitializeAsync()
	{
		PostgreSqlWorkflowStoreOptions options = new()
		{
			HubName = $"hidden-{Guid.NewGuid():N}",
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

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Create_StoresTheFlagItWasGiven(bool hidden)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;

		await CreateAsync("created", hidden, [], ct).ConfigureAwait(true);

		Assert.Equal(hidden, await IsHiddenAsync("created", ct).ConfigureAwait(true));
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Create_ReplacingAFinishedInstance_TakesTheNewFlag(bool replacedWasHidden)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await CreateAsync("restarted", replacedWasHidden, [], ct).ConfigureAwait(true);
		WorkflowClaim claim = await ClaimAsync("restarted", ct).ConfigureAwait(true);
		await CheckpointAsync(claim, WorkflowStatus.Completed, ct).ConfigureAwait(true);

		await CreateAsync("restarted", !replacedWasHidden, [WorkflowStatus.Completed], ct).ConfigureAwait(true);

		Assert.Equal(!replacedWasHidden, await IsHiddenAsync("restarted", ct).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Checkpoint_CreatesEachBootstrappedChildWithItsOwnFlag()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await CreateAsync("parent", hidden: false, [], ct).ConfigureAwait(true);
		WorkflowClaim claim = await ClaimAsync("parent", ct).ConfigureAwait(true);

		// A message that starts nothing comes first, so that a flag array out of step with the others shows.
		await CheckpointAsync(
			claim,
			WorkflowStatus.Running,
			ct,
			messages: [Message("parent"), StartMessage("child-hidden", hidden: true), StartMessage("child-visible", hidden: false)]).ConfigureAwait(true);

		Assert.True(await IsHiddenAsync("child-hidden", ct).ConfigureAwait(true));
		Assert.False(await IsHiddenAsync("child-visible", ct).ConfigureAwait(true));
		Assert.False(await IsHiddenAsync("parent", ct).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendMessages_CreatesEachBootstrappedTargetWithItsOwnFlag()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;

		await Store.SendMessagesAsync(
			[Message("nobody"), StartMessage("sent-hidden", hidden: true), StartMessage("sent-visible", hidden: false)], ct).ConfigureAwait(true);

		Assert.True(await IsHiddenAsync("sent-hidden", ct).ConfigureAwait(true));
		Assert.False(await IsHiddenAsync("sent-visible", ct).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheFlag_SurvivesContinueAsNewAndTheRevivalOfAFailedInstance()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await CreateAsync("long-runner", hidden: true, [], ct).ConfigureAwait(true);
		WorkflowClaim first = await ClaimAsync("long-runner", ct).ConfigureAwait(true);

		await CheckpointAsync(first, WorkflowStatus.Running, ct, continueAsNew: true, messages: [Message("long-runner")]).ConfigureAwait(true);
		Assert.True(await IsHiddenAsync("long-runner", ct).ConfigureAwait(true));

		WorkflowClaim second = await ClaimAsync("long-runner", ct).ConfigureAwait(true);
		await CheckpointAsync(second, WorkflowStatus.Failed, ct).ConfigureAwait(true);
		await Store.SendMessagesAsync([Message("long-runner") with { RevivesTerminalInstance = true }], ct).ConfigureAwait(true);
		WorkflowClaim revived = await ClaimAsync("long-runner", ct).ConfigureAwait(true);
		await CheckpointAsync(revived, WorkflowStatus.Running, ct, continueAsNew: true).ConfigureAwait(true);

		Assert.True(await IsHiddenAsync("long-runner", ct).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task EveryExecutionRow_CarriesTheFlagOfItsInstance()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;

		// Every path that writes an execution: a create, the bootstraps of a checkpoint and of a send, and the next
		// execution of a continue-as-new.
		await CreateAsync("parent", hidden: true, [], ct).ConfigureAwait(true);
		WorkflowClaim claim = await ClaimAsync("parent", ct).ConfigureAwait(true);
		await CheckpointAsync(
			claim,
			WorkflowStatus.Running,
			ct,
			messages: [StartMessage("child", hidden: true), Message("parent")],
			continueAsNew: true).ConfigureAwait(true);
		await Store.SendMessagesAsync([StartMessage("sent", hidden: true), StartMessage("shown", hidden: false)], ct).ConfigureAwait(true);

		NpgsqlCommand command = fixture.DataSource.CreateCommand(
			"SELECT string_agg(instance_id || ' ' || is_hidden::TEXT, ', ' ORDER BY instance_id, is_hidden) FROM workflow.executions WHERE hub = @hub");
		await using (command.ConfigureAwait(true))
		{
			_ = command.Parameters.AddWithValue("hub", _store.HubName);
			Assert.Equal(
				"child true, parent true, parent true, sent true, shown false",
				await command.ExecuteScalarAsync(ct).ConfigureAwait(true));
		}
	}

	private static WorkflowOutboundMessage Message(string targetInstanceId) => new()
	{
		TargetInstanceId = targetInstanceId,
		Payload = """{"eventType":"EventRaised"}""",
	};

	private static WorkflowOutboundMessage StartMessage(string targetInstanceId, bool hidden) => Message(targetInstanceId) with
	{
		TargetInstanceBootstrap = new WorkflowInstanceBootstrap
		{
			ExecutionId = Guid.NewGuid().ToString("N"),
			ExecutionCreatedAt = DateTime.UtcNow,
			Name = NAME,
			Version = VERSION,
			IsHidden = hidden,
		},
	};

	private Task CreateAsync(string instanceId, bool hidden, IReadOnlyList<WorkflowStatus> dedupeStatuses, CancellationToken cancellationToken)
		=> Store.CreateWorkflowAsync(
			new CreateWorkflowRequest
			{
				InstanceId = instanceId,
				ExecutionId = Guid.NewGuid().ToString("N"),
				ExecutionCreatedAt = DateTime.UtcNow,
				Name = NAME,
				Version = VERSION,
				StartMessagePayload = """{"eventType":"ExecutionStarted"}""",
				DedupeStatuses = dedupeStatuses,
				IsHidden = hidden,
			},
			cancellationToken);

	private async Task<WorkflowClaim> ClaimAsync(string instanceId, CancellationToken cancellationToken)
	{
		WorkflowClaim? claim = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(10), cancellationToken).ConfigureAwait(false);

		Assert.Equal(instanceId, claim?.InstanceId);
		return claim!;
	}

	private Task CheckpointAsync(
		WorkflowClaim claim,
		WorkflowStatus status,
		CancellationToken cancellationToken,
		IReadOnlyList<WorkflowOutboundMessage>? messages = null,
		bool continueAsNew = false)
	{
		string executionId = continueAsNew ? Guid.NewGuid().ToString("N") : claim.ExecutionId;
		DateTime executionCreatedAt = continueAsNew ? DateTime.UtcNow : claim.ExecutionCreatedAt;

		return Store.CheckpointWorkflowAsync(
			new WorkflowStoreCheckpoint
			{
				InstanceId = claim.InstanceId,
				ExecutionId = executionId,
				ExecutionCreatedAt = executionCreatedAt,
				LockToken = claim.LockToken,
				NewHistoryEvents = [],
				ConsumedMessageIds = [.. claim.Messages.Select(message => message.MessageId)],
				WorkflowMessages = messages ?? [],
				TimerMessages = [],
				StepMessages = [],
				State = new WorkflowSnapshot
				{
					Instance = new WorkflowInstanceId { InstanceId = claim.InstanceId, ExecutionId = executionId },
					Name = NAME,
					Version = VERSION,
					Status = status,
					CreatedTime = executionCreatedAt,
					LastUpdatedTime = DateTime.UtcNow,
				},
				ContinuedFrom = continueAsNew
					? new PriorWorkflowExecution { ExecutionId = claim.ExecutionId, ExecutionCreatedAt = claim.ExecutionCreatedAt }
					: null,
			},
			cancellationToken);
	}

	private async Task<bool> IsHiddenAsync(string instanceId, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand(
			"SELECT is_hidden FROM workflow.instances WHERE hub = @hub AND instance_id = @instance");
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("hub", _store.HubName);
			_ = command.Parameters.AddWithValue("instance", instanceId);
			return Assert.IsType<bool>(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false));
		}
	}
}
