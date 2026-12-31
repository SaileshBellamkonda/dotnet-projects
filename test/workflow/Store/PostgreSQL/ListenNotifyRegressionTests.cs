// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Regression coverage for a real bug: <c>PostgreSqlWorkflowStore</c>'s dedicated <c>LISTEN</c> connection used to be
/// built from <see cref="NpgsqlDataSource.ConnectionString"/>, which omits the password unless the original
/// connection string set <c>Persist Security Info=true</c> — so it failed SASL/SCRAM authentication against any
/// password-protected server, forever, on every reconnect attempt. Correctness survived (the store falls back to
/// polling), but the low-latency signal path was completely broken. <see cref="PostgreSqlContainerFixture"/>'s
/// container is itself password-protected (the Berth PostgreSQL module's default credentials), which is exactly
/// the condition that triggers the bug — this test would have failed before the fix.
/// </summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="PostgreSqlCollection"/>.</param>
[Collection(nameof(PostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "The executed text is a fixed, literal statement; the hub name is passed as a bind parameter.")]
public sealed class ListenNotifyRegressionTests(PostgreSqlContainerFixture fixture)
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WaitForWorkAsync_WhenNotifiedOverAPasswordProtectedConnection_UnblocksPromptlyWithNoConnectionLostWarning()
	{
		string hubName = $"conformance-listennotify-{Guid.NewGuid():N}";
		RecordingLogger<PostgreSqlWorkflowStore> logger = new();
		PostgreSqlWorkflowStoreOptions options = new() { HubName = hubName, EnableListenNotify = true };
		PostgreSqlWorkflowStore store = new(fixture.DataSource, Options.Create(options), logger);
		await using (store.ConfigureAwait(false))
		{
			await store.StartAsync(TestContext.Current.CancellationToken);

			// Give the LISTEN loop time to open its connection and register LISTEN before the NOTIFY fires.
			await Task.Delay(TimeSpan.FromMilliseconds(500), TestContext.Current.CancellationToken);

			// 3 seconds is deliberately shorter than PostgreSqlWorkflowStore's private 5-to-7-second (jittered) reconnect delay: if
			// LISTEN is broken, the loop's own error-path SignalWaiters call (fired on its next failed reconnect
			// attempt) would otherwise complete this wait "successfully" for the wrong reason, masking the bug.
			// With a 3-second timeout, a still-broken LISTEN instead falls through to WaitForWorkAsync's own
			// internal timeout — completing in ~3s, not the sub-second window the assertion below requires.
			Task waitTask = store.WaitForWorkAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken);

			NpgsqlConnection notifyConnection = fixture.DataSource.CreateConnection();
			await using (notifyConnection.ConfigureAwait(false))
			{
				await notifyConnection.OpenAsync(TestContext.Current.CancellationToken);

				NpgsqlCommand command = new("SELECT PG_NOTIFY(WORKFLOW.FN_NOTIFY_CHANNEL(@P_HUB, FALSE), 'regression-test');", notifyConnection);
				await using (command.ConfigureAwait(false))
				{
					command.Parameters.AddWithValue("P_HUB", hubName);
					await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
				}
			}

			Stopwatch stopwatch = Stopwatch.StartNew();
			await waitTask.ConfigureAwait(true);
			stopwatch.Stop();

			await store.StopAsync(isForced: true, TestContext.Current.CancellationToken);

			Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(1), $"Expected WaitForWorkAsync to unblock via LISTEN/NOTIFY promptly; took {stopwatch.Elapsed}.");
		}

		Assert.DoesNotContain(logger.Entries, entry => entry == LogLevel.Warning);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Listeners_OfARegisteredStore_HoldNoConnectionOfTheMainPool()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		// The two pools are told apart in pg_stat_activity by the name their connections give.
		string mainPool = $"main-{Guid.NewGuid():N}";
		string listenerPool = $"listen-{Guid.NewGuid():N}";
		ServiceCollection services = new();
		services.AddSingleton<ILogger<PostgreSqlWorkflowStore>>(NullLogger<PostgreSqlWorkflowStore>.Instance);
		// Two connections: the two work-available listeners alone would take both.
		services.AddSingleton(_ => NpgsqlDataSource.Create($"{fixture.ConnectionString};Maximum Pool Size=2;Timeout=5;Application Name={mainPool}"));
		services.AddPostgreSqlWorkflowStore(options => options.HubName = $"listener-pool-{Guid.NewGuid():N}");
		services.AddPostgreSqlWorkflowListenerDataSource($"{fixture.ConnectionString};Application Name={listenerPool}");

		ServiceProvider provider = services.BuildServiceProvider();
		await using (provider.ConfigureAwait(true))
		{
			PostgreSqlWorkflowStore store = provider.GetRequiredService<PostgreSqlWorkflowStore>();
			Assert.Contains("Maximum Pool Size=4", store.ListenerDataSource!.ConnectionString, StringComparison.Ordinal);

			await store.StartAsync(ct);
			using CancellationTokenSource watching = CancellationTokenSource.CreateLinkedTokenSource(ct);
			IAsyncEnumerator<WorkflowChange> changes = ((IWorkflowChangeFeed)store).WatchAsync(new WorkflowChangeFilter(), watching.Token).GetAsyncEnumerator(watching.Token);
			Task<bool> next = changes.MoveNextAsync().AsTask();

			// The workflow and entity work signals and the change feed: one listening connection each.
			(long ofTheMainPool, long ofTheListenerPool) = await WaitForListenersAsync(mainPool, listenerPool, 3, ct);
			Assert.Equal(0, ofTheMainPool);
			Assert.Equal(3, ofTheListenerPool);

			await store.CreateIfNotExistsAsync(ct);

			await watching.CancelAsync();
			await Task.WhenAny(next);
			await changes.DisposeAsync();
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Listeners_WithoutADataSourceOfTheirOwn_UseTheMainOne_AndSayItOnce()
	{
		RecordingLogger<PostgreSqlWorkflowStore> logger = new();
		PostgreSqlWorkflowStore store = new(fixture.DataSource, Options.Create(new PostgreSqlWorkflowStoreOptions { HubName = $"listener-fallback-{Guid.NewGuid():N}" }), logger);
		await using (store.ConfigureAwait(false))
		{
			await store.StartAsync(TestContext.Current.CancellationToken);
			await store.StopAsync(isForced: true, TestContext.Current.CancellationToken);
			await store.StartAsync(TestContext.Current.CancellationToken);
		}

		Assert.Single(logger.Entries, LogLevel.Information);
	}

	/// <summary>Waits until that many connections of the two pools are listening, and counts them by pool.</summary>
	private async Task<(long OfTheMainPool, long OfTheListenerPool)> WaitForListenersAsync(string mainPool, string listenerPool, int listeners, CancellationToken cancellationToken)
	{
		Stopwatch waited = Stopwatch.StartNew();
		while (true)
		{
			NpgsqlCommand command = fixture.DataSource.CreateCommand("""
				SELECT count(*) FILTER (WHERE application_name = @main), count(*) FILTER (WHERE application_name = @listener)
				FROM pg_stat_activity
				WHERE application_name IN (@main, @listener) AND query LIKE 'LISTEN %' AND state = 'idle'
				""");
			await using (command.ConfigureAwait(false))
			{
				_ = command.Parameters.AddWithValue("main", mainPool);
				_ = command.Parameters.AddWithValue("listener", listenerPool);
				NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
				await using (reader.ConfigureAwait(false))
				{
					Assert.True(await reader.ReadAsync(cancellationToken).ConfigureAwait(false));
					long ofTheMainPool = reader.GetInt64(0);
					long ofTheListenerPool = reader.GetInt64(1);
					if (ofTheMainPool + ofTheListenerPool >= listeners)
					{
						return (ofTheMainPool, ofTheListenerPool);
					}

					Assert.True(waited.Elapsed < TimeSpan.FromSeconds(30), $"Only {ofTheMainPool + ofTheListenerPool} of {listeners} connections came to listen.");
				}
			}

			await Task.Delay(TimeSpan.FromMilliseconds(50), cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>
	/// A minimal <see cref="ILogger{TCategoryName}"/> that records every logged level, so a test can assert on
	/// what — if anything — was logged without pulling in a mocking library for a single capture.
	/// </summary>
	/// <typeparam name="T">The logger's category type.</typeparam>
	private sealed class RecordingLogger<T> : ILogger<T>
	{
		public List<LogLevel> Entries { get; } = [];

		public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
			Entries.Add(logLevel);
	}
}
