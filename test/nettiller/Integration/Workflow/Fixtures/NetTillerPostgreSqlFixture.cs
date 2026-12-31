// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Berth.Images;

using GoldBull.Workflow.Store;

using GoldBull.Berth.Modules.PostgreSql;

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// The PostgreSQL server of the whole test assembly: one throwaway container per test run, started when the first test that needs a database asks for it, and a hub of its own
/// for each host a test builds (see <see cref="WorkflowIntegrationHost"/>), so tests can never see each other's workflows.
/// </summary>
/// <remarks>
/// <para>
/// The fixture never throws, and it tells a skip from a failure. The tier needs no switch: <c>DockerEngineProbe</c> pings the Docker engine once per process, and when none answers the
/// tests skip with that reason, which is the only skip there is. When an engine answers, whatever goes wrong while the container is started or prepared (no image that can be pulled,
/// the resource reaper of Testcontainers cannot connect, a timeout) is a failure: the tier was available, and hiding a container that cannot start as a skip would let the whole tier
/// disappear unnoticed. On WSL with a Docker socket that Windows exposes (Rancher Desktop), Testcontainers connects to the wrong host and stalls until its reaper times out; the fix is
/// the Testcontainers setting <c>TESTCONTAINERS_HOST_OVERRIDE=127.0.0.1</c> in the environment, which every reason names. This code never sets it.
/// </para>
/// <para>
/// The image is <c>postgres:16-alpine</c> unless the environment variable <c>NETTILLER_IT_POSTGRES_IMAGE</c> names another one: a blank or missing value means the default, a padded one is trimmed, and
/// one that is not a container image reference is a failure, decided before Docker is contacted (parsing a reference needs no daemon, so a malformed value is a mistake in the developer's setup,
/// which a skip would hide).
/// </para>
/// <para>
/// It is an assembly fixture, not a collection fixture, so classes that run in parallel (the Port/Down matrices) and classes that run one after the other (the ContainerLab labs)
/// share the one container. <see cref="InitializeAsync"/> is deliberately empty: a run that filters the Docker tiers out never touches Docker. The container, the engine probe and the
/// time limit come in through the internal constructor (<see cref="IPostgreSqlServer"/>), so what the fixture does when no engine answers, or when the container cannot be started, is
/// testable without Docker.
/// </para>
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects the fixture into the constructor of public test classes, which forces it to be public.")]
public sealed class NetTillerPostgreSqlFixture : IAsyncLifetime
{
	private const string IMAGE_VARIABLE = "NETTILLER_IT_POSTGRES_IMAGE";

	private const string DEFAULT_IMAGE = "postgres:16-alpine";

	private static readonly TimeSpan _defaultStartTimeout = TimeSpan.FromSeconds(120);

	private static readonly TimeSpan _disposeTimeout = TimeSpan.FromSeconds(30);

	private readonly Func<string, string?> _environment;

	private readonly Func<CancellationToken, Task<DockerEngineStatus>> _engineProbe;

	private readonly Func<string, IPostgreSqlServer> _serverFactory;

	private readonly TimeSpan _startTimeout;

	private readonly Lock _sync = new();

	private Task<PostgreSqlResolution>? _resolution;

	private IPostgreSqlServer? _server;

	/// <summary>Initializes a new instance of the <see cref="NetTillerPostgreSqlFixture"/> class that reads the real environment, asks the real Docker engine and starts a real PostgreSQL container.</summary>
	public NetTillerPostgreSqlFixture()
		: this(Environment.GetEnvironmentVariable, DockerEngineProbe.CheckAsync, static image => new ContainerPostgreSqlServer(image), _defaultStartTimeout)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="NetTillerPostgreSqlFixture"/> class with its environment, Docker engine probe, server and start time limit supplied, so the resolution rules are testable without touching the process environment or Docker.</summary>
	/// <param name="environment">Reads an environment variable; <see langword="null"/> when it is not set. There is no default on purpose: a test that forgot it would read the real environment.</param>
	/// <param name="engineProbe">Reports whether a Docker engine answers (asked only when the image setting is valid).</param>
	/// <param name="serverFactory">Creates the server from its image (it does not start it); asked only when an engine answers.</param>
	/// <param name="startTimeout">How long starting and preparing the server may take.</param>
	internal NetTillerPostgreSqlFixture(Func<string, string?> environment, Func<CancellationToken, Task<DockerEngineStatus>> engineProbe, Func<string, IPostgreSqlServer> serverFactory, TimeSpan startTimeout)
	{
		ArgumentNullException.ThrowIfNull(environment);
		ArgumentNullException.ThrowIfNull(engineProbe);
		ArgumentNullException.ThrowIfNull(serverFactory);

		_environment = environment;
		_engineProbe = engineProbe;
		_serverFactory = serverFactory;
		_startTimeout = startTimeout;
	}

