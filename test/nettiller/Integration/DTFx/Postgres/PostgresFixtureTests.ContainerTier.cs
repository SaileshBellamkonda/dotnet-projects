// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http;
using System.Net.Sockets;

using Npgsql;

using Xunit.Sdk;

namespace GoldBull.Integration.NetTiller.DTFx;

public sealed partial class PostgresFixtureTests
{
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
}
