// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Xunit.Sdk;

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// Hermetic tests of how <see cref="NetTillerPostgreSqlFixture"/> tells a skip from a failure: no Docker engine (nothing to run on) is a skip, an engine that answers but a container that
/// cannot be started or prepared is a failure. The fixture gets its engine probe and its server from the test, so nothing contacts Docker or starts a container.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerPostgreSqlFixtureTests
{
	private static readonly TimeSpan _generous = TimeSpan.FromSeconds(30);

	private static string? NoEnvironment(string name) => null;

	private static Task<DockerEngineStatus> EngineAvailable(CancellationToken cancellationToken) => Task.FromResult(DockerEngineStatus.Available());

	/// <summary>An engine probe that finds no engine, with the reason that the real probe gives for it (so every test of the skip sees the real hint).</summary>
	private static Task<DockerEngineStatus> NoEngine(CancellationToken cancellationToken) =>
		new DockerEngineProbe(() => "unix:///nonexistent-goldbull.sock", _ => throw new HttpRequestException("Connection failed."), TimeSpan.FromSeconds(5)).ProbeAsync(cancellationToken);

	/// <summary>Verifies that a machine with no Docker engine is a skip with a reason, not a failure; that the reason names the Testcontainers host setting for WSL; and that no server is created.</summary>
	[Fact]
	public async Task ResolveAsync_WhenNoDockerEngineAnswers_IsUnavailableAndNeverCreatesAServer()
	{
		// Arrange
		int created = 0;
		await using NetTillerPostgreSqlFixture fixture = new(NoEnvironment, NoEngine, _ =>
		{
			created++;
			return new FakeServer(static _ => Task.CompletedTask);
		}, _generous);

		// Act
		PostgreSqlResolution resolution = await fixture.ResolveAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.Null(resolution.DataSource);
		Assert.False(resolution.IsFailure);
		Assert.Contains("No Docker engine is reachable", resolution.Reason, StringComparison.Ordinal);
		Assert.Contains("TESTCONTAINERS_HOST_OVERRIDE=127.0.0.1", resolution.Reason, StringComparison.Ordinal);
		Assert.Equal(0, created);
	}

	/// <summary>Verifies that a test is skipped, with the engine probe's reason, when no Docker engine answers.</summary>
	[Fact]
	public async Task RequireDataSourceAsync_WhenNoDockerEngineAnswers_SkipsTheTestWithTheReason()
	{
		// Arrange
		await using NetTillerPostgreSqlFixture fixture = new(NoEnvironment, NoEngine, static _ => new FakeServer(static _ => Task.CompletedTask), _generous);

		// Act
		// Record.ExceptionAsync would hand the skip to the test runner, which would report this test as skipped: the skip is caught by its type.
		SkipException? skip = null;
		try
		{
			_ = await fixture.RequireDataSourceAsync();
		}
		catch (SkipException ex)
		{
			skip = ex;
		}

		// Assert
		Assert.NotNull(skip);
		Assert.Contains("TESTCONTAINERS_HOST_OVERRIDE=127.0.0.1", skip.Message, StringComparison.Ordinal);
	}

	/// <summary>Verifies that an engine that answers and a server that starts make the data source available, once: every later caller shares the server.</summary>
	[Fact]
	public async Task ResolveAsync_WhenTheEngineAnswersAndTheServerStarts_IsReadyAndSharedByEveryCaller()
	{
		// Arrange
		int created = 0;
		await using NetTillerPostgreSqlFixture fixture = new(NoEnvironment, EngineAvailable, _ =>
		{
			created++;
			return new FakeServer(static _ => Task.CompletedTask);
		}, _generous);

		// Act
		PostgreSqlResolution first = await fixture.ResolveAsync(TestContext.Current.CancellationToken);
		PostgreSqlResolution second = await fixture.ResolveAsync(TestContext.Current.CancellationToken);
		NpgsqlDataSource required = await fixture.RequireDataSourceAsync();

		// Assert
		Assert.NotNull(first.DataSource);
		Assert.False(first.IsFailure);
		Assert.Same(first.DataSource, second.DataSource);
		Assert.Same(first.DataSource, required);
		Assert.Equal(1, created);
	}

	/// <summary>Verifies that a container that cannot be started on an engine that answers is a failure, never a skip, and that the reason names the cause and the Testcontainers host setting.</summary>
	[Fact]
	public async Task ResolveAsync_WhenTheEngineAnswersButTheServerCannotStart_Fails()
	{
		// Arrange
		await using NetTillerPostgreSqlFixture fixture = new(NoEnvironment, EngineAvailable, static _ => new FakeServer(static _ => throw new InvalidOperationException("image pull failed")), _generous);

		// Act
		PostgreSqlResolution resolution = await fixture.ResolveAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.Null(resolution.DataSource);
		Assert.True(resolution.IsFailure);
		Assert.Contains("InvalidOperationException: image pull failed", resolution.Reason, StringComparison.Ordinal);
		Assert.Contains("TESTCONTAINERS_HOST_OVERRIDE=127.0.0.1", resolution.Reason, StringComparison.Ordinal);
	}

	/// <summary>Verifies that a server that does not start within the time limit is a failure that says it timed out.</summary>
	[Fact]
	public async Task ResolveAsync_WhenTheServerDoesNotStartInTime_FailsWithATimeout()
	{
		// Arrange
		await using NetTillerPostgreSqlFixture fixture = new(NoEnvironment, EngineAvailable, static _ => new FakeServer(static token => Task.Delay(Timeout.Infinite, token)), TimeSpan.FromMilliseconds(200));

		// Act
		PostgreSqlResolution resolution = await fixture.ResolveAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.True(resolution.IsFailure);
		Assert.Contains("timed out", resolution.Reason, StringComparison.Ordinal);
	}

	/// <summary>Verifies that an engine probe that itself throws is a failure (a fault of the fixture's own, never a skip and never a faulted task).</summary>
	[Fact]
	public async Task ResolveAsync_WhenTheEngineProbeThrows_Fails()
	{
		// Arrange
		await using NetTillerPostgreSqlFixture fixture = new(NoEnvironment, static _ => throw new InvalidOperationException("probe broke"), static _ => new FakeServer(static _ => Task.CompletedTask), _generous);

		// Act
		PostgreSqlResolution resolution = await fixture.ResolveAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.True(resolution.IsFailure);
		Assert.Contains("probe broke", resolution.Reason, StringComparison.Ordinal);
	}

	/// <summary>Verifies that a test is failed, not skipped, when an engine answers but the container cannot be used.</summary>
	[Fact]
	public async Task RequireDataSourceAsync_WhenTheServerCannotStart_FailsTheTest()
	{
		// Arrange
		await using NetTillerPostgreSqlFixture fixture = new(NoEnvironment, EngineAvailable, static _ => new FakeServer(static _ => throw new InvalidOperationException("no container")), _generous);

		// Act
		Exception? outcome = null;
		try
		{
			_ = await fixture.RequireDataSourceAsync();
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			outcome = ex;
		}

		// Assert
		Assert.IsType<FailException>(outcome);
		Assert.Contains("no container", outcome.Message, StringComparison.Ordinal);
	}

	/// <summary>Verifies that disposing the fixture disposes the server it created, and that a fixture nothing asked for has nothing to dispose.</summary>
	[Fact]
	public async Task DisposeAsync_DisposesTheServerThatWasCreated()
	{
		// Arrange
		await using FakeServer server = new(static _ => Task.CompletedTask);
		NetTillerPostgreSqlFixture used = new(NoEnvironment, EngineAvailable, _ => server, _generous);
		NetTillerPostgreSqlFixture unused = new(NoEnvironment, EngineAvailable, _ => throw new InvalidOperationException("must not be created"), _generous);
		_ = await used.ResolveAsync(TestContext.Current.CancellationToken);

		// Act
		await used.DisposeAsync();
		await unused.DisposeAsync();

		// Assert
		Assert.True(server.Disposed);
	}

	/// <summary>Verifies that a missing or blank image setting means the default image, like an unset one: a blank setting is not a mistake, and it must not end as an image named with blanks.</summary>
	/// <param name="setting">The value of <c>NETTILLER_IT_POSTGRES_IMAGE</c>.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("  ")]
	[InlineData("\t")]
	public void ResolveImage_WithAMissingOrBlankSetting_UsesTheDefaultImage(string? setting)
	{
		// Act
		(string image, string? problem) = NetTillerPostgreSqlFixture.ResolveImage(setting);

		// Assert
		Assert.Null(problem);
		Assert.Equal("postgres:16-alpine", image);
	}

	/// <summary>Verifies that a valid image setting is the image of the container, trimmed.</summary>
	[Fact]
	public void ResolveImage_WithAValidSetting_UsesItTrimmed()
	{
		// Act
		(string image, string? problem) = NetTillerPostgreSqlFixture.ResolveImage(" registry.example/team/postgres:16.4 ");

		// Assert
		Assert.Null(problem);
		Assert.Equal("registry.example/team/postgres:16.4", image);
	}

	/// <summary>Verifies that an image setting that is not a container image reference is a problem that names the setting and the value.</summary>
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
		(string _, string? problem) = NetTillerPostgreSqlFixture.ResolveImage(setting);

		// Assert
		Assert.NotNull(problem);
		Assert.Contains("NETTILLER_IT_POSTGRES_IMAGE", problem, StringComparison.Ordinal);
		Assert.Contains(setting, problem, StringComparison.Ordinal);
	}

	/// <summary>Verifies that the image named by the environment variable is the image the server is created with, and that an unset variable creates it with the default image.</summary>
	[Fact]
	public async Task ResolveAsync_CreatesTheServerWithTheImageOfTheEnvironmentVariable()
	{
		// Arrange
		List<string> images = [];
		Func<string, IPostgreSqlServer> create = image =>
		{
			images.Add(image);
			return new FakeServer(static _ => Task.CompletedTask);
		};
		await using NetTillerPostgreSqlFixture overridden = new(static name => name == "NETTILLER_IT_POSTGRES_IMAGE" ? " registry.example/team/postgres:16.4 " : null, EngineAvailable, create, _generous);
		await using NetTillerPostgreSqlFixture defaulted = new(NoEnvironment, EngineAvailable, create, _generous);

		// Act
		_ = await overridden.ResolveAsync(TestContext.Current.CancellationToken);
		_ = await defaulted.ResolveAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["registry.example/team/postgres:16.4", "postgres:16-alpine"], images);
	}

	/// <summary>
	/// Verifies that an image setting that is not a container image reference is a failure and not a skip, and that it is reported before Docker is contacted (the test would need a
	/// daemon, and would end as a skip without one, if the image were only tried when the container is started): it is a mistake in the developer's setup, which a skip would hide.
	/// </summary>
	[Fact]
	public async Task ResolveAsync_WithAnImageThatIsNotAnImageReference_FailsWithoutContactingDocker()
	{
		// Arrange
		int asked = 0;
		int created = 0;
		await using NetTillerPostgreSqlFixture fixture = new(
			static name => name == "NETTILLER_IT_POSTGRES_IMAGE" ? "not a valid image!!" : null,
			_ =>
			{
				asked++;
				return NoEngine(CancellationToken.None);
			},
			_ =>
			{
				created++;
				return new FakeServer(static _ => Task.CompletedTask);
			},
			_generous);

		// Act
		PostgreSqlResolution resolution = await fixture.ResolveAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.Null(resolution.DataSource);
		Assert.True(resolution.IsFailure);
		Assert.Contains("NETTILLER_IT_POSTGRES_IMAGE", resolution.Reason, StringComparison.Ordinal);
		Assert.Contains("not a valid image!!", resolution.Reason, StringComparison.Ordinal);
		Assert.Equal(0, asked);
		Assert.Equal(0, created);
	}

	private sealed class FakeServer(Func<CancellationToken, Task> start) : IPostgreSqlServer
	{
		private readonly NpgsqlDataSource _dataSource = new NpgsqlDataSourceBuilder("Host=127.0.0.1;Database=unused").Build();

		public bool Disposed { get; private set; }

		public NpgsqlDataSource DataSource => _dataSource;

		public Task StartAsync(CancellationToken cancellationToken) => start(cancellationToken);

		public async ValueTask DisposeAsync()
		{
			Disposed = true;
			await _dataSource.DisposeAsync();
		}
	}
}