	/// <inheritdoc/>
	public ValueTask InitializeAsync() => ValueTask.CompletedTask; // Deliberately empty: nothing may start before a test that needs PostgreSQL asks for it.

	/// <summary>
	/// Looks for the server, on the first call only. Later calls, from any test, share the result.
	/// </summary>
	/// <param name="cancellationToken">A token that abandons waiting for the result; the start itself continues, bounded by its own time limit.</param>
	/// <returns>The resolution: ready, why it cannot be provided (a skip), or why it is broken (a failure).</returns>
	internal Task<PostgreSqlResolution> ResolveAsync(CancellationToken cancellationToken = default)
	{
		Task<PostgreSqlResolution> resolution;
		lock (_sync)
		{
			_resolution ??= Task.Run(() => FindAsync(), CancellationToken.None);
			resolution = _resolution;
		}

		return resolution.WaitAsync(cancellationToken);
	}

	/// <summary>
	/// Returns the data source of the server for a test, or ends the test: skipped, with the reason, when no Docker engine answers, and failed when the container cannot be
	/// started on an engine that answers.
	/// </summary>
	/// <returns>The data source; the fixture owns it.</returns>
	internal async Task<NpgsqlDataSource> RequireDataSourceAsync()
	{
		PostgreSqlResolution resolution = await ResolveAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
		return resolution.Require();
	}

