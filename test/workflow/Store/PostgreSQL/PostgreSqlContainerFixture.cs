// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Berth.Modules.PostgreSql;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Starts a real PostgreSQL 16 container once per test collection, applies the <c>core</c> scripts and then the <c>workflow</c> scripts,
/// and exposes an <see cref="NpgsqlDataSource"/> every <see cref="PostgreSqlWorkflowStoreFactory"/>-created store in
/// the collection shares.
/// </summary>
/// <remarks>
/// <para>
/// A shared container keeps the conformance kit's per-test cost to a handful of statements against an
/// already-running server, rather than a fresh container per test — each test still gets full isolation via its
/// own uniquely-named hub (see <see cref="Conformance.WorkflowStoreConformanceTests.InitializeAsync"/>).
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
	Justification = "The executed text is this repo's own core and workflow schema scripts, read from disk, never user input.")]
public sealed class PostgreSqlContainerFixture : IAsyncLifetime
{
	private const string SOLUTION_FILE_NAME = "dotnet-projects.slnx";

	private readonly Func<CancellationToken, Task<DockerEngineStatus>> _engineProbe;

	private readonly Func<PostgreSqlContainer> _containerFactory;

	private PostgreSqlContainer? _container;

	private NpgsqlDataSource? _dataSource;

	private string? _connectionString;

	private string? _skipReason;

	/// <summary>Initializes a new instance of the <see cref="PostgreSqlContainerFixture"/> class that asks the real Docker engine and starts a real PostgreSQL container.</summary>
	public PostgreSqlContainerFixture()
		: this(DockerEngineProbe.CheckAsync, static () => new PostgreSqlBuilder("postgres:16-alpine").Build())
	{
	}

	/// <summary>Initializes a new instance of the <see cref="PostgreSqlContainerFixture"/> class with its engine probe and container supplied, so the skip and failure rules are testable without Docker.</summary>
	/// <param name="engineProbe">Reports whether a Docker engine answers.</param>
	/// <param name="containerFactory">Builds the container (it does not start it); asked only when an engine answers.</param>
	internal PostgreSqlContainerFixture(Func<CancellationToken, Task<DockerEngineStatus>> engineProbe, Func<PostgreSqlContainer> containerFactory)
	{
		ArgumentNullException.ThrowIfNull(engineProbe);
		ArgumentNullException.ThrowIfNull(containerFactory);

		_engineProbe = engineProbe;
		_containerFactory = containerFactory;
	}

	/// <summary>
	/// Gets the shared data source every store created against this fixture's container uses, or skips the calling test
	/// when no Docker engine answers.
	/// </summary>
	/// <value>The data source; the fixture owns it.</value>
	public NpgsqlDataSource DataSource => Require(_dataSource);

	/// <summary>
	/// Gets the raw connection string, credentials included, or skips the calling test when no Docker engine answers.
	/// </summary>
	/// <value>The connection string of the container's database.</value>
	/// <remarks>
	/// <strong>Not <see cref="DataSource"/>'s own <c>ConnectionString</c> property</strong> - Npgsql redacts the
	/// password there, safe for logging but not reusable to open a new connection. A consumer that needs to hand a
	/// connection string to code outside this fixture (e.g. a second host's own <c>AddNpgsqlDataSource</c> call,
	/// pointed at the same database) needs the credentials intact - confirmed the hard way: reusing
	/// <c>DataSource.ConnectionString</c> for that purpose fails with "No password has been provided but the
	/// backend requires one".
	/// </remarks>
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

		NpgsqlConnection setupConnection = new(_container.GetConnectionString());
		await using (setupConnection.ConfigureAwait(false))
		{
			await setupConnection.OpenAsync().ConfigureAwait(false);
			foreach (string schema in new[] { "core", "workflow" })
			{
				foreach (string script in await ReadSchemaScriptsAsync(schema).ConfigureAwait(false))
				{
					NpgsqlCommand command = new(script, setupConnection);
					await using (command.ConfigureAwait(false))
					{
						await command.ExecuteNonQueryAsync().ConfigureAwait(false);
					}
				}
			}
		}

		_connectionString = _container.GetConnectionString();
		_dataSource = new NpgsqlDataSourceBuilder(_connectionString).Build();
	}

	/// <summary>Reads the scripts of one schema of this repository, in the order of their numbers.</summary>
	/// <param name="schema">The schema's folder name under <c>database/postgresql</c>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the text of each script, lowest number first.</returns>
	public static async Task<IReadOnlyList<string>> ReadSchemaScriptsAsync(string schema, CancellationToken cancellationToken = default)
	{
		string folder = Path.Combine(FindRepositoryRoot(), "database", "postgresql", schema);
		string[] paths = [.. Directory.GetFiles(folder, "*.pgsql").OrderBy(static path => int.Parse(Path.GetFileName(path).Split('-')[0], CultureInfo.InvariantCulture))];
		if (paths.Length == 0)
		{
			throw new InvalidOperationException($"No schema script in '{folder}'.");
		}

		List<string> scripts = [];
		foreach (string path in paths)
		{
			scripts.Add(await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false));
		}

		return scripts;
	}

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
	/// <c>ProjectReferenceGraph.FindRepositoryRoot</c> in <c>test/architecture</c> — duplicated rather than
	/// referenced, since this project has no other reason to depend on the architecture test project.
	/// </summary>
	internal static string FindRepositoryRoot()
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
