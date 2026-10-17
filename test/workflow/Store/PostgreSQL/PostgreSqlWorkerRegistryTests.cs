// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Store;

/// <summary>
/// What removes a worker from the registry without the worker asking: deleting its hub, and maintenance once it has been
/// silent for longer than the retention. The provider-agnostic cases are in
/// <see cref="Conformance.WorkflowStoreConformanceTests"/>.
/// </summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="PostgreSqlCollection"/>.</param>
[Collection(nameof(PostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "The executed text is fixed and literal; every value is parameterized.")]
public sealed class PostgreSqlWorkerRegistryTests(PostgreSqlContainerFixture fixture) : IAsyncLifetime
{
	private PostgreSqlWorkflowStore _store = null!;

	private PostgreSqlWorkflowStore Store => _store;

	private IWorkflowWorkerRegistry Registry => _store;

	/// <inheritdoc/>
	public async ValueTask InitializeAsync()
	{
		PostgreSqlWorkflowStoreOptions options = new()
		{
			HubName = $"workers-{Guid.NewGuid():N}",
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
	public async Task DeleteAsync_LeavesNoWorkerRows()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await RegisterAsync("worker", ct).ConfigureAwait(true);
		Assert.Equal(1L, await CountRowsAsync(ct).ConfigureAwait(true));

		await Store.DeleteAsync(ct).ConfigureAwait(true);

		Assert.Equal(0L, await CountRowsAsync(ct).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RunMaintenanceAsync_RemovesOnlyTheWorkersSilentForLongerThanTheRetention()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await RegisterAsync("gone", ct).ConfigureAwait(true);
		await RegisterAsync("stale", ct).ConfigureAwait(true);
		await SilenceAsync("gone", TimeSpan.FromDays(2), ct).ConfigureAwait(true);
		await SilenceAsync("stale", TimeSpan.FromHours(1), ct).ConfigureAwait(true);

		Assert.True(await _store.RunMaintenanceAsync(ct).ConfigureAwait(true));

		IReadOnlyList<WorkflowWorkerInfo>? workers = await Registry.ListWorkersAsync(ct).ConfigureAwait(true);
		WorkflowWorkerInfo kept = Assert.Single(workers!);
		Assert.Equal("stale", kept.WorkerId);
		Assert.True(kept.IsStale);
	}

	private Task RegisterAsync(string workerId, CancellationToken cancellationToken)
		=> Registry.RegisterWorkerAsync(
			new WorkflowWorkerRegistration { WorkerId = workerId, HeartbeatInterval = TimeSpan.FromSeconds(30) },
			cancellationToken);

	/// <summary>Moves a worker's last heartbeat into the past.</summary>
	private async Task SilenceAsync(string workerId, TimeSpan silence, CancellationToken cancellationToken)
	{
		NpgsqlCommand silenceCommand = fixture.DataSource.CreateCommand("""
			UPDATE WORKFLOW.WORKERS SET LAST_HEARTBEAT_AT = CURRENT_TIMESTAMP - @SILENCE
			WHERE HUB = @HUB AND WORKER_ID = @WORKER_ID
			""");
		await using (silenceCommand.ConfigureAwait(false))
		{
			silenceCommand.Parameters.AddWithValue("SILENCE", silence);
			silenceCommand.Parameters.AddWithValue("HUB", _store.HubName);
			silenceCommand.Parameters.AddWithValue("WORKER_ID", workerId);
			Assert.Equal(1, await silenceCommand.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false));
		}
	}

	private async Task<long> CountRowsAsync(CancellationToken cancellationToken)
	{
		NpgsqlCommand count = fixture.DataSource.CreateCommand("SELECT COUNT(*) FROM WORKFLOW.WORKERS WHERE HUB = @HUB");
		await using (count.ConfigureAwait(false))
		{
			count.Parameters.AddWithValue("HUB", _store.HubName);
			return (long)(await count.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;
		}
	}
}
