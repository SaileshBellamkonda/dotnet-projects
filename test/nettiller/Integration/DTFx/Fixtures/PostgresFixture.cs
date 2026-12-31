// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Berth.Images;

using Npgsql;

using GoldBull.Berth.Modules.PostgreSql;

namespace GoldBull.Integration.NetTiller.DTFx;

/// <summary>
/// The PostgreSQL server of the Postgres tier: one throwaway container per test run (started when the first Docker-tagged test asks for it), and a database of its own for
/// each host that a test builds, so tests can never see each other's orchestrations.
/// </summary>
/// <remarks>
/// <para>
/// The fixture never throws, and it tells a skip from a failure. The tier needs no switch: <see cref="DockerEngineProbe"/> pings the Docker engine once per process, and when none answers the
/// tests skip with that reason, which is the only skip there is. When an engine answers, whatever goes wrong while the container is started (no image that can be pulled, Testcontainers'
/// resource reaper cannot connect, a timeout) is a failure: the tier was available, and hiding a container that cannot start as a skip would let the whole tier disappear unnoticed. A container
/// that started but does not accept a connection (retried for a moment while the server settles) is a failure for the same reason. A <c>NETTILLER_IT_POSTGRES_IMAGE</c> that is
/// not a container image reference is a failure too, decided before Docker is contacted (parsing a reference needs no daemon, so it is a mistake in the developer's setup, which a skip
/// would hide); a blank value means the default image, and the variable replaces the image. On WSL with a Docker socket that Windows exposes (Rancher Desktop), Testcontainers connects to the wrong host and
/// stalls until its reaper times out; the fix is the Testcontainers setting <c>TESTCONTAINERS_HOST_OVERRIDE=127.0.0.1</c> in the environment, which every reason names. This code never sets it.
/// A fault inside the fixture itself (the environment cannot be read, the container misbehaves in a way no Docker outage explains) is a failure as well, never a skip and never a faulted task:
/// only a machine with no Docker engine may skip the tests.
/// </para>
/// <para>
/// The container has no fixed name (Testcontainers names it and its reaper removes it, also when the test process is killed) and carries the label
/// <c>goldbull.nettiller.it=dtfx-postgres-tests</c>. The container, the connection probe and the timings come in through the internal constructor (<see cref="IPostgresContainer"/>), so what the
/// fixture does when the container cannot be created, started or reached is testable without Docker or a server.
/// </para>
/// <para>
/// The container's own start (<see cref="IPostgresContainer.StartAsync"/>) is bounded by its own fixed, generous time limit, not by the constructor's <c>stepTimeout</c> (which only bounds the
/// connection-reachability retries once the container is running, in <see cref="WaitUntilReachableAsync"/>): starting a container can take far longer than one connection attempt (pulling a large
/// image, engine start-up), so shortening this limit for a test would risk a flaky failure against a real, slow Docker pull, and it is deliberately not exposed the way <c>stepTimeout</c> is. What a
/// hermetic test proves instead, without waiting out the real duration, is that a bounded token (not <see cref="CancellationToken.None"/>) reaches the container's start at all.
/// </para>
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects the fixture into the constructor of public test classes, which forces it to be public.")]
public sealed class PostgresFixture : IAsyncLifetime
{
	private const string IMAGE_VARIABLE = "NETTILLER_IT_POSTGRES_IMAGE";

	private const string DEFAULT_IMAGE = "postgres:16-alpine";

	private const string HOST_OVERRIDE_HINT = DockerEngineProbe.HOST_OVERRIDE_HINT;

	private static readonly TimeSpan _startTimeout = TimeSpan.FromSeconds(120);

	private static readonly TimeSpan _defaultStepTimeout = TimeSpan.FromSeconds(30);

	private static readonly TimeSpan _defaultRetryDelay = TimeSpan.FromMilliseconds(500);

	private static readonly TimeSpan _disposeTimeout = TimeSpan.FromSeconds(30);

	private readonly Func<string, string?> _environment;

	private readonly Func<CancellationToken, Task<DockerEngineStatus>> _engineProbe;

	private readonly Func<string, IPostgresContainer> _containerFactory;

	private readonly Func<string, CancellationToken, Task> _open;

	private readonly TimeSpan _stepTimeout;

	private readonly TimeSpan _retryDelay;

	private readonly Lock _sync = new();

	private Task<PostgresResolution>? _resolution;

	private IPostgresContainer? _container;

