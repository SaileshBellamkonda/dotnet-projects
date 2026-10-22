// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Store;

/// <summary>
/// Starts a real PostgreSQL 16 container once per test collection and applies <c>core.pgsql</c> then
/// <c>opsrotaplus.pgsql</c>, exposing an <see cref="NpgsqlDataSource"/> every test in the collection shares.
/// </summary>
/// <remarks>
/// <para>
/// <c>opsrotaplus.pgsql</c> self-validates at load time that <c>core.pgsql</c> already ran (checks for the
/// <c>core</c> schema, <c>core.update_audit_columns()</c>, <c>core.users</c>, etc.) - order matters here, not just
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
	Justification = "The executed text is this repo's own core.pgsql/opsrotaplus.pgsql schema scripts, read from disk, never user input.")]
public sealed class OpsRotaPlusPostgreSqlContainerFixture : IAsyncLifetime
{
	private const string SOLUTION_FILE_NAME = "dotnet-projects.slnx";

	private readonly Func<CancellationToken, Task<DockerEngineStatus>> _engineProbe;

	private readonly Func<PostgreSqlContainer> _containerFactory;

	private PostgreSqlContainer? _container;

	private NpgsqlDataSource? _dataSource;

	private string? _connectionString;

	private string? _skipReason;

	/// <summary>Initializes a new instance of the <see cref="OpsRotaPlusPostgreSqlContainerFixture"/> class that asks the real Docker engine and starts a real PostgreSQL container.</summary>
	public OpsRotaPlusPostgreSqlContainerFixture()
		: this(DockerEngineProbe.CheckAsync, static () => new PostgreSqlBuilder("postgres:16-alpine").Build())
	{
	}

	/// <summary>Initializes a new instance of the <see cref="OpsRotaPlusPostgreSqlContainerFixture"/> class with its engine probe and container supplied, so the skip and failure rules are testable without Docker.</summary>
	/// <param name="engineProbe">Reports whether a Docker engine answers.</param>
	/// <param name="containerFactory">Builds the container (it does not start it); asked only when an engine answers.</param>
	internal OpsRotaPlusPostgreSqlContainerFixture(Func<CancellationToken, Task<DockerEngineStatus>> engineProbe, Func<PostgreSqlContainer> containerFactory)
	{
		ArgumentNullException.ThrowIfNull(engineProbe);
		ArgumentNullException.ThrowIfNull(containerFactory);

		_engineProbe = engineProbe;
		_containerFactory = containerFactory;
	}

	/// <summary>Gets the shared data source every test in this fixture's collection uses, or skips the calling test when no Docker engine answers.</summary>
	/// <value>The data source; the fixture owns it.</value>
	public NpgsqlDataSource DataSource => Require(_dataSource);

	/// <summary>
	/// Gets the connection string of the container database, including its credentials and no search path, for a test
	/// that builds a data source of its own. Skips the calling test when no Docker engine answers.
	/// </summary>
	/// <value>The connection string.</value>
	public string ConnectionString => Require(_connectionString);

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

		string coreSql = await ReadSchemaScriptAsync("core.pgsql").ConfigureAwait(false);
		string opsRotaPlusSql = await ReadSchemaScriptAsync("opsrotaplus.pgsql").ConfigureAwait(false);

		NpgsqlConnection setupConnection = new(_container.GetConnectionString());
		await using (setupConnection.ConfigureAwait(false))
		{
			await setupConnection.OpenAsync().ConfigureAwait(false);

			NpgsqlCommand coreCommand = new(coreSql, setupConnection);
			await using (coreCommand.ConfigureAwait(false))
			{
				await coreCommand.ExecuteNonQueryAsync().ConfigureAwait(false);
			}

			NpgsqlCommand opsRotaPlusCommand = new(opsRotaPlusSql, setupConnection);
			await using (opsRotaPlusCommand.ConfigureAwait(false))
			{
				await opsRotaPlusCommand.ExecuteNonQueryAsync().ConfigureAwait(false);
			}
		}

		_connectionString = _container.GetConnectionString();
		NpgsqlDataSourceBuilder dataSourceBuilder = new(_connectionString);

		// Required for OpsRotaPlusDataOperations' JSONB-column reads (TOOL_CONFIG/CONDITIONS/METADATA, all mapped
		// to System.Text.Json.Nodes.JsonNode) - without it, Npgsql's default JsonSerializerOptions has no
		// TypeInfoResolver for an arbitrary reflection-based type and every read throws
		// "JsonTypeInfo metadata ... was not provided by TypeInfoResolver". Found by running
		// CreateAutomationRuleAsync + GetActiveAutomationRulesAsync against a real database for the first time -
		// see OpsRotaPlusDataOperations' own constructor remarks for the matching production-wiring requirement.
		dataSourceBuilder.EnableDynamicJson();

		_dataSource = dataSourceBuilder.Build();
	}

	/// <summary>Reads a schema script from the repository's <c>database/postgresql</c> directory.</summary>
	/// <param name="fileName">The file name of the script, for example <c>opsrotaplus.pgsql</c>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to monitor for cancellation requests.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the text of the script.</returns>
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

	/// <summary>
	/// Walks up from the test assembly's output directory until <c>dotnet-projects.slnx</c> is found, mirroring
	/// <c>Workflow.Store.PostgreSqlContainerFixture.FindRepositoryRoot</c> - duplicated rather than referenced,
	/// since this project has no other reason to depend on that one.
	/// </summary>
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
