// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

using GoldBull.Berth.Modules.PostgreSql;

namespace GoldBull.Workflow.Store;

/// <summary>
/// A PostgreSQL 16 container with the schema scripts applied, and one started store on it with a change-feed watcher and a
/// waiting worker, so that every notification the database sends has a listener.
/// </summary>
/// <remarks>
/// The store is reached through its public interfaces and its registration only, so the same benchmark runs against
/// different versions of it. The scripts are read from the folder that holds <c>core/</c> and <c>workflow/</c>: the one the
/// environment variable <c>GOLDBULL_BENCHMARK_SCHEMA_DIR</c> names (an absolute path), or else <c>database/postgresql</c> of
/// this repository.
/// </remarks>
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "The executed text is schema scripts read from disk, never user input.")]
internal sealed class StoreEnvironment : IAsyncDisposable
{
	private const string SCHEMA_DIRECTORY_VARIABLE = "GOLDBULL_BENCHMARK_SCHEMA_DIR";

	private const int LISTENERS = 3;

	private static readonly TimeSpan _startTimeout = TimeSpan.FromSeconds(30);

	private readonly CancellationTokenSource _stopping = new();

	private PostgreSqlContainer? _container;

	private NpgsqlDataSource? _dataSource;

	private ServiceProvider? _services;

	private Task _watcher = Task.CompletedTask;

	private Task _worker = Task.CompletedTask;

	private long _changes;

	private StoreEnvironment()
	{
	}

	/// <summary>Gets the started store.</summary>
	/// <value>The store of this environment's own hub.</value>
	public IWorkflowStore Store { get; private set; } = null!;

	/// <summary>Gets the store's work-available signal.</summary>
	/// <value>The signal of <see cref="Store"/>.</value>
	public IWorkAvailableSignal Signal { get; private set; } = null!;

	/// <summary>Starts the server, applies the scripts and starts the store, its watcher and its worker.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the environment once its store is listening.</returns>
	public static async Task<StoreEnvironment> StartAsync(CancellationToken cancellationToken = default)
	{
		StoreEnvironment environment = new();
		try
		{
			await environment.StartCoreAsync(cancellationToken).ConfigureAwait(false);
			return environment;
		}
		catch
		{
			await environment.DisposeAsync().ConfigureAwait(false);
			throw;
		}
	}

	/// <summary>Vacuums and analyzes the database, so that what earlier work left behind does not add to a measurement.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that completes when the server has vacuumed.</returns>
	public async Task VacuumAsync(CancellationToken cancellationToken = default)
	{
		NpgsqlCommand command = _dataSource!.CreateCommand("VACUUM (ANALYZE)");
		await using (command.ConfigureAwait(false))
		{
			_ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		await _stopping.CancelAsync().ConfigureAwait(false);
		try
		{
			await Task.WhenAll(_watcher, _worker).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			// The watch and the wait end with the cancellation.
		}

		if (_services is not null)
		{
			// Disposes the store, which closes its listener connections.
			await _services.DisposeAsync().ConfigureAwait(false);
		}

		if (_dataSource is not null)
		{
			await _dataSource.DisposeAsync().ConfigureAwait(false);
		}

		if (_container is not null)
		{
			await _container.DisposeAsync().ConfigureAwait(false);
		}

		_stopping.Dispose();
		Console.WriteLine($"// Change signals received by the watcher: {Interlocked.Read(ref _changes)}");
	}

	private async Task StartCoreAsync(CancellationToken cancellationToken)
	{
		string scripts = Environment.GetEnvironmentVariable(SCHEMA_DIRECTORY_VARIABLE) is { Length: > 0 } folder
			? folder
			: Path.Combine(FindRepositoryRoot(), "database", "postgresql");
		Console.WriteLine($"// Schema scripts: {scripts}");

		// Testcontainers turns durability off by default. The later settings win, and a commit costs what it does on a real server.
		_container = new PostgreSqlBuilder("postgres:16-alpine")
			.WithCommand("-c", "fsync=on", "-c", "full_page_writes=on", "-c", "synchronous_commit=on")
			.Build();
		await _container.StartAsync(cancellationToken).ConfigureAwait(false);

		string connectionString = _container.GetConnectionString();
		_dataSource = NpgsqlDataSource.Create(connectionString);
		await ApplyScriptsAsync(_dataSource, scripts, cancellationToken).ConfigureAwait(false);

		ServiceCollection services = new();
		services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
		services.AddSingleton(_dataSource);
		services.AddPostgreSqlWorkflowStore(static options =>
		{
			options.HubName = "benchmark";
			options.LeaseDuration = TimeSpan.FromMinutes(5);
		});
		services.AddPostgreSqlWorkflowListenerDataSource(connectionString);
		_services = services.BuildServiceProvider();

		Store = _services.GetRequiredService<IWorkflowStore>();
		Signal = (IWorkAvailableSignal)Store;
		await Store.CreateIfNotExistsAsync(cancellationToken).ConfigureAwait(false);
		await Store.StartAsync(cancellationToken).ConfigureAwait(false);

		await StartWatcherAsync((IWorkflowChangeFeed)Store, cancellationToken).ConfigureAwait(false);
		await WaitForListenersAsync(cancellationToken).ConfigureAwait(false);
		_worker = Task.Run(() => WorkAsync(_stopping.Token), CancellationToken.None);
	}

	private static async Task ApplyScriptsAsync(NpgsqlDataSource dataSource, string folder, CancellationToken cancellationToken)
	{
		foreach (string schema in (string[])["core", "workflow"])
		{
			string[] paths =
			[
				.. Directory.GetFiles(Path.Combine(folder, schema), "*.pgsql")
					.OrderBy(static path => int.Parse(Path.GetFileName(path).Split('-')[0], CultureInfo.InvariantCulture)),
			];
			if (paths.Length == 0)
			{
				throw new InvalidOperationException($"No schema script in '{Path.Combine(folder, schema)}'.");
			}

			foreach (string path in paths)
			{
				NpgsqlCommand command = dataSource.CreateCommand(await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false));
				await using (command.ConfigureAwait(false))
				{
					_ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
				}
			}
		}
	}

