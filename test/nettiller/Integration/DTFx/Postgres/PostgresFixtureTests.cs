// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http;
using System.Net.Sockets;

using Npgsql;

using Xunit.Sdk;

namespace GoldBull.Integration.NetTiller.DTFx;

/// <summary>
/// Hermetic tests of how <see cref="PostgresFixture"/> decides that a container that started is usable: it retries only the errors that can heal, and it reports why it gave up, so a
/// server that started but cannot be connected to fails the Postgres tier (with the reason) instead of silently skipping it; of the rules it applies before Docker is contacted
/// (the image setting: a blank value is the default, a malformed one is a failure and not a skip); and of how it tells a skip from a failure around the container: only a machine with no
/// Docker engine may skip the tests, and a container that cannot be started on an engine that answers fails them. The fixture gets its environment, its Docker engine probe, its container and its
/// connection probe from the test, so nothing reads the process environment, pings Docker, opens a socket or starts a container.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PostgresFixtureTests
{
	private static readonly TimeSpan _generous = TimeSpan.FromSeconds(30);

	private static readonly TimeSpan _noPause = TimeSpan.FromMilliseconds(1);

	private static Task<DockerEngineStatus> EngineAvailable(CancellationToken cancellationToken) => Task.FromResult(DockerEngineStatus.Available());

	/// <summary>An engine probe that finds no engine, with the reason that the real probe gives for it (so every test of the skip sees the real hint).</summary>
	private static Task<DockerEngineStatus> NoEngine(CancellationToken cancellationToken) =>
		new DockerEngineProbe(() => "unix:///nonexistent-goldbull.sock", _ => throw new HttpRequestException("Connection failed."), TimeSpan.FromSeconds(5)).ProbeAsync(cancellationToken);

	private static NpgsqlException Transient() => new("The connection was refused.", new SocketException((int)SocketError.ConnectionRefused));

	private static PostgresFixture ContainerFixture(
		FakePostgresContainer container,
		Func<string, CancellationToken, Task>? open = null,
		TimeSpan? stepTimeout = null,
		Dictionary<string, string?>? environment = null,
		List<string>? images = null,
		Func<CancellationToken, Task<DockerEngineStatus>>? engine = null) =>
		new(
			name => (environment ?? []).GetValueOrDefault(name),
			engine ?? EngineAvailable,
			image =>
			{
				images?.Add(image);
				return container;
			},
			open ?? ((_, _) => Task.CompletedTask),
			stepTimeout ?? _generous,
			_noPause);

	/// <summary>
	/// Verifies that a server that refuses the first connections and then accepts one is usable: errors that can heal are retried.
	/// </summary>
	[Fact]
	public async Task WaitUntilReachableAsync_WhenTheServerRefusesAtFirstThenAccepts_RetriesAndReportsNoProblem()
	{
		// Arrange
		int attempts = 0;

		// Act
		string? problem = await PostgresFixture.WaitUntilReachableAsync(
			_ => attempts++ < 2 ? Task.FromException(Transient()) : Task.CompletedTask,
			_generous,
			_noPause);

		// Assert
		Assert.Null(problem);
		Assert.Equal(3, attempts);
	}

	/// <summary>
	/// Verifies that an error that cannot heal (a login that is refused, for example) ends the wait at once, with its reason.
	/// </summary>
	[Fact]
	public async Task WaitUntilReachableAsync_WhenTheErrorCannotHeal_GivesUpAtOnceWithTheReason()
	{
		// Arrange
		int attempts = 0;

		// Act
		string? problem = await PostgresFixture.WaitUntilReachableAsync(
			_ =>
			{
				attempts++;
				return Task.FromException(new NpgsqlException("password authentication failed"));
			},
			_generous,
			_noPause);

		// Assert
		Assert.NotNull(problem);
		Assert.Contains("password authentication failed", problem, StringComparison.Ordinal);
		Assert.Equal(1, attempts);
	}

	/// <summary>
	/// Verifies that a server that only ever refuses is given up on after the step timeout, and that the reason names the last error.
	/// </summary>
	[Fact]
	public async Task WaitUntilReachableAsync_WhenTheServerKeepsRefusing_GivesUpAfterTheStepTimeoutNamingTheLastError()
	{
		// Arrange
		TimeSpan stepTimeout = TimeSpan.FromMilliseconds(100);

		// Act
		string? problem = await PostgresFixture.WaitUntilReachableAsync(_ => Task.FromException(Transient()), stepTimeout, _noPause);

		// Assert
		Assert.NotNull(problem);
		Assert.Contains("no connection within", problem, StringComparison.Ordinal);
		Assert.Contains("NpgsqlException", problem, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an attempt that fails with a transient error after the step timeout has passed (the attempt is cut short by the limit and ends in the connection error) is reported as
	/// the timeout, naming that error as the last one: the bug this guards against reported it as the bare error, so the same wait gave a different reason depending on whether the limit
	/// passed during an attempt or during the pause after it (which made a test of the wait fail now and then on a busy machine).
	/// </summary>
	[Fact]
	public async Task WaitUntilReachableAsync_WhenAnAttemptFailsAfterTheTimeIsUp_ReportsTheTimeoutNamingTheLastError()
	{
		// Arrange
		TimeSpan stepTimeout = TimeSpan.FromMilliseconds(50);

		// Act
		string? problem = await PostgresFixture.WaitUntilReachableAsync(
			async token =>
			{
				try
				{
					await Task.Delay(Timeout.InfiniteTimeSpan, token);
				}
				catch (OperationCanceledException)
				{
					throw Transient();
				}
			},
			stepTimeout,
			_noPause);

		// Assert
		Assert.NotNull(problem);
		Assert.Contains("no connection within", problem, StringComparison.Ordinal);
		Assert.Contains("NpgsqlException", problem, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a connection attempt that never returns is abandoned when the step timeout passes.
	/// </summary>
	[Fact]
	public async Task WaitUntilReachableAsync_WhenAnAttemptNeverReturns_GivesUpAfterTheStepTimeout()
	{
		// Arrange
		TimeSpan stepTimeout = TimeSpan.FromMilliseconds(50);

		// Act
		string? problem = await PostgresFixture.WaitUntilReachableAsync(token => Task.Delay(Timeout.InfiniteTimeSpan, token), stepTimeout, _noPause);

		// Assert
		Assert.NotNull(problem);
		Assert.Contains("no connection within", problem, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a missing or blank image setting means the default image, like an unset one: a blank setting is not a mistake, and it must not end as an image named with blanks.
	/// </summary>
	/// <param name="setting">The value of <c>NETTILLER_IT_POSTGRES_IMAGE</c>.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("  ")]
	[InlineData("\t")]
	public void ResolveImage_WithAMissingOrBlankSetting_UsesTheDefaultImage(string? setting)
	{
		// Act
		(string image, string? problem) = PostgresFixture.ResolveImage(setting);

		// Assert
		Assert.Null(problem);
		Assert.Equal("postgres:16-alpine", image);
	}

	/// <summary>
	/// Verifies that a valid image setting is the image of the container, trimmed.
	/// </summary>
	[Fact]
	public void ResolveImage_WithAValidSetting_UsesItTrimmed()
	{
		// Act
		(string image, string? problem) = PostgresFixture.ResolveImage(" registry.example/team/postgres:16.4 ");

		// Assert
		Assert.Null(problem);
		Assert.Equal("registry.example/team/postgres:16.4", image);
	}

	/// <summary>
	/// Verifies that an image setting that is not a container image reference is a problem that names the setting and the value.
	/// </summary>
	/// <param name="setting">The value of <c>NETTILLER_IT_POSTGRES_IMAGE</c>.</param>
	[Theory]
	[InlineData("not a valid image!!")]
	[InlineData("UPPER/Case:tag")]
	[InlineData("a b")]
	[InlineData("postgres:")]
	[InlineData("registry.example/postgres@sha256:zz")]
	public void ResolveImage_WithAValueThatIsNotAnImageReference_ReportsAProblemNamingTheSetting(string setting)
	{
		// Act
		(string _, string? problem) = PostgresFixture.ResolveImage(setting);

		// Assert
		Assert.NotNull(problem);
		Assert.Contains("NETTILLER_IT_POSTGRES_IMAGE", problem, StringComparison.Ordinal);
		Assert.Contains(setting, problem, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an image setting that is not a container image reference is a failure and not a skip, and that it is reported before Docker is contacted (the test would need a
	/// daemon, and would end as a skip without one, if the image were only tried when the container is started): it is a mistake in the developer's setup, which a skip would hide.
	/// </summary>
	[Fact]
	public async Task ResolveAsync_WithAnImageThatIsNotAnImageReference_FailsWithoutContactingDocker()
	{
		// Arrange
		await using FakePostgresContainer container = new();
		List<string> images = [];
		await using PostgresFixture fixture = ContainerFixture(container, environment: new(StringComparer.Ordinal) { ["NETTILLER_IT_POSTGRES_IMAGE"] = "not a valid image!!" }, images: images);

		// Act
		PostgresFixture.PostgresResolution resolution = await fixture.ResolveAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.Null(resolution.AdminConnectionString);
		Assert.True(resolution.IsFailure);
		Assert.Contains("NETTILLER_IT_POSTGRES_IMAGE", resolution.Reason, StringComparison.Ordinal);
		Assert.Contains("not a valid image!!", resolution.Reason, StringComparison.Ordinal);
		Assert.Empty(images);
		Assert.Equal(0, container.Starts);
	}

	/// <summary>
	/// Verifies that a malformed image setting is a failure even when no Docker engine answers, and that Docker is not asked at all: the mistake in the developer's setup must not hide behind a
	/// skip, and the check needs no daemon.
	/// </summary>
	[Fact]
	public async Task ResolveAsync_WithAMalformedImageAndNoDockerEngine_FailsWithoutAskingDocker()
	{
		// Arrange
		await using FakePostgresContainer container = new();
		List<string> images = [];
		int asked = 0;
		await using PostgresFixture fixture = ContainerFixture(
			container,
			environment: new(StringComparer.Ordinal) { ["NETTILLER_IT_POSTGRES_IMAGE"] = "not a valid image!!" },
			images: images,
			engine: token =>
			{
				asked++;
				return NoEngine(token);
			});

		// Act
		PostgresFixture.PostgresResolution resolution = await fixture.ResolveAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.Null(resolution.AdminConnectionString);
		Assert.True(resolution.IsFailure);
		Assert.Contains("NETTILLER_IT_POSTGRES_IMAGE", resolution.Reason, StringComparison.Ordinal);
		Assert.Equal(0, asked);
		Assert.Empty(images);
		Assert.Equal(0, container.Starts);
	}

	/// <summary>
	/// Verifies that a machine with no Docker engine is a skip with a reason, not a failure; that the reason is the engine probe's own (it names the Testcontainers host setting for WSL); and
	/// that no container is created.
	/// </summary>
	[Fact]
	public async Task ResolveAsync_WhenNoDockerEngineAnswers_IsASkipNotAFailure()
	{
		// Arrange
		await using FakePostgresContainer container = new();
		List<string> images = [];
		await using PostgresFixture fixture = ContainerFixture(container, images: images, engine: NoEngine);

		// Act
		PostgresFixture.PostgresResolution resolution = await fixture.ResolveAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.Null(resolution.AdminConnectionString);
		Assert.False(resolution.IsFailure);
		Assert.Contains("No Docker engine is reachable", resolution.Reason, StringComparison.Ordinal);
		Assert.Contains("TESTCONTAINERS_HOST_OVERRIDE=127.0.0.1", resolution.Reason, StringComparison.Ordinal);
		Assert.Empty(images);
		Assert.Equal(0, container.Starts);
	}

	#region Container tier

	/// <summary>
	/// Verifies that a container that starts and accepts a connection is served as the server, with the connection string of the container (the connection probe is given exactly that
	/// string), that the default image is used, and that the fixture keeps the container until it is disposed itself.
	/// </summary>
	[Fact]
	public async Task ResolveAsync_WhenTheContainerStartsAndAcceptsConnections_ServesItAndDisposesItWithTheFixture()
	{
		// Arrange
		await using FakePostgresContainer container = new();
		List<string> images = [];
		string? probed = null;
		PostgresFixture fixture = ContainerFixture(
			container,
			(connectionString, _) =>
			{
				probed = connectionString;
				return Task.CompletedTask;
			},
			images: images);

		PostgresFixture.PostgresResolution resolution;
		bool disposedWhileServing;
		try
		{
			// Act
			resolution = await fixture.ResolveAsync(TestContext.Current.CancellationToken);
			disposedWhileServing = container.Disposed;
		}
		finally
		{
			await fixture.DisposeAsync();
		}

		// Assert
		Assert.Equal(FakePostgresContainer.CONNECTION_STRING, resolution.AdminConnectionString);
		Assert.False(resolution.IsFailure);
		Assert.Equal(FakePostgresContainer.CONNECTION_STRING, probed);
		Assert.Equal(["postgres:16-alpine"], images);
		Assert.Equal(1, container.Starts);
		Assert.False(disposedWhileServing);
		Assert.True(container.Disposed);
	}

	/// <summary>
	/// Verifies that a container that cannot be started although the Docker engine answers is a failure, not a skip, whichever step reports it: the container is refused when it is created, or
	/// an image that cannot be pulled or an unreachable resource reaper stops it when it is started. The reason says the engine answered and names the Testcontainers host setting for WSL, and
	/// the container that was created is disposed.
	/// </summary>
	/// <param name="failAtCreation">Whether creating the container fails (otherwise starting it does).</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task ResolveAsync_WhenTheEngineAnswersButTheContainerCannotBeStarted_FailsNotSkips(bool failAtCreation)
	{
		// Arrange
		await using FakePostgresContainer container = new() { OnStart = _ => throw new InvalidOperationException("Initialization has been cancelled.") };
		await using PostgresFixture fixture = failAtCreation
			? new(_ => null, EngineAvailable, _ => throw new ArgumentException("Initialization has been cancelled."), (_, _) => Task.CompletedTask, _generous, _noPause)
			: ContainerFixture(container);

		// Act
		PostgresFixture.PostgresResolution resolution = await fixture.ResolveAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.Null(resolution.AdminConnectionString);
		Assert.True(resolution.IsFailure);
		Assert.Contains("No PostgreSQL container could be started although the Docker engine is reachable", resolution.Reason, StringComparison.Ordinal);
		Assert.Contains("Initialization has been cancelled", resolution.Reason, StringComparison.Ordinal);
		Assert.Contains("TESTCONTAINERS_HOST_OVERRIDE=127.0.0.1", resolution.Reason, StringComparison.Ordinal);
		Assert.Equal(!failAtCreation, container.Disposed);
	}

	/// <summary>
	/// Verifies that the container's start receives an actual, bounded cancellation token (proving the start-timeout token is wired), not
	/// <see cref="CancellationToken.None"/> and not the caller's own token passed to <see cref="PostgresFixture.ResolveAsync"/> (which only abandons the wait for the
	/// shared result, per that method's own remarks). This is checked without waiting out the real, fixed start time limit: capturing the token is enough.
	/// </summary>
	[Fact]
	public async Task ResolveAsync_StartsTheContainer_WithABoundedCancellationToken()
	{
		// Arrange
		CancellationToken? captured = null;
		await using FakePostgresContainer container = new()
		{
			OnStart = token =>
			{
				captured = token;
				return Task.CompletedTask;
			},
		};
		await using PostgresFixture fixture = ContainerFixture(container);
		CancellationToken callerToken = TestContext.Current.CancellationToken;

		// Act
		_ = await fixture.ResolveAsync(callerToken);

		// Assert
		Assert.NotNull(captured);
		Assert.True(captured!.Value.CanBeCanceled);
		Assert.NotEqual(callerToken, captured.Value);
	}

	/// <summary>
	/// Verifies that a start that is cancelled by the fixture's own time limit is a failure too (the engine answered), with the reason saying it timed out.
	/// </summary>
	[Fact]
	public async Task ResolveAsync_WhenTheContainerStartTimesOut_FailsNotSkips()
	{
		// Arrange
		await using FakePostgresContainer container = new() { OnStart = _ => throw new OperationCanceledException() };
		await using PostgresFixture fixture = ContainerFixture(container);

		// Act
		PostgresFixture.PostgresResolution resolution = await fixture.ResolveAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.Null(resolution.AdminConnectionString);
		Assert.True(resolution.IsFailure);
		Assert.Contains("timed out", resolution.Reason, StringComparison.Ordinal);
		Assert.True(container.Disposed);
	}

	/// <summary>
	/// Verifies that a container that started but only ever refuses connections is a failure, not a skip: the tier was available, and the reason names the wait and the last error. The
	/// container is disposed. A step timeout of zero is up after the first attempt, so the test does not wait.
	/// </summary>
	[Fact]
	public async Task ResolveAsync_WhenTheContainerStartedButKeepsRefusingConnections_FailsAndDisposesTheContainer()
	{
		// Arrange
		await using FakePostgresContainer container = new();
		int attempts = 0;
		await using PostgresFixture fixture = ContainerFixture(
			container,
			(_, _) =>
			{
				attempts++;
				return Task.FromException(Transient());
			},
			stepTimeout: TimeSpan.Zero);

		// Act
		PostgresFixture.PostgresResolution resolution = await fixture.ResolveAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.Null(resolution.AdminConnectionString);
		Assert.True(resolution.IsFailure);
		Assert.Contains("started, but it does not accept connections", resolution.Reason, StringComparison.Ordinal);
		Assert.Contains("no connection within", resolution.Reason, StringComparison.Ordinal);
		Assert.Contains("TESTCONTAINERS_HOST_OVERRIDE=127.0.0.1", resolution.Reason, StringComparison.Ordinal);
		Assert.Equal(1, attempts);
		Assert.True(container.Disposed);
	}

	/// <summary>
	/// Verifies that an error that cannot heal ends the wait for a started container after one attempt, as a failure with the reason, and disposes the container.
	/// </summary>
	[Fact]
	public async Task ResolveAsync_WhenTheServerRejectsTheConnectionForGood_FailsAfterOneAttempt()
	{
		// Arrange
		await using FakePostgresContainer container = new();
		int attempts = 0;
		await using PostgresFixture fixture = ContainerFixture(
			container,
			(_, _) =>
			{
				attempts++;
				return Task.FromException(new NpgsqlException("password authentication failed"));
			});

		// Act
		PostgresFixture.PostgresResolution resolution = await fixture.ResolveAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.Null(resolution.AdminConnectionString);
		Assert.True(resolution.IsFailure);
		Assert.Contains("password authentication failed", resolution.Reason, StringComparison.Ordinal);
		Assert.Equal(1, attempts);
		Assert.True(container.Disposed);
	}

	/// <summary>
	/// Verifies that a container whose server refuses the first connections and then accepts one is served: errors that can heal are retried, so a server that is still starting does
	/// not turn the whole Postgres tier red.
	/// </summary>
	[Fact]
	public async Task ResolveAsync_WhenTheServerRefusesAtFirstThenAccepts_RetriesAndServesIt()
	{
		// Arrange
		await using FakePostgresContainer container = new();
		int attempts = 0;
		await using PostgresFixture fixture = ContainerFixture(container, (_, _) => attempts++ < 2 ? Task.FromException(Transient()) : Task.CompletedTask);

		// Act
		PostgresFixture.PostgresResolution resolution = await fixture.ResolveAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(FakePostgresContainer.CONNECTION_STRING, resolution.AdminConnectionString);
		Assert.Equal(3, attempts);
		Assert.False(container.Disposed);
	}

	/// <summary>
	/// Verifies that a valid image setting is the image of the container (trimmed), and that a blank one means the default image, like an unset one: a blank setting is not a mistake.
	/// </summary>
	[Fact]
	public async Task ResolveAsync_WithAnImageSetting_UsesItTrimmedAndTreatsABlankOneAsUnset()
	{
		// Arrange
		async Task<string> ImageUsedAsync(string? setting)
		{
			List<string> images = [];
			await using FakePostgresContainer container = new();
			await using PostgresFixture fixture = ContainerFixture(container, environment: new(StringComparer.Ordinal) { ["NETTILLER_IT_POSTGRES_IMAGE"] = setting }, images: images);
			PostgresFixture.PostgresResolution resolution = await fixture.ResolveAsync(TestContext.Current.CancellationToken);
			Assert.NotNull(resolution.AdminConnectionString);
			return Assert.Single(images);
		}

		// Act
		string unset = await ImageUsedAsync(null);
		string blank = await ImageUsedAsync("  ");
		string custom = await ImageUsedAsync(" registry.example/team/postgres:16.4 ");

		// Assert
		Assert.Equal("postgres:16-alpine", unset);
		Assert.Equal("postgres:16-alpine", blank);
		Assert.Equal("registry.example/team/postgres:16.4", custom);
	}

	/// <summary>
	/// Verifies that a fault inside the fixture (here: the environment cannot be read) is a failure, not a skip, and not a faulted task: the bug this guards against let the exception out of
	/// the cached search, so every test of the assembly that asked for a database threw it, and the disposal at the end of the run threw it again.
	/// </summary>
	[Fact]
	public async Task ResolveAsync_WhenLookingForAServerFailsUnexpectedly_FailsInsteadOfFaultingTheTask()
	{
		// Arrange
		await using PostgresFixture fixture = new(_ => throw new InvalidOperationException("The environment is unreadable."), EngineAvailable);

		// Act
		PostgresFixture.PostgresResolution resolution = await fixture.ResolveAsync(TestContext.Current.CancellationToken);
		Exception? disposal = await Record.ExceptionAsync(() => fixture.DisposeAsync().AsTask());

		// Assert
		Assert.Null(resolution.AdminConnectionString);
		Assert.True(resolution.IsFailure);
		Assert.Contains("failed unexpectedly", resolution.Reason, StringComparison.Ordinal);
		Assert.Contains("InvalidOperationException", resolution.Reason, StringComparison.Ordinal);
		Assert.Null(disposal);
	}

	/// <summary>
	/// Verifies that a container that started but cannot say how to connect to it (here: the connection string is unavailable) is a failure, not a skip, and does not leak the container: the
	/// fault is outside the start that a missing Docker explains, and the fixture never throws.
	/// </summary>
	[Fact]
	public async Task ResolveAsync_WhenTheStartedContainerHasNoConnectionString_FailsAndDisposesTheContainer()
	{
		// Arrange
		await using FakePostgresContainer container = new() { OnConnectionString = static () => throw new InvalidOperationException("The port mapping is gone.") };
		int attempts = 0;
		await using PostgresFixture fixture = ContainerFixture(
			container,
			(_, _) =>
			{
				attempts++;
				return Task.CompletedTask;
			});

		// Act
		PostgresFixture.PostgresResolution resolution = await fixture.ResolveAsync(TestContext.Current.CancellationToken);
		Exception? disposal = await Record.ExceptionAsync(() => fixture.DisposeAsync().AsTask());

		// Assert
		Assert.Null(resolution.AdminConnectionString);
		Assert.True(resolution.IsFailure);
		Assert.Contains("failed unexpectedly", resolution.Reason, StringComparison.Ordinal);
		Assert.Contains("The port mapping is gone.", resolution.Reason, StringComparison.Ordinal);
		Assert.Equal(0, attempts);
		Assert.True(container.Disposed);
		Assert.Null(disposal);
	}

	/// <summary>
	/// Verifies that the server is looked for once: resolving it again, also at the same moment from several tests, shares the result and creates and starts one container.
	/// </summary>
	[Fact]
	public async Task ResolveAsync_CalledSeveralTimes_StartsOneContainer()
	{
		// Arrange
		await using FakePostgresContainer container = new();
		List<string> images = [];
		await using PostgresFixture fixture = ContainerFixture(container, images: images);
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;

		// Act
		PostgresFixture.PostgresResolution[] resolutions = await Task.WhenAll(fixture.ResolveAsync(cancellationToken), fixture.ResolveAsync(cancellationToken), fixture.ResolveAsync(cancellationToken));
		PostgresFixture.PostgresResolution later = await fixture.ResolveAsync(cancellationToken);

		// Assert
		Assert.All(resolutions, resolution => Assert.Equal(later, resolution));
		Assert.Equal(FakePostgresContainer.CONNECTION_STRING, later.AdminConnectionString);
		Assert.Single(images);
		Assert.Equal(1, container.Starts);
	}

	/// <summary>
	/// Verifies that a fixture that nobody asked for a server never creates a container, and that disposing it does nothing: nothing may start before a test that needs PostgreSQL asks.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenNothingWasEverResolved_CreatesAndDisposesNothing()
	{
		// Arrange
		int created = 0;
		await using PostgresFixture fixture = new(
			_ => null,
			_ =>
			{
				created++;
				throw new InvalidOperationException("No container may be created.");
			});
		await fixture.InitializeAsync();

		// Act
		Exception? disposal = await Record.ExceptionAsync(() => fixture.DisposeAsync().AsTask());

		// Assert
		Assert.Null(disposal);
		Assert.Equal(0, created);
	}

	/// <summary>
	/// Verifies that a container that cannot be disposed does not fail the run: disposal is best effort, and the reaper removes the container when the test process ends.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenDisposingTheContainerThrows_IsSwallowed()
	{
		// Arrange
		await using FakePostgresContainer container = new() { FailToDispose = true };
		await using PostgresFixture fixture = ContainerFixture(container);
		PostgresFixture.PostgresResolution resolution = await fixture.ResolveAsync(TestContext.Current.CancellationToken);

		// Act
		Exception? disposal = await Record.ExceptionAsync(() => fixture.DisposeAsync().AsTask());

		// Assert
		Assert.Equal(FakePostgresContainer.CONNECTION_STRING, resolution.AdminConnectionString);
		Assert.Null(disposal);
		Assert.True(container.Disposed);
	}

	#endregion

	#region RequireDatabaseAsync

	/// <summary>
	/// Verifies that a test that asks for a database fails when the server is unusable (a container that started but refuses every connection, a malformed image setting): a skip would
	/// hide it.
	/// </summary>
	/// <param name="malformedImage">Whether the image setting is malformed (otherwise the started container refuses connections).</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task RequireDatabaseAsync_ForAnUnusableServer_FailsTheTest(bool malformedImage)
	{
		// Arrange
		await using FakePostgresContainer container = new();
		await using PostgresFixture fixture = ContainerFixture(
			container,
			(_, _) => Task.FromException(new NpgsqlException("the server closed the connection")),
			environment: malformedImage ? new(StringComparer.Ordinal) { ["NETTILLER_IT_POSTGRES_IMAGE"] = "not a valid image!!" } : null);

		// Act
		Exception? outcome = await Record.ExceptionAsync(fixture.RequireDatabaseAsync);

		// Assert
		Assert.IsType<FailException>(outcome);
		Assert.Contains(malformedImage ? "NETTILLER_IT_POSTGRES_IMAGE" : "the server closed the connection", outcome.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a test that asks for a database is skipped, with the reason, when no Docker engine answers: only a machine with no engine may skip.
	/// </summary>
	[Fact]
	public async Task RequireDatabaseAsync_WhenNoDockerEngineAnswers_SkipsTheTestWithTheReason()
	{
		// Arrange
		await using FakePostgresContainer container = new();
		await using PostgresFixture fixture = ContainerFixture(container, engine: NoEngine);

		// Act
		// Record.ExceptionAsync would hand the skip to the test runner, which would report this test as skipped: the skip is caught by its type.
		SkipException? skip = null;
		try
		{
			_ = await fixture.RequireDatabaseAsync();
		}
		catch (SkipException ex)
		{
			skip = ex;
		}

		// Assert
		Assert.NotNull(skip);
		Assert.Contains("TESTCONTAINERS_HOST_OVERRIDE=127.0.0.1", skip.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a test that asks for a database fails (and is not skipped) when the Docker engine answers but the container cannot be started.
	/// </summary>
	[Fact]
	public async Task RequireDatabaseAsync_WhenTheEngineAnswersButTheContainerCannotBeStarted_FailsTheTest()
	{
		// Arrange
		await using FakePostgresContainer container = new() { OnStart = _ => throw new InvalidOperationException("Initialization has been cancelled.") };
		await using PostgresFixture fixture = ContainerFixture(container);

		// Act
		Exception? outcome = await Record.ExceptionAsync(fixture.RequireDatabaseAsync);

		// Assert
		Assert.IsType<FailException>(outcome);
		Assert.Contains("Initialization has been cancelled", outcome.Message, StringComparison.Ordinal);
	}

	#endregion

	/// <summary>A container that does nothing but what the test scripts: it starts, has a connection string, and records that it was started and disposed.</summary>
	private sealed class FakePostgresContainer : IPostgresContainer
	{
		public const string CONNECTION_STRING = "Host=127.0.0.1;Port=32768;Database=postgres;Username=postgres;Password=fake";

		public Func<CancellationToken, Task> OnStart { get; init; } = static _ => Task.CompletedTask;

		public Func<string> OnConnectionString { get; init; } = static () => CONNECTION_STRING;

		// The first disposal (the fixture's) fails; a later one (the test's own cleanup) succeeds.
		public bool FailToDispose { get; init; }

		public int Starts { get; private set; }

		public bool Disposed { get; private set; }

		public string GetConnectionString() => OnConnectionString();

		public Task StartAsync(CancellationToken cancellationToken)
		{
			Starts++;
			return OnStart(cancellationToken);
		}

		public ValueTask DisposeAsync()
		{
			bool first = !Disposed;
			Disposed = true;
			return FailToDispose && first ? throw new InvalidOperationException("The Docker daemon is gone.") : ValueTask.CompletedTask;
		}
	}
}