	/// <summary>Initializes a new instance of the <see cref="PostgresFixture"/> class that reads the real environment and asks the real Docker engine.</summary>
	public PostgresFixture()
		: this(Environment.GetEnvironmentVariable, DockerEngineProbe.CheckAsync)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="PostgresFixture"/> class with its environment, Docker engine probe, container and connection probe supplied, so the resolution rules are testable without touching the process environment, Docker or a server.</summary>
	/// <param name="environment">Reads an environment variable; <see langword="null"/> when it is not set.</param>
	/// <param name="engineProbe">Reports whether a Docker engine answers (asked only when the image setting is valid). There is no default on purpose: a test that forgot it would reach for the real engine.</param>
	/// <param name="containerFactory">Creates the container from its image (it does not start it); <see langword="null"/> for a Testcontainers container that carries the label <c>goldbull.nettiller.it=dtfx-postgres-tests</c>.</param>
	/// <param name="open">Opens (and closes) one connection from a connection string; <see langword="null"/> for a real Npgsql connection.</param>
	/// <param name="stepTimeout">How long reaching the server may take in all, retries included; <see langword="null"/> for 30 seconds.</param>
	/// <param name="retryDelay">The pause between two attempts to reach the server; <see langword="null"/> for 500 milliseconds.</param>
	internal PostgresFixture(
		Func<string, string?> environment,
		Func<CancellationToken, Task<DockerEngineStatus>> engineProbe,
		Func<string, IPostgresContainer>? containerFactory = null,
		Func<string, CancellationToken, Task>? open = null,
		TimeSpan? stepTimeout = null,
		TimeSpan? retryDelay = null)
	{
		ArgumentNullException.ThrowIfNull(environment);
		ArgumentNullException.ThrowIfNull(engineProbe);

		_environment = environment;
		_engineProbe = engineProbe;
		_containerFactory = containerFactory ?? CreateDockerContainer;
		_open = open ?? OpenConnectionAsync;
		_stepTimeout = stepTimeout ?? _defaultStepTimeout;
		_retryDelay = retryDelay ?? _defaultRetryDelay;
	}

	/// <inheritdoc/>
	public ValueTask InitializeAsync() => ValueTask.CompletedTask; // Deliberately empty: nothing may start before a test that needs PostgreSQL asks for it.

	/// <summary>
	/// Returns the connection string of a new, empty database on the server for a test, or ends the test: skipped, with the reason, when no Docker engine answers, and failed when the
	/// container cannot be started on an engine that answers, the server started but cannot be connected to, or the image setting is not an image reference.
	/// </summary>
	/// <returns>The connection string of the new database.</returns>
	internal async Task<string> RequireDatabaseAsync()
	{
		PostgresResolution resolution = await ResolveAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
		if (resolution.AdminConnectionString is null)
		{
			if (resolution.IsFailure)
			{
				Assert.Fail(resolution.Reason ?? "The PostgreSQL server is not usable.");
			}

			Assert.Skip(resolution.Reason ?? "No PostgreSQL server is available.");
		}

		return await CreateDatabaseAsync(resolution.AdminConnectionString!, TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		Task<PostgresResolution>? resolution;
		lock (_sync)
		{
			resolution = _resolution;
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

		IPostgresContainer? container = _container;
		if (container is null)
		{
			return;
		}

		try
		{
			await container.DisposeAsync().AsTask().WaitAsync(_disposeTimeout).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			// Disposal is best effort; Ryuk removes the container when the test process ends.
			_ = ex;
		}
	}

	private static string Describe(Exception exception) => exception is OperationCanceledException
		? "timed out"
		: exception.GetType().Name + ": " + exception.Message.Split('\n')[0].Trim();

	private static string StartedHint() =>
		$"If the container's published port is not reachable from this machine (a Docker daemon on another host, or one that WSL shares from Windows), set {HOST_OVERRIDE_HINT} in the environment.";

	private static string Hint() =>
		$"If Docker is running and Testcontainers fails with 'Initialization has been cancelled' (its resource reaper is unreachable, which happens on WSL when the Docker socket is shared from Windows, for example Rancher Desktop), set {HOST_OVERRIDE_HINT} in the environment.";

	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "The database name is a GUID generated here, never input.")]
	private static async Task<string> CreateDatabaseAsync(string adminConnectionString, CancellationToken cancellationToken)
	{
		string name = "nt_" + Guid.NewGuid().ToString("N");
		NpgsqlConnection connection = new(adminConnectionString);
		await using (connection.ConfigureAwait(false))
		{
			await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

			NpgsqlCommand create = new($"CREATE DATABASE \"{name}\"", connection);
			await using (create.ConfigureAwait(false))
			{
				_ = await create.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
			}
		}

		return new NpgsqlConnectionStringBuilder(adminConnectionString) { Database = name }.ConnectionString;
	}