	private async Task StartWatcherAsync(IWorkflowChangeFeed feed, CancellationToken cancellationToken)
	{
		// The first item of a watch says that it is live.
		TaskCompletionSource live = new(TaskCreationOptions.RunContinuationsAsynchronously);
		_watcher = Task.Run(
			async () =>
			{
				await foreach (WorkflowChange _ in feed.WatchAsync(new WorkflowChangeFilter(), _stopping.Token).ConfigureAwait(false))
				{
					Interlocked.Increment(ref _changes);
					live.TrySetResult();
				}
			},
			CancellationToken.None);

		Task first = await Task.WhenAny(live.Task, _watcher).WaitAsync(_startTimeout, cancellationToken).ConfigureAwait(false);
		await first.ConfigureAwait(false);
	}

	/// <summary>
	/// Waits until the server has the three listening sessions of the store, two for work and one for changes: it starts to
	/// listen in the background. Asks the server rather than sends a signal, so that scripts that signal nothing start too.
	/// </summary>
	private async Task WaitForListenersAsync(CancellationToken cancellationToken)
	{
		long started = Stopwatch.GetTimestamp();
		NpgsqlCommand command = _dataSource!.CreateCommand("SELECT count(*) FROM pg_stat_activity WHERE query LIKE 'LISTEN %' AND state = 'idle'");
		await using (command.ConfigureAwait(false))
		{
			while (await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is long listening && listening < LISTENERS)
			{
				if (Stopwatch.GetElapsedTime(started) >= _startTimeout)
				{
					throw new InvalidOperationException("The store did not start to listen.");
				}

				await Task.Delay(TimeSpan.FromMilliseconds(50), cancellationToken).ConfigureAwait(false);
			}
		}
	}

	private async Task WorkAsync(CancellationToken cancellationToken)
	{
		while (!cancellationToken.IsCancellationRequested)
		{
			await Signal.WaitForWorkAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(1), cancellationToken).ConfigureAwait(false);
		}
	}

	private static string FindRepositoryRoot()
	{
		for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
		{
			if (File.Exists(Path.Combine(directory.FullName, "dotnet-projects.slnx")))
			{
				return directory.FullName;
			}
		}

		throw new InvalidOperationException($"Could not locate 'dotnet-projects.slnx' in any ancestor of '{AppContext.BaseDirectory}'.");
	}
}