	/// <summary>Starts a host for a test over the shared server, with a hub of its own; the test disposes it.</summary>
	/// <param name="options">The host options; <see langword="null"/> for the defaults.</param>
	/// <param name="cancellationToken">A token that abandons the start.</param>
	/// <returns>The running host.</returns>
	internal async Task<WorkflowIntegrationHost> StartHostAsync(WorkflowHostOptions? options = null, CancellationToken cancellationToken = default)
	{
		NpgsqlDataSource dataSource = await RequireDataSourceAsync().ConfigureAwait(false);
		return await WorkflowIntegrationHost.StartAsync(dataSource, options, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		Task<PostgreSqlResolution>? resolution;
		IPostgreSqlServer? server;
		lock (_sync)
		{
			resolution = _resolution;
			server = _server;
		}

		if (resolution is null)
		{
			return;
		}

		try
		{
			// A start that is still running at the end of the run is given a moment, then abandoned; the reaper removes its container.
			_ = await resolution.WaitAsync(_disposeTimeout).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			// The search never faults (see FindAsync), so this is the wait that ran out; either way disposal is best effort and must not fail the run.
			_ = ex;
		}

		if (server is null)
		{
			return;
		}

		try
		{
			await server.DisposeAsync().AsTask().WaitAsync(_disposeTimeout).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			// Disposal is best effort; Ryuk removes the container when the test process ends.
			_ = ex;
		}
	}

	/// <summary>Chooses the image of the container from the value of <c>NETTILLER_IT_POSTGRES_IMAGE</c>: a blank or missing value means the default image, a padded one is trimmed, and one that is not a container image reference is reported.</summary>
	/// <param name="configured">The value of the setting; <see langword="null"/> when it is not set.</param>
	/// <returns>The image, and why it cannot be used (<see langword="null"/> when it can).</returns>
	internal static (string Image, string? Problem) ResolveImage(string? configured)
	{
		string image = string.IsNullOrWhiteSpace(configured) ? DEFAULT_IMAGE : configured.Trim();
		try
		{
			_ = new DockerImage(image);
		}
		catch (ArgumentException ex)
		{
			// Not a Docker problem: parsing a reference needs no daemon, so a value that does not parse is a mistake in the developer's setup, and a skip would hide it.
			return (image, $"{IMAGE_VARIABLE} is set to '{image}', which is not a valid container image reference ({Describe(ex)}). Unset it to use the default image ({DEFAULT_IMAGE}).");
		}

		return (image, null);
	}

	private static string Describe(Exception exception) => exception is OperationCanceledException
		? "timed out"
		: exception.GetType().Name + ": " + exception.Message.Split('\n')[0].Trim();

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The fixture must never throw: whatever goes wrong becomes the reason the server is reported unavailable (no engine) or failed (an engine that answers but a server that cannot be used), so the test methods end accordingly.")]
	private async Task<PostgreSqlResolution> FindAsync()
	{
		string image;
		DockerEngineStatus engine;
		try
		{
			string? imageProblem;
			(image, imageProblem) = ResolveImage(_environment(IMAGE_VARIABLE));
			if (imageProblem is not null)
			{
				return PostgreSqlResolution.Failed(imageProblem);
			}

			// Only now is Docker asked about: a malformed image setting never needs the engine. No engine is the one thing that makes this tier a skip.
			engine = await _engineProbe(CancellationToken.None).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			return PostgreSqlResolution.Failed($"Looking for a PostgreSQL server failed unexpectedly ({Describe(ex)}).");
		}

		if (!engine.IsAvailable)
		{
			return PostgreSqlResolution.Unavailable(engine.Reason ?? "No Docker engine is reachable.");
		}

		IPostgreSqlServer server = _serverFactory(image);
		lock (_sync)
		{
			_server = server;
		}

		try
		{
			using CancellationTokenSource limit = new(_startTimeout);
			await server.StartAsync(limit.Token).ConfigureAwait(false);
			return PostgreSqlResolution.Ready(server.DataSource);
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			return PostgreSqlResolution.Failed($"A Docker engine answers, but the PostgreSQL container could not be started or prepared ({Describe(ex)}). If Docker is running and Testcontainers fails with 'Initialization has been cancelled' (its resource reaper is unreachable, which happens on WSL when the Docker socket is shared from Windows, for example Rancher Desktop), or the published port is not reachable from this machine, set {DockerEngineProbe.HOST_OVERRIDE_HINT} in the environment.");
		}
	}
}

/// <summary>A PostgreSQL server the <see cref="NetTillerPostgreSqlFixture"/> starts, owns and disposes.</summary>
internal interface IPostgreSqlServer : IAsyncDisposable
{
	/// <summary>Gets the data source of the started server.</summary>
	NpgsqlDataSource DataSource { get; }

	/// <summary>Starts the server and prepares its schema.</summary>
	/// <param name="cancellationToken">A token that abandons the start.</param>
	/// <returns>A task that completes when the server accepts workflow hosts.</returns>
	Task StartAsync(CancellationToken cancellationToken);
}

/// <summary>The result of <see cref="NetTillerPostgreSqlFixture.ResolveAsync"/>: whether a PostgreSQL server can be used, and why not when it cannot.</summary>
/// <param name="DataSource">The data source of the server; <see langword="null"/> when none can be used.</param>
/// <param name="IsFailure">Whether the server is broken and not merely unavailable: a Docker engine answers, but the container cannot be used.</param>
/// <param name="Reason">Why no server can be used; <see langword="null"/> when one can.</param>
internal sealed record PostgreSqlResolution(NpgsqlDataSource? DataSource, bool IsFailure, string? Reason)
{
	/// <summary>
	/// Returns the data source, or ends the calling test: skipped, with the reason, when no Docker engine answers, and failed when an engine answers but the container cannot be used.
	/// Only a test (or a test class's <c>InitializeAsync</c>) may call it: xunit reports a skip thrown by a class fixture's own <c>InitializeAsync</c> as a failure, so a class fixture
	/// keeps the resolution and calls this from the property its tests read.
	/// </summary>
	/// <returns>The data source; the test is skipped or failed (this never returns) otherwise.</returns>
	public NpgsqlDataSource Require()
	{
		if (IsFailure)
		{
			Assert.Fail(Reason ?? "The PostgreSQL server is not usable.");
		}

		Assert.SkipUnless(DataSource is not null, Reason ?? "No PostgreSQL server is available.");
		return DataSource!;
	}