	/// <summary>Opens a connection until it succeeds, for at most <paramref name="stepTimeout"/>; only errors that can heal (the server is not listening yet) are retried.</summary>
	/// <param name="open">Opens (and closes) one connection to the server.</param>
	/// <param name="stepTimeout">The longest the whole wait, retries included, may take.</param>
	/// <param name="retryDelay">The pause between two attempts.</param>
	/// <returns><see langword="null"/> when the server accepted a connection; otherwise why it did not.</returns>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever the connection attempt throws is the reason the server is not usable.")]
	internal static async Task<string?> WaitUntilReachableAsync(Func<CancellationToken, Task> open, TimeSpan stepTimeout, TimeSpan retryDelay)
	{
		ArgumentNullException.ThrowIfNull(open);

		using CancellationTokenSource limit = new(stepTimeout);
		string last = "no attempt finished";
		string NoAnswer() => $"no connection within {stepTimeout.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture)} s (last attempt: {last})";
		while (true)
		{
			try
			{
				await open(limit.Token).ConfigureAwait(false);
				return null;
			}
			catch (NpgsqlException ex) when (ex.IsTransient)
			{
				// A transient failure that arrives after the time is up (an attempt that was cut short by the limit ends in one) is a timeout, not an error of its own kind: reporting it as the
				// error would name a different reason than the same wait ending a moment earlier or later.
				last = Describe(ex);
				if (limit.IsCancellationRequested)
				{
					return NoAnswer();
				}

				try
				{
					await Task.Delay(retryDelay, limit.Token).ConfigureAwait(false);
				}
				catch (OperationCanceledException)
				{
					return NoAnswer();
				}
			}
			catch (OperationCanceledException) when (limit.IsCancellationRequested)
			{
				return NoAnswer();
			}
			catch (Exception ex) when (ex is not OutOfMemoryException)
			{
				return Describe(ex);
			}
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

	/// <summary>
	/// Gets the PostgreSQL server, looking for it on the first call. Later calls, from any test, share the result.
	/// </summary>
	/// <param name="cancellationToken">A token that abandons the wait for the result (the search itself continues, bounded by its own timeouts).</param>
	/// <returns>The resolution: a server, or why there is none.</returns>
	internal Task<PostgresResolution> ResolveAsync(CancellationToken cancellationToken)
	{
		Task<PostgresResolution> resolution;
		lock (_sync)
		{
			_resolution ??= Task.Run(FindAsync, CancellationToken.None);
			resolution = _resolution;
		}

		return resolution.WaitAsync(cancellationToken);
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The fixture must never throw: a throwing assembly fixture would fail every test in the assembly, including the ones that need no database. Every failure becomes the reason of an unavailable (a skip) or an unusable (a failure) server.")]
	private async Task<PostgresResolution> FindAsync()
	{
		try
		{
			(string image, string? imageProblem) = ResolveImage(_environment(IMAGE_VARIABLE));
			if (imageProblem is not null)
			{
				return PostgresResolution.Failed(imageProblem);
			}

			// Only now is Docker asked about: a malformed image setting never needs the engine. No engine is the one thing that makes this tier a skip.
			DockerEngineStatus engine = await _engineProbe(CancellationToken.None).ConfigureAwait(false);
			return engine.IsAvailable
				? await StartContainerAsync(image).ConfigureAwait(false)
				: PostgresResolution.Unavailable(engine.Reason ?? "No Docker engine is reachable.");
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			// Not a Docker problem (those are handled where the container starts): a fault in the fixture itself must not hide as a skip, and it must not fault the cached task, which every
			// test of the assembly awaits and which the disposal awaits again.
			return PostgresResolution.Failed($"Looking for a PostgreSQL server failed unexpectedly: {Describe(ex)}.");
		}
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The container is owned by the fixture and disposed in DisposeAsync, or here when the start fails.")]
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A container that cannot be created or started on an engine that answers is a failure with the reason; whatever else goes wrong is left to FindAsync, which turns it into a failure too.")]
	private async Task<PostgresResolution> StartContainerAsync(string image)
	{
		IPostgresContainer? container = null;
		try
		{
			try
			{
				container = _containerFactory(image);

				using CancellationTokenSource start = new(_startTimeout);
				await container.StartAsync(start.Token).ConfigureAwait(false);
			}
			catch (Exception ex) when (ex is not OutOfMemoryException)
			{
				// The engine answered, so this is not a missing Docker: no image that can be pulled, an unreachable resource reaper, a start that timed out. The tier must not silently disappear.
				return PostgresResolution.Failed(
					$"No PostgreSQL container could be started although the Docker engine is reachable ({Describe(ex)}). {Hint()}");
			}

			// The container runs. The server accepts connections: prove it with the same call the tests use, before anybody depends on it, retrying while it settles.
			string connectionString = container.GetConnectionString();
			string? unreachable = await WaitUntilReachableAsync(token => _open(connectionString, token), _stepTimeout, _retryDelay).ConfigureAwait(false);
			if (unreachable is not null)
			{
				return PostgresResolution.Failed($"The PostgreSQL container started, but it does not accept connections: {unreachable}. {StartedHint()}");
			}

			_container = container;
			container = null;
			return PostgresResolution.Available(connectionString);
		}
		finally
		{
			if (container is not null)
			{
				try
				{
					await container.DisposeAsync().AsTask().WaitAsync(_disposeTimeout).ConfigureAwait(false);
				}
				catch (Exception ex) when (ex is not OutOfMemoryException)
				{
					_ = ex;
				}
			}
		}
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller owns the container and disposes it.")]
	private static DockerPostgresContainer CreateDockerContainer(string image) => new(new PostgreSqlBuilder(image)
		.WithLabel("goldbull.nettiller.it", "dtfx-postgres-tests")
		.Build());

	private static async Task OpenConnectionAsync(string connectionString, CancellationToken cancellationToken)
	{
		NpgsqlConnection connection = new(connectionString);
		await using (connection.ConfigureAwait(false))
		{
			await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>The outcome of looking for a PostgreSQL server: a connection string, or the reason there is none.</summary>
	/// <param name="AdminConnectionString">The connection string of the server's maintenance database, or <see langword="null"/>.</param>
	/// <param name="Reason">Why there is no server.</param>
	/// <param name="IsFailure">Whether the missing server is a failure and not a skip: the container cannot be started on an engine that answers, it started but does not accept connections, or the image setting is malformed.</param>
	internal sealed record PostgresResolution(string? AdminConnectionString, string? Reason, bool IsFailure = false)
	{
		/// <summary>Creates a resolution with a server.</summary>
		/// <param name="connectionString">The connection string.</param>
		/// <returns>The resolution.</returns>
		public static PostgresResolution Available(string connectionString) => new(connectionString, null);

		/// <summary>Creates a resolution without a server, to be reported as a skip.</summary>
		/// <param name="reason">Why there is none.</param>
		/// <returns>The resolution.</returns>
		public static PostgresResolution Unavailable(string reason) => new(null, reason);

		/// <summary>Creates a resolution without a usable server, to be reported as a failure: the container cannot be started on an engine that answers, the server started but cannot be connected to, or the setup asks for something that cannot exist.</summary>
		/// <param name="reason">Why the server is unusable.</param>
		/// <returns>The resolution.</returns>
		public static PostgresResolution Failed(string reason) => new(null, reason, true);
	}
}

/// <summary>
/// The part of a throwaway PostgreSQL container that <see cref="PostgresFixture"/> uses, so that what the fixture does when the container cannot be created, started or reached is testable
/// without Docker.
/// </summary>
internal interface IPostgresContainer : IAsyncDisposable
{
	/// <summary>Gets the connection string of the server's maintenance database, valid once the container has started.</summary>
	/// <returns>The connection string.</returns>
	string GetConnectionString();

	/// <summary>Starts the container and waits until it is ready.</summary>
	/// <param name="cancellationToken">A token that abandons the start.</param>
	/// <returns>A task that completes when the container is ready.</returns>
	Task StartAsync(CancellationToken cancellationToken);
}

/// <summary>An <see cref="IPostgresContainer"/> that is a real Testcontainers container.</summary>
/// <param name="container">The container.</param>
internal sealed class DockerPostgresContainer(PostgreSqlContainer container) : IPostgresContainer
{
	/// <inheritdoc/>
	public string GetConnectionString() => container.GetConnectionString();

	/// <inheritdoc/>
	public Task StartAsync(CancellationToken cancellationToken) => container.StartAsync(cancellationToken);

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => container.DisposeAsync();
}
