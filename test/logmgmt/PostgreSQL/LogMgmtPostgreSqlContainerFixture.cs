// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt;

/// <summary>
/// Starts a real PostgreSQL 16 container once per test collection and applies <c>core.pgsql</c> then <c>logging.pgsql</c>,
/// exposing an <see cref="NpgsqlDataSource"/> every test in the collection shares.
/// </summary>
/// <remarks>
/// <para>
/// <c>logging.pgsql</c> verifies at load time that <c>core.pgsql</c> already ran, so the order matters here, not just
/// completeness.
/// </para>
/// <para>
/// The fixture tells a skip from a failure: when no Docker engine answers (<c>DockerEngineProbe</c>), nothing is
/// started and every test that asks for the database skips with the reason. When an engine answers and the container
/// cannot be started or prepared, the failure propagates and the tests of the collection fail.
/// </para>
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "Test fixture consumed via xUnit's ICollectionFixture, which requires a public type.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "The executed text is this repo's own core.pgsql/logging.pgsql schema scripts, read from disk, never user input.")]
public sealed class LogMgmtPostgreSqlContainerFixture : IAsyncLifetime
{
	private const string SOLUTION_FILE_NAME = "dotnet-projects.slnx";

	private readonly Func<CancellationToken, Task<DockerEngineStatus>> _engineProbe;

	private readonly Func<PostgreSqlContainer> _containerFactory;

	private PostgreSqlContainer? _container;

	private NpgsqlDataSource? _dataSource;

	private string? _skipReason;

	/// <summary>Initializes a new instance of the <see cref="LogMgmtPostgreSqlContainerFixture"/> class that asks the real Docker engine and starts a real PostgreSQL container.</summary>
	public LogMgmtPostgreSqlContainerFixture()
		: this(DockerEngineProbe.CheckAsync, static () => new PostgreSqlBuilder("postgres:16-alpine").Build())
	{
	}

	/// <summary>Initializes a new instance of the <see cref="LogMgmtPostgreSqlContainerFixture"/> class with its engine probe and container supplied, so the skip and failure rules are testable without Docker.</summary>
	/// <param name="engineProbe">Reports whether a Docker engine answers.</param>
	/// <param name="containerFactory">Builds the container (it does not start it); asked only when an engine answers.</param>
	internal LogMgmtPostgreSqlContainerFixture(Func<CancellationToken, Task<DockerEngineStatus>> engineProbe, Func<PostgreSqlContainer> containerFactory)
	{
		ArgumentNullException.ThrowIfNull(engineProbe);
		ArgumentNullException.ThrowIfNull(containerFactory);

		_engineProbe = engineProbe;
		_containerFactory = containerFactory;
	}

	/// <summary>Gets the shared data source every test in this fixture's collection uses, or skips the calling test when no Docker engine answers.</summary>
	/// <value>The data source; the fixture owns it.</value>
	public NpgsqlDataSource DataSource => Require(_dataSource);

	/// <inheritdoc/>
	public async ValueTask InitializeAsync()
	{
		DockerEngineStatus engine = await _engineProbe(CancellationToken.None).ConfigureAwait(false);
		if (!engine.IsAvailable)
		{
			_skipReason = engine.Reason ?? "No Docker engine is reachable.";
			return;
		}

		_container = _containerFactory();
		await _container.StartAsync().ConfigureAwait(false);

		NpgsqlConnection setupConnection = new(_container.GetConnectionString());
		await using (setupConnection.ConfigureAwait(false))
		{
			await setupConnection.OpenAsync().ConfigureAwait(false);
			foreach (string scriptName in new[] { "core.pgsql", "logging.pgsql" })
			{
				string script = await ReadSchemaScriptAsync(scriptName).ConfigureAwait(false);
				NpgsqlCommand command = new(script, setupConnection);
				await using (command.ConfigureAwait(false))
				{
					await command.ExecuteNonQueryAsync().ConfigureAwait(false);
				}
			}
		}

		_dataSource = NpgsqlDataSource.Create(_container.GetConnectionString());
	}

	/// <summary>Reads one of this repository's schema scripts.</summary>
	/// <param name="fileName">The script's file name under <c>database/postgresql</c>.</param>
	/// <param name="cancellationToken">A token to observe while reading.</param>
	/// <returns>A task completing with the script's text.</returns>
	public static Task<string> ReadSchemaScriptAsync(string fileName, CancellationToken cancellationToken = default)
		=> File.ReadAllTextAsync(Path.Combine(FindRepositoryRoot(), "database", "postgresql", fileName), cancellationToken);

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		// The field, not the property: the property skips or throws when no data source was built.
		if (_dataSource is not null)
		{
			await _dataSource.DisposeAsync().ConfigureAwait(false);
		}

		if (_container is not null)
		{
			await _container.DisposeAsync().ConfigureAwait(false);
		}
	}

	private T Require<T>(T? value)
		where T : class
	{
		if (_skipReason is not null)
		{
			Assert.Skip(_skipReason);
		}

		return value ?? throw new InvalidOperationException("The fixture has not been initialized.");
	}

	/// <summary>Walks up from the test assembly's output directory until <c>dotnet-projects.slnx</c> is found.</summary>
	private static string FindRepositoryRoot()
	{
		for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
		{
			if (File.Exists(Path.Combine(directory.FullName, SOLUTION_FILE_NAME)))
			{
				return directory.FullName;
			}
		}

		throw new InvalidOperationException($"Could not locate '{SOLUTION_FILE_NAME}' in any ancestor of '{AppContext.BaseDirectory}'.");
	}
}