	/// <summary>Creates the resolution of a usable server.</summary>
	/// <param name="dataSource">The data source.</param>
	/// <returns>The resolution.</returns>
	public static PostgreSqlResolution Ready(NpgsqlDataSource dataSource) => new(dataSource, false, null);

	/// <summary>Creates the resolution of a missing server, to be reported as a skip: no Docker engine answers.</summary>
	/// <param name="reason">Why there is no server.</param>
	/// <returns>The resolution.</returns>
	public static PostgreSqlResolution Unavailable(string reason) => new(null, false, reason);

	/// <summary>Creates the resolution of a broken server, to be reported as a failure: an engine answers, but the container cannot be used.</summary>
	/// <param name="reason">Why the server is broken.</param>
	/// <returns>The resolution.</returns>
	public static PostgreSqlResolution Failed(string reason) => new(null, true, reason);
}

/// <summary>The real server: a throwaway PostgreSQL container of the chosen image with the core and workflow schemas applied, plus one warm-up host.</summary>
/// <param name="image">The container image reference.</param>
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "The executed text is this repo's own core and workflow schema scripts, read from disk, never user input.")]
internal sealed class ContainerPostgreSqlServer(string image) : IPostgreSqlServer
{
	private const string SOLUTION_FILE_NAME = "dotnet-projects.slnx";

	private const int MAXIMUM_CONNECTIONS = 1000;

	private PostgreSqlContainer? _container;

	private NpgsqlDataSource? _dataSource;

	/// <inheritdoc/>
	public NpgsqlDataSource DataSource => _dataSource ?? throw new InvalidOperationException("The server has not been started.");

	/// <inheritdoc/>
	public async Task StartAsync(CancellationToken cancellationToken)
	{
		// The hosts of the tests that run in parallel open more connections together than the 100 that PostgreSQL accepts by default.
		PostgreSqlContainer container = new PostgreSqlBuilder(image).WithCommand("-c", $"max_connections={MAXIMUM_CONNECTIONS}").Build();
		_container = container;
		await container.StartAsync(cancellationToken).ConfigureAwait(false);

		string repositoryRoot = FindRepositoryRoot();
		List<string> scripts = [];
		foreach (string schema in new[] { "core", "workflow" })
		{
			// The number before the first '-' is the order of a schema's scripts.
			string[] paths = [.. Directory.GetFiles(Path.Combine(repositoryRoot, "database", "postgresql", schema), "*.pgsql")
				.OrderBy(static path => int.Parse(Path.GetFileName(path).Split('-')[0], CultureInfo.InvariantCulture))];
			if (paths.Length == 0)
			{
				throw new InvalidOperationException($"No script for the schema '{schema}'.");
			}

			foreach (string path in paths)
			{
				scripts.Add(await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false));
			}
		}

		string connectionString = container.GetConnectionString();
		NpgsqlConnection setupConnection = new(connectionString);
		await using (setupConnection.ConfigureAwait(false))
		{
			await setupConnection.OpenAsync(cancellationToken).ConfigureAwait(false);
			foreach (string script in scripts)
			{
				NpgsqlCommand command = new(script, setupConnection);
				await using (command.ConfigureAwait(false))
				{
					_ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
				}
			}
		}

		_dataSource = new NpgsqlDataSourceBuilder(connectionString).Build();

		// Creating the schema of a hub ensures the monthly partitions with a check followed by a create and no lock between them, so two hosts that start for the first time
		// together can both try to create the same partition. One host built here, before any test, creates them once.
		WorkflowIntegrationHost warmUp = await WorkflowIntegrationHost.StartAsync(_dataSource, new WorkflowHostOptions { StartWorker = false }, cancellationToken).ConfigureAwait(false);
		await warmUp.DisposeAsync().ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		if (_dataSource is not null)
		{
			await _dataSource.DisposeAsync().ConfigureAwait(false);
		}

		if (_container is not null)
		{
			await _container.DisposeAsync().ConfigureAwait(false);
		}
	}

	/// <summary>Walks up from the test assembly's output directory until <c>dotnet-projects.slnx</c> is found: the schema scripts live in the <c>database</c> folder next to it.</summary>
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
