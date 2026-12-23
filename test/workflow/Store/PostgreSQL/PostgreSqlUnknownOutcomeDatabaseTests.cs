// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Store.Internal;

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Against a real server: what the store sends when the connection of a write ends while the routine runs, which a stopped
/// listener cannot be made to do, and that a write the server refused sends no resync.
/// </summary>
/// <remarks>
/// A reply that is lost after the commit cannot be made to happen here; a backend that is terminated while the routine waits
/// on a lock ends the connection in the same way for the store, and the outcome is unknown to it as well. What the
/// transport records is what would have been sent.
/// </remarks>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="PostgreSqlCollection"/>.</param>
[Collection(nameof(PostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "Every statement is a fixed literal of this class.")]
public sealed class PostgreSqlUnknownOutcomeDatabaseTests(PostgreSqlContainerFixture fixture) : IAsyncLifetime
{
	private static readonly TimeSpan _wait = TimeSpan.FromSeconds(30);

	private readonly string _hub = $"unknown-outcome-{Guid.NewGuid():N}";

	private readonly RecordingTransport _transport = new();

	private PostgreSqlWorkflowStore _store = null!;

	private IWorkflowStore Store => _store;

	/// <inheritdoc/>
	public async ValueTask InitializeAsync()
	{
		_store = new PostgreSqlWorkflowStore(
			fixture.DataSource,
			Options.Create(new PostgreSqlWorkflowStoreOptions { HubName = _hub, EnableListenNotify = false }),
			NullLogger<PostgreSqlWorkflowStore>.Instance)
		{
			SignalTransport = _transport,
		};
		await _store.CreateIfNotExistsAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		await _store.DeleteAsync().ConfigureAwait(false);
		await _store.DisposeAsync().ConfigureAwait(false);
		GC.SuppressFinalize(this);
	}

	/// <summary>Verifies that a write whose connection is terminated while it waits on a lock fails as before and sends a resync with its work signal.</summary>
	/// <returns>A task that completes when the checks have run.</returns>
	[Fact]
	public async Task ACreate_WhoseBackendIsTerminatedWhileItWaits_SendsAResyncAndItsWorkSignal()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		NpgsqlConnection blocker = await fixture.DataSource.OpenConnectionAsync(ct).ConfigureAwait(true);
		await using (blocker.ConfigureAwait(true))
		{
			await ExecuteAsync(blocker, "BEGIN; LOCK TABLE workflow.instances IN ACCESS EXCLUSIVE MODE", ct).ConfigureAwait(true);
			Task create = Store.CreateWorkflowAsync(Request("waiting"), ct);

			int pid = await WaitForBackendAsync(ct).ConfigureAwait(true);
			await ExecuteAsync(blocker, $"SELECT pg_terminate_backend({pid})", ct).ConfigureAwait(true);

			_ = await Assert.ThrowsAnyAsync<WorkflowStoreException>(() => create).ConfigureAwait(true);
			await ExecuteAsync(blocker, "ROLLBACK", ct).ConfigureAwait(true);
		}

		await _store.FlushSignalsAsync(ct).ConfigureAwait(true);
		Assert.Contains((ChangeNotifications.ComputeChannelName(_hub), SignalSender.RESYNC_PAYLOAD), _transport.Flattened);
		Assert.Contains(_transport.Flattened, static signal => signal.Payload == "waiting");
	}

	/// <summary>Verifies that an error the server answered with, which rolled the write back, signals nothing beyond the first write.</summary>
	/// <returns>A task that completes when the checks have run.</returns>
	[Fact]
	public async Task ACreate_TheServerRefused_SendsNoResync()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await Store.CreateWorkflowAsync(Request("twice"), ct).ConfigureAwait(true);
		await _store.FlushSignalsAsync(ct).ConfigureAwait(true);
		int sent = _transport.Flattened.Count;

		_ = await Assert.ThrowsAsync<WorkflowInstanceAlreadyExistsException>(() => Store.CreateWorkflowAsync(Request("twice"), ct)).ConfigureAwait(true);

		await _store.FlushSignalsAsync(ct).ConfigureAwait(true);
		Assert.Equal(sent, _transport.Flattened.Count);
		Assert.DoesNotContain(_transport.Flattened, static signal => signal.Payload == SignalSender.RESYNC_PAYLOAD);
	}

	/// <summary>Verifies that a write that commits after the store was disposed leaves no sender behind, so nothing is sent for it.</summary>
	/// <returns>A task that completes when the checks have run.</returns>
	[Fact]
	public async Task AWriteThatEndsAfterDisposal_QueuesNothing()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await _store.DisposeAsync().ConfigureAwait(true);

		await Store.CreateWorkflowAsync(Request("late"), ct).ConfigureAwait(true);

		await _store.FlushSignalsAsync(ct).ConfigureAwait(true);
		Assert.Empty(_transport.Flattened);
		Assert.Equal(0, _transport.Attempts);
	}

	private static CreateWorkflowRequest Request(string instance) => new()
	{
		InstanceId = instance,
		ExecutionId = $"{instance}-exec",
		ExecutionCreatedAt = DateTime.UtcNow,
		Name = "UnknownOutcome",
		Version = "1.0",
		StartMessagePayload = "{}",
		DedupeStatuses = [],
	};

	private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, CancellationToken ct)
	{
		NpgsqlCommand command = new(sql, connection);
		await using (command.ConfigureAwait(false))
		{
			_ = await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
		}
	}

	/// <summary>Finds the backend of the create that waits on the lock.</summary>
	private async Task<int> WaitForBackendAsync(CancellationToken cancellationToken)
	{
		using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		timeout.CancelAfter(_wait);
		while (true)
		{
			NpgsqlCommand command = fixture.DataSource.CreateCommand(
				"SELECT pid FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock' AND query LIKE 'CALL WORKFLOW.SP_CREATE_WORKFLOW%'");
			await using (command.ConfigureAwait(false))
			{
				if (await command.ExecuteScalarAsync(timeout.Token).ConfigureAwait(false) is int pid)
				{
					return pid;
				}
			}

			await Task.Delay(TimeSpan.FromMilliseconds(20), timeout.Token).ConfigureAwait(false);
		}
	}

	private sealed class RecordingTransport : ISignalTransport
	{
		private readonly Lock _gate = new();

		private readonly List<(string Channel, string Payload)> _sent = [];

		private int _attempts;

		internal int Attempts => Volatile.Read(ref _attempts);

		internal IReadOnlyList<(string Channel, string Payload)> Flattened
		{
			get
			{
				lock (_gate)
				{
					return [.. _sent];
				}
			}
		}

		public Task SendAsync(IReadOnlyList<(string Channel, string Payload)> signals, CancellationToken cancellationToken = default)
		{
			_ = Interlocked.Increment(ref _attempts);
			lock (_gate)
			{
				_sent.AddRange(signals);
			}

			return Task.CompletedTask;
		}
	}
}
