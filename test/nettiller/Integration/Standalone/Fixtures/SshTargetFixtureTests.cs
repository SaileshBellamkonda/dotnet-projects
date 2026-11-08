// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http;

using DotNet.Testcontainers.Containers;

using Xunit.Sdk;

using IContainer = DotNet.Testcontainers.Containers.IContainer;

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// Hermetic tests of how <see cref="SshTargetFixture"/> tells a skip from a failure: a bring-your-own host that was asked for and is unusable must fail the tests that need it, a container that
/// cannot be started on a Docker engine that answers must fail them too, and only the absence of any Docker engine (with no host named) may skip them. The fixture gets its environment, its
/// connection probe, its Docker engine probe and its container from the test, so nothing reads the process environment, opens a socket, pings Docker or starts a container.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SshTargetFixtureTests
{
	private static readonly string _fingerprint = "SHA256:" + new string('A', 43);

	private static Task<DockerEngineStatus> EngineAvailable(CancellationToken cancellationToken) => Task.FromResult(DockerEngineStatus.Available());

	/// <summary>An engine probe that finds no engine, with the reason that the real probe gives for it (so every test of the skip sees the real hint).</summary>
	private static Task<DockerEngineStatus> NoEngine(CancellationToken cancellationToken) =>
		new DockerEngineProbe(() => "unix:///nonexistent-goldbull.sock", _ => throw new HttpRequestException("Connection failed."), TimeSpan.FromSeconds(5)).ProbeAsync(cancellationToken);

	/// <summary>An engine probe that counts how often it is asked.</summary>
	private sealed class CountingEngine(Func<CancellationToken, Task<DockerEngineStatus>> inner)
	{
		public int Calls { get; private set; }

		public Task<DockerEngineStatus> AskAsync(CancellationToken cancellationToken)
		{
			Calls++;
			return inner(cancellationToken);
		}
	}

	private static Dictionary<string, string?> ByoEnvironment(params (string Name, string? Value)[] overrides)
	{
		Dictionary<string, string?> environment = new(StringComparer.Ordinal)
		{
			["NETTILLER_IT_HOST"] = "203.0.113.10",
			["NETTILLER_IT_HOST_KEY"] = _fingerprint,
			["NETTILLER_IT_USER"] = "lab",
			["NETTILLER_IT_PASSWORD"] = "lab-password",
		};
		foreach ((string name, string? value) in overrides)
		{
			environment[name] = value;
		}

		return environment;
	}

	private static SshTargetFixture Fixture(
		Dictionary<string, string?> environment,
		Func<SshTarget, CancellationToken, Task<DeviceProbeResult>>? probe = null,
		TimeSpan? stepTimeout = null,
		Func<CancellationToken, Task<DockerEngineStatus>>? engine = null) =>
		new(name => environment.GetValueOrDefault(name), probe ?? ((target, _) => Task.FromResult(Answer(target))), engine ?? EngineAvailable, stepTimeout ?? TimeSpan.FromSeconds(30), TimeSpan.FromMilliseconds(1));

	private static SshTargetFixture ContainerFixture(
		FakeOpenSshContainer container,
		Func<SshTarget, CancellationToken, Task<DeviceProbeResult>>? probe = null,
		TimeSpan? stepTimeout = null,
		Dictionary<string, string?>? environment = null,
		List<string>? images = null,
		Func<CancellationToken, Task<DockerEngineStatus>>? engine = null) =>
		new(
			name => (environment ?? []).GetValueOrDefault(name),
			probe ?? ((target, _) => Task.FromResult(Answer(target))),
			engine ?? EngineAvailable,
			stepTimeout ?? TimeSpan.FromSeconds(30),
			TimeSpan.FromMilliseconds(1),
			(image, _, _) =>
			{
				images?.Add(image);
				return container;
			});

	private static DeviceProbeResult Answer(SshTarget target) => new() { Connected = true, Host = target.Host, Port = target.Port };

	private static DeviceProbeResult Refusal(SshTarget target, string errorKind) => new() { Connected = false, Host = target.Host, Port = target.Port, ErrorKind = errorKind, Error = "The connection failed." };

	/// <summary>
	/// Verifies that a bring-your-own host with a port setting that is not a port number is a failure, reported before any connection is tried: the bug this guards against quietly
	/// fell back to port 22, so the tests ran against a different server than the one that was asked for.
	/// </summary>
	/// <param name="port">The value of <c>NETTILLER_IT_PORT</c>.</param>
	[Theory]
	[InlineData("ssh")]
	[InlineData("22x")]
	[InlineData("0")]
	[InlineData("65536")]
	[InlineData("-1")]
	[InlineData("2 2")]
	[InlineData("2.5")]
	public async Task ResolveAsync_WithAPortThatIsNotAPortNumber_FailsWithoutConnecting(string port)
	{
		// Arrange
		int attempts = 0;
		await using SshTargetFixture fixture = Fixture(ByoEnvironment(("NETTILLER_IT_PORT", port)), (target, _) =>
		{
			attempts++;
			return Task.FromResult(Answer(target));
		});

		// Act
		SshTargetResolution resolution = await fixture.ResolveAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.Null(resolution.Target);
		Assert.True(resolution.IsFailure);
		Assert.Contains("NETTILLER_IT_PORT", resolution.Reason, StringComparison.Ordinal);
		Assert.Equal(0, attempts);
	}

	/// <summary>
	/// Verifies that the port defaults to 22 only when <c>NETTILLER_IT_PORT</c> is not set (or blank), and is used as given otherwise.
	/// </summary>
	/// <param name="port">The value of <c>NETTILLER_IT_PORT</c>, or <see langword="null"/> when it is not set.</param>
	/// <param name="expected">The port the fixture must connect to.</param>
	[Theory]
	[InlineData(null, 22)]
	[InlineData("", 22)]
	[InlineData("  ", 22)]
	[InlineData("2200", 2200)]
	[InlineData(" 65535 ", 65535)]
	public async Task ResolveAsync_WithAValidOrMissingPort_ConnectsToThatPort(string? port, int expected)
	{
		// Arrange
		await using SshTargetFixture fixture = Fixture(ByoEnvironment(("NETTILLER_IT_PORT", port)));

		// Act
		SshTargetResolution resolution = await fixture.ResolveAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.NotNull(resolution.Target);
		Assert.False(resolution.IsFailure);
		Assert.Equal(expected, resolution.Target.Port);
		Assert.Equal(SshTargetSource.BringYourOwn, resolution.Target.Source);
	}

	/// <summary>
	/// Verifies that settings that are missing for a bring-your-own host fail instead of skipping.
	/// </summary>
	/// <param name="missing">The setting that is left out.</param>
	[Theory]
	[InlineData("NETTILLER_IT_HOST_KEY")]
	[InlineData("NETTILLER_IT_USER")]
	[InlineData("NETTILLER_IT_PASSWORD")]
	public async Task ResolveAsync_WithAnIncompleteHost_Fails(string missing)
	{
		// Arrange
		await using SshTargetFixture fixture = Fixture(ByoEnvironment((missing, null)));

		// Act
		SshTargetResolution resolution = await fixture.ResolveAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.Null(resolution.Target);
		Assert.True(resolution.IsFailure);
		Assert.Contains(missing, resolution.Reason, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a probe that throws is a failure of the host, not a skip: the bug this guards against let a catch-all report any exception as an unavailable target, so a
	/// bring-your-own host that could not be used ended as skipped tests.
	/// </summary>
	[Fact]
	public async Task ResolveAsync_WhenTheProbeThrows_FailsInsteadOfSkipping()
	{
		// Arrange
		await using SshTargetFixture fixture = Fixture(ByoEnvironment(), (_, _) => throw new InvalidOperationException("The NetTiller options are invalid."));

		// Act
		SshTargetResolution resolution = await fixture.ResolveAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.Null(resolution.Target);
		Assert.True(resolution.IsFailure);
		Assert.Contains("InvalidOperationException", resolution.Reason, StringComparison.Ordinal);
		Assert.Contains("203.0.113.10:22", resolution.Reason, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a host that never answers is a failure once the step timeout has passed, and that the reason says so.
	/// </summary>
	[Fact]
	public async Task ResolveAsync_WhenTheHostNeverAnswers_FailsAfterTheStepTimeout()
	{
		// Arrange
		await using SshTargetFixture fixture = Fixture(
			ByoEnvironment(),
			async (_, token) =>
			{
				await Task.Delay(Timeout.InfiniteTimeSpan, token);
				throw new InvalidOperationException("Unreachable: the delay only ends by cancellation.");
			},
			stepTimeout: TimeSpan.FromMilliseconds(50));

		// Act
		SshTargetResolution resolution = await fixture.ResolveAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.Null(resolution.Target);
		Assert.True(resolution.IsFailure);
		Assert.Contains("no answer within", resolution.Reason, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a host that refuses the first connections and then answers is used: connection-level errors are retried, so a server that is still starting does not turn the
	/// whole Docker tier red (or, before failures were reported, skipped).
	/// </summary>
	[Fact]
	public async Task ResolveAsync_WhenTheHostRefusesAtFirstThenAnswers_RetriesAndSucceeds()
	{
		// Arrange
		int attempts = 0;
		await using SshTargetFixture fixture = Fixture(ByoEnvironment(), (target, _) =>
		{
			attempts++;
			return Task.FromResult(attempts < 3 ? Refusal(target, nameof(DeviceConnectionException)) : Answer(target));
		});

		// Act
		SshTargetResolution resolution = await fixture.ResolveAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.NotNull(resolution.Target);
		Assert.Equal(3, attempts);
	}

	/// <summary>
	/// Verifies that a rejected host key or a refused login ends the wait at once, with one attempt: neither can heal, and repeated login failures count against the source address
	/// on the OpenSSH the container runs.
	/// </summary>
	/// <param name="errorKind">The kind of error the probe reports.</param>
	[Theory]
	[InlineData(nameof(DeviceHostKeyException))]
	[InlineData(nameof(DeviceAuthenticationException))]
	public async Task ResolveAsync_WhenTheHostKeyOrTheLoginIsRejected_FailsAfterOneAttempt(string errorKind)
	{
		// Arrange
		int attempts = 0;
		await using SshTargetFixture fixture = Fixture(ByoEnvironment(), (target, _) =>
		{
			attempts++;
			return Task.FromResult(Refusal(target, errorKind));
		});

		// Act
		SshTargetResolution resolution = await fixture.ResolveAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.Null(resolution.Target);
		Assert.True(resolution.IsFailure);
		Assert.Contains(errorKind, resolution.Reason, StringComparison.Ordinal);
		Assert.Equal(1, attempts);
	}

	/// <summary>
	/// Verifies that a fault inside the fixture (here: the environment cannot be read) is a failure, not a skip: only a machine with no Docker engine may skip.
	/// </summary>
	[Fact]
	public async Task ResolveAsync_WhenLookingForAServerFailsUnexpectedly_FailsInsteadOfSkipping()
	{
		// Arrange
		await using SshTargetFixture fixture = new(_ => throw new InvalidOperationException("The environment is unreadable."), (target, _) => Task.FromResult(Answer(target)), EngineAvailable);

		// Act
		SshTargetResolution resolution = await fixture.ResolveAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.Null(resolution.Target);
		Assert.True(resolution.IsFailure);
		Assert.Contains("failed unexpectedly", resolution.Reason, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a machine with no Docker engine and no host named is a skip with a reason, not a failure; that the reason is the engine probe's own (it names the Testcontainers host
	/// setting for WSL) and points at the bring-your-own variables; and that no container is created.
	/// </summary>
	[Fact]
	public async Task ResolveAsync_WhenNoDockerEngineAnswersAndNoHostIsNamed_IsASkipNotAFailure()
	{
		// Arrange
		await using FakeOpenSshContainer container = new();
		List<string> images = [];
		await using SshTargetFixture fixture = ContainerFixture(container, images: images, engine: NoEngine);

		// Act
		SshTargetResolution resolution = await fixture.ResolveAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.Null(resolution.Target);
		Assert.False(resolution.IsFailure);
		Assert.Contains("No Docker engine is reachable", resolution.Reason, StringComparison.Ordinal);
		Assert.Contains("TESTCONTAINERS_HOST_OVERRIDE=127.0.0.1", resolution.Reason, StringComparison.Ordinal);
		Assert.Contains("NETTILLER_IT_HOST", resolution.Reason, StringComparison.Ordinal);
		Assert.Empty(images);
		Assert.False(container.Started);
	}

	/// <summary>
	/// Verifies that a test that needs the server is skipped, with the engine probe's reason, when no Docker engine answers.
	/// </summary>
	[Fact]
	public async Task RequireAsync_WhenNoDockerEngineAnswers_SkipsTheTestWithTheReason()
	{
		// Arrange
		await using FakeOpenSshContainer container = new();
		await using SshTargetFixture fixture = ContainerFixture(container, engine: NoEngine);

		// Act
		// Record.ExceptionAsync would hand the skip to the test runner, which would report this test as skipped: the skip is caught by its type.
		SkipException? skip = null;
		try
		{
			_ = await fixture.RequireAsync();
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
	/// Verifies that a bring-your-own host wins over the Docker engine: it is used when the host is set and no engine answers, and Docker is not even asked.
	/// </summary>
	[Fact]
	public async Task ResolveAsync_WithABringYourOwnHostAndNoDockerEngine_UsesTheHostWithoutAskingDocker()
	{
		// Arrange
		CountingEngine engine = new(NoEngine);
		await using SshTargetFixture fixture = Fixture(ByoEnvironment(), engine: engine.AskAsync);

		// Act
		SshTargetResolution resolution = await fixture.ResolveAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(SshTargetSource.BringYourOwn, resolution.Target?.Source);
		Assert.False(resolution.IsFailure);
		Assert.Equal(0, engine.Calls);
	}

	/// <summary>
	/// Verifies that the Docker engine is asked once, however often the server is asked for: the result is shared by every test.
	/// </summary>
	[Fact]
	public async Task ResolveAsync_WhenAskedRepeatedly_AsksTheDockerEngineOnce()
	{
		// Arrange
		await using FakeOpenSshContainer container = new();
		CountingEngine engine = new(EngineAvailable);
		await using SshTargetFixture fixture = ContainerFixture(container, engine: engine.AskAsync);

		// Act
		SshTargetResolution first = await fixture.ResolveAsync(TestContext.Current.CancellationToken);
		SshTargetResolution second = await fixture.ResolveAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.Same(first, second);
		Assert.Equal(1, engine.Calls);
	}

	/// <summary>
	/// Verifies that a test that asks for a host that is unusable fails (a skip would hide it), whichever way the host is unusable.
	/// </summary>
	/// <param name="port">The value of <c>NETTILLER_IT_PORT</c>; anything that is not a port number makes the host unusable.</param>
	[Theory]
	[InlineData("not-a-port")]
	[InlineData("70000")]
	public async Task RequireAsync_ForAnUnusableHost_FailsTheTest(string port)
	{
		// Arrange
		await using SshTargetFixture fixture = Fixture(ByoEnvironment(("NETTILLER_IT_PORT", port)));

		// Act
		Exception? outcome = await Record.ExceptionAsync(() => fixture.RequireAsync());

		// Assert
		Assert.IsType<FailException>(outcome);
		Assert.Contains("NETTILLER_IT_PORT", outcome.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a bring-your-own host that answers is served to a test that only reads, even when the host may not be written to.
	/// </summary>
	[Fact]
	public async Task RequireAsync_ForAHostThatMayNotBeWrittenTo_ServesATestThatOnlyReads()
	{
		// Arrange
		await using SshTargetFixture fixture = Fixture(ByoEnvironment(("NETTILLER_IT_SECRET", "sudo-password")));

		// Act
		SshTarget target = await fixture.RequireAsync();

		// Assert
		Assert.False(target.WritesAllowed);
		Assert.Equal(SshTargetSource.BringYourOwn, target.Source);
	}

	#region Container tier

	/// <summary>
	/// Verifies that a container that starts, prints its host key fingerprint and answers a pinned connection is served as the target, with the login the fixture gave it, and that the
	/// fixture keeps it until it is disposed itself.
	/// </summary>
	[Fact]
	public async Task ResolveAsync_WhenTheContainerStartsAndAnswers_ServesItAndDisposesItWithTheFixture()
	{
		// Arrange
		await using FakeOpenSshContainer container = new();
		SshTarget? probed = null;
		SshTargetFixture fixture = ContainerFixture(container, (target, _) =>
		{
			probed = target;
			return Task.FromResult(Answer(target));
		});

		SshTargetResolution resolution;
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
		SshTarget target = Assert.IsType<SshTarget>(resolution.Target);
		Assert.Equal(SshTargetSource.Container, target.Source);
		Assert.Equal("127.0.0.1", target.Host);
		Assert.Equal(FakeOpenSshContainer.PUBLISHED_PORT, target.Port);
		Assert.Equal(new string('A', 43), target.HostKeyFingerprintSha256);
		Assert.True(target.WritesAllowed);
		Assert.Equal(target, probed);
		Assert.True(container.Started);
		Assert.Equal(["ssh-keygen -lf /config/ssh_host_keys/ssh_host_ed25519_key.pub"], container.Commands);
		Assert.False(disposedWhileServing);
		Assert.True(container.Disposed);
	}

	/// <summary>
	/// Verifies that a container that cannot be started although the Docker engine answers is a failure, not a skip, whichever step reports it: the container is refused when it is created, or an
	/// image that cannot be pulled or an unreachable resource reaper stops it when it is started. The reason says the engine answered, names the Testcontainers host setting for WSL and
	/// the bring-your-own variables, and the container that was created is disposed.
	/// </summary>
	/// <param name="failAtCreation">Whether creating the container fails (otherwise starting it does).</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task ResolveAsync_WhenTheEngineAnswersButTheContainerCannotBeStarted_FailsNotSkips(bool failAtCreation)
	{
		// Arrange
		await using FakeOpenSshContainer container = new() { OnStart = _ => throw new InvalidOperationException("Initialization has been cancelled.") };
		await using SshTargetFixture fixture = failAtCreation
			? new(_ => null, (target, _) => Task.FromResult(Answer(target)), EngineAvailable, TimeSpan.FromSeconds(30), TimeSpan.FromMilliseconds(1), (_, _, _) => throw new ArgumentException("Initialization has been cancelled."))
			: ContainerFixture(container);

		// Act
		SshTargetResolution resolution = await fixture.ResolveAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.Null(resolution.Target);
		Assert.True(resolution.IsFailure);
		Assert.Contains("No OpenSSH container could be started although the Docker engine is reachable", resolution.Reason, StringComparison.Ordinal);
		Assert.Contains("Initialization has been cancelled", resolution.Reason, StringComparison.Ordinal);
		Assert.Contains("TESTCONTAINERS_HOST_OVERRIDE=127.0.0.1", resolution.Reason, StringComparison.Ordinal);
		Assert.Contains("NETTILLER_IT_HOST", resolution.Reason, StringComparison.Ordinal);
		Assert.Equal(!failAtCreation, container.Disposed);
	}

	/// <summary>
	/// Verifies that a test that needs the server fails (and is not skipped) when the engine answers but the container cannot be started.
	/// </summary>
	[Fact]
	public async Task RequireAsync_WhenTheEngineAnswersButTheContainerCannotBeStarted_FailsTheTest()
	{
		// Arrange
		await using FakeOpenSshContainer container = new() { OnStart = _ => throw new InvalidOperationException("Initialization has been cancelled.") };
		await using SshTargetFixture fixture = ContainerFixture(container);

		// Act
		Exception? outcome = await Record.ExceptionAsync(() => fixture.RequireAsync());

		// Assert
		Assert.IsType<FailException>(outcome);
		Assert.Contains("TESTCONTAINERS_HOST_OVERRIDE=127.0.0.1", outcome.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a start that is cancelled by the fixture's own time limit is a failure too (the engine answered), with the reason saying it timed out.
	/// </summary>
	[Fact]
	public async Task ResolveAsync_WhenTheContainerStartTimesOut_FailsNotSkips()
	{
		// Arrange
		await using FakeOpenSshContainer container = new() { OnStart = _ => throw new OperationCanceledException() };
		await using SshTargetFixture fixture = ContainerFixture(container);

		// Act
		SshTargetResolution resolution = await fixture.ResolveAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.Null(resolution.Target);
		Assert.True(resolution.IsFailure);
		Assert.Contains("timed out", resolution.Reason, StringComparison.Ordinal);
		Assert.True(container.Disposed);
	}

	/// <summary>
	/// Verifies that a container that started but did not print a host key fingerprint is a failure, not a skip: the tier is there and something in it is wrong. The container is
	/// disposed and no connection is tried.
	/// </summary>
	/// <param name="exitCode">The exit code of <c>ssh-keygen</c>.</param>
	/// <param name="stdout">What it printed.</param>
	[Theory]
	[InlineData(1, "")]
	[InlineData(0, "")]
	[InlineData(0, "the host key file has no fingerprint")]
	public async Task ResolveAsync_WhenTheFingerprintCannotBeRead_FailsAndDisposesTheContainer(int exitCode, string stdout)
	{
		// Arrange
		await using FakeOpenSshContainer container = new() { OnExec = _ => new ExecResult(stdout, "ssh-keygen: no such file", exitCode) };
		int attempts = 0;
		await using SshTargetFixture fixture = ContainerFixture(container, (target, _) =>
		{
			attempts++;
			return Task.FromResult(Answer(target));
		});

		// Act
		SshTargetResolution resolution = await fixture.ResolveAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.Null(resolution.Target);
		Assert.True(resolution.IsFailure);
		Assert.Contains("did not print a SHA256 fingerprint", resolution.Reason, StringComparison.Ordinal);
		Assert.Contains($"exit code {exitCode}", resolution.Reason, StringComparison.Ordinal);
		Assert.Equal(0, attempts);
		Assert.True(container.Disposed);
	}

	/// <summary>
	/// Verifies that a container that started but cannot be reached with its own key is a failure, and that the reason names what the connection reported: a rejected host key or login
	/// ends the wait after one attempt, a container that never answers ends it when the time is up (a step timeout of zero is up after the first attempt, so no test waits).
	/// </summary>
	/// <param name="errorKind">The kind of error the probe reports.</param>
	[Theory]
	[InlineData(nameof(DeviceHostKeyException))]
	[InlineData(nameof(DeviceAuthenticationException))]
	[InlineData(nameof(DeviceConnectionException))]
	public async Task ResolveAsync_WhenTheContainerStartedButCannotBeReached_FailsAndDisposesTheContainer(string errorKind)
	{
		// Arrange
		await using FakeOpenSshContainer container = new();
		int attempts = 0;
		bool rejected = errorKind != nameof(DeviceConnectionException);
		await using SshTargetFixture fixture = ContainerFixture(
			container,
			(target, _) =>
			{
				attempts++;
				return Task.FromResult(Refusal(target, errorKind));
			},
			stepTimeout: rejected ? null : TimeSpan.Zero);

		// Act
		SshTargetResolution resolution = await fixture.ResolveAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.Null(resolution.Target);
		Assert.True(resolution.IsFailure);
		Assert.Contains("started, but a pinned connection to it failed", resolution.Reason, StringComparison.Ordinal);
		Assert.Contains(errorKind, resolution.Reason, StringComparison.Ordinal);
		Assert.Contains(rejected ? "The connection failed." : "no answer within", resolution.Reason, StringComparison.Ordinal);
		Assert.Equal(1, attempts);
		Assert.True(container.Disposed);
	}

	/// <summary>
	/// Verifies that an unexpected error while the started container is prepared (here: running <c>ssh-keygen</c> inside it) is a failure, not a skip, and does not leak the container.
	/// </summary>
	[Fact]
	public async Task ResolveAsync_WhenPreparingTheStartedContainerThrows_FailsInsteadOfSkipping()
	{
		// Arrange
		await using FakeOpenSshContainer container = new() { OnExec = _ => throw new InvalidOperationException("The exec endpoint is gone.") };
		await using SshTargetFixture fixture = ContainerFixture(container);

		// Act
		SshTargetResolution resolution = await fixture.ResolveAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.Null(resolution.Target);
		Assert.True(resolution.IsFailure);
		Assert.Contains("could not be prepared for the tests", resolution.Reason, StringComparison.Ordinal);
		Assert.Contains("InvalidOperationException", resolution.Reason, StringComparison.Ordinal);
		Assert.True(container.Disposed);
	}

	/// <summary>
	/// Verifies that an image setting that is not a container image reference is a failure that names the setting, and that it is reported before any container is created: it is a
	/// mistake in the developer's setup, which a skip would hide (the bug this guards against reported it as a Docker tier that cannot be provided).
	/// </summary>
	/// <param name="image">The value of <c>NETTILLER_IT_OPENSSH_IMAGE</c>.</param>
	[Theory]
	[InlineData("not a valid image!!")]
	[InlineData("UPPER/Case:tag")]
	[InlineData("a b")]
	[InlineData("openssh:")]
	[InlineData("registry.example/openssh@sha256:zz")]
	public async Task ResolveAsync_WithAnImageThatIsNotAnImageReference_FailsWithoutCreatingAContainer(string image)
	{
		// Arrange
		await using FakeOpenSshContainer container = new();
		List<string> images = [];
		CountingEngine engine = new(NoEngine);
		await using SshTargetFixture fixture = ContainerFixture(container, environment: new(StringComparer.Ordinal) { ["NETTILLER_IT_OPENSSH_IMAGE"] = image }, images: images, engine: engine.AskAsync);

		// Act
		SshTargetResolution resolution = await fixture.ResolveAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.Null(resolution.Target);
		Assert.True(resolution.IsFailure);
		Assert.Contains("NETTILLER_IT_OPENSSH_IMAGE", resolution.Reason, StringComparison.Ordinal);
		Assert.Contains(image, resolution.Reason, StringComparison.Ordinal);
		Assert.Empty(images);
		Assert.False(container.Started);
		Assert.Equal(0, engine.Calls);
	}

	/// <summary>
	/// Verifies that a valid image setting is the image of the container (trimmed), and that a blank one means the default image, like an unset one: a blank setting is not a mistake.
	/// </summary>
	[Fact]
	public async Task ResolveAsync_WithAnImageSetting_UsesItAndTreatsABlankOneAsUnset()
	{
		// Arrange
		async Task<string> ImageUsedAsync(string? setting)
		{
			List<string> images = [];
			await using FakeOpenSshContainer container = new();
			await using SshTargetFixture fixture = ContainerFixture(container, environment: new(StringComparer.Ordinal) { ["NETTILLER_IT_OPENSSH_IMAGE"] = setting }, images: images);
			SshTargetResolution resolution = await fixture.ResolveAsync(TestContext.Current.CancellationToken);
			Assert.NotNull(resolution.Target);
			return Assert.Single(images);
		}

		// Act
		string unset = await ImageUsedAsync(null);
		string blank = await ImageUsedAsync("  ");
		string custom = await ImageUsedAsync(" registry.example/team/openssh-server:1.2.3 ");

		// Assert
		Assert.False(string.IsNullOrWhiteSpace(unset));
		Assert.Equal(unset, blank);
		Assert.Equal("registry.example/team/openssh-server:1.2.3", custom);
	}

	/// <summary>
	/// Verifies that a bring-your-own host makes the container tier unnecessary: no container is created, and Docker is not asked, when the host is set.
	/// </summary>
	[Fact]
	public async Task ResolveAsync_WithABringYourOwnHost_NeverCreatesAContainer()
	{
		// Arrange
		List<string> images = [];
		await using FakeOpenSshContainer container = new();
		CountingEngine engine = new(EngineAvailable);
		await using SshTargetFixture fixture = ContainerFixture(container, environment: ByoEnvironment(), images: images, engine: engine.AskAsync);

		// Act
		SshTargetResolution resolution = await fixture.ResolveAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(SshTargetSource.BringYourOwn, resolution.Target?.Source);
		Assert.Empty(images);
		Assert.Equal(0, engine.Calls);
	}

	#endregion

	#region PollUntilAnsweredAsync

	/// <summary>
	/// Verifies the wait that the jump host fixtures use after they reload <c>sshd</c>: connection-level errors (the tunnel is not open yet, the old process still answers without
	/// forwarding) are retried until an attempt succeeds.
	/// </summary>
	[Fact]
	public async Task PollUntilAnsweredAsync_WhenTheConnectionFailsAtFirstThenWorks_RetriesAndReturnsNull()
	{
		// Arrange
		int attempts = 0;

		// Act
		string? reason = await SshTargetFixture.PollUntilAnsweredAsync(
			_ =>
			{
				attempts++;
				return Task.FromResult(attempts < 4 ? Refusal(Target(), nameof(DeviceConnectionException)) : Answer(Target()));
			},
			TimeSpan.FromSeconds(30),
			TimeSpan.FromMilliseconds(1));

		// Assert
		Assert.Null(reason);
		Assert.Equal(4, attempts);
	}

	/// <summary>
	/// Verifies that a rejected host key or a refused login ends the wait at once with the reason, after one attempt: neither can heal, and repeating a failed login until the time is up
	/// would count against the source address on OpenSSH 10.3 (the bug this guards against retried them for the whole minute).
	/// </summary>
	/// <param name="errorKind">The kind of error the attempt reports.</param>
	[Theory]
	[InlineData(nameof(DeviceHostKeyException))]
	[InlineData(nameof(DeviceAuthenticationException))]
	public async Task PollUntilAnsweredAsync_WhenTheHostKeyOrTheLoginIsRejected_StopsAfterOneAttemptWithTheReason(string errorKind)
	{
		// Arrange
		int attempts = 0;

		// Act
		string? reason = await SshTargetFixture.PollUntilAnsweredAsync(
			_ =>
			{
				attempts++;
				return Task.FromResult(Refusal(Target(), errorKind));
			},
			TimeSpan.FromSeconds(30),
			TimeSpan.FromMilliseconds(1));

		// Assert
		Assert.Equal(1, attempts);
		Assert.StartsWith($"{errorKind}: ", reason, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the wait is bounded and says what the last attempt reported when the time is up (a time limit of zero is up before the first pause, so the test does not wait).
	/// </summary>
	[Fact]
	public async Task PollUntilAnsweredAsync_WhenTheTimeIsUp_ReportsTheLastAttempt()
	{
		// Arrange
		int attempts = 0;

		// Act
		string? reason = await SshTargetFixture.PollUntilAnsweredAsync(
			_ =>
			{
				attempts++;
				return Task.FromResult(Refusal(Target(), nameof(DeviceConnectionException)));
			},
			TimeSpan.Zero,
			TimeSpan.FromMilliseconds(1));

		// Assert
		Assert.Equal(1, attempts);
		Assert.Contains("no answer within 0 s", reason, StringComparison.Ordinal);
		Assert.Contains($"{nameof(DeviceConnectionException)}: The connection failed.", reason, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an attempt that throws ends the wait with the exception named in the reason instead of propagating.
	/// </summary>
	[Fact]
	public async Task PollUntilAnsweredAsync_WhenAnAttemptThrows_ReportsItAsUnexpected()
	{
		// Act
		string? reason = await SshTargetFixture.PollUntilAnsweredAsync(
			_ => throw new InvalidOperationException("The NetTiller options are invalid."),
			TimeSpan.FromSeconds(30),
			TimeSpan.FromMilliseconds(1));

		// Assert
		Assert.Contains("failed unexpectedly", reason, StringComparison.Ordinal);
		Assert.Contains("InvalidOperationException", reason, StringComparison.Ordinal);
	}

	#endregion

	private static SshTarget Target() => new("127.0.0.1", 2222, "nt", "pw", null, "linux", new string('A', 43), SshTargetSource.Container, WritesAllowed: true, "test target");

	/// <summary>A container that does nothing but what the test scripts: it starts, prints a fingerprint, and records that it was disposed.</summary>
	private sealed class FakeOpenSshContainer : IOpenSshContainer
	{
		public const int PUBLISHED_PORT = 32768;

		public IContainer? Container => null;

		public string Hostname => "127.0.0.1";

		public Func<CancellationToken, Task> OnStart { get; init; } = static _ => Task.CompletedTask;

		public Func<IList<string>, ExecResult> OnExec { get; init; } = static _ => new ExecResult($"256 SHA256:{new string('A', 43)} root@test (ED25519)", string.Empty, 0);

		public List<string> Commands { get; } = [];

		public bool Started { get; private set; }

		public bool Disposed { get; private set; }

		public int GetMappedPublicPort(int containerPort) => containerPort == 2222 ? PUBLISHED_PORT : throw new ArgumentOutOfRangeException(nameof(containerPort));

		public Task StartAsync(CancellationToken cancellationToken)
		{
			Started = true;
			return OnStart(cancellationToken);
		}

		public Task<ExecResult> ExecAsync(IList<string> command, CancellationToken cancellationToken)
		{
			Commands.Add(string.Join(' ', command));
			return Task.FromResult(OnExec(command));
		}

		public ValueTask DisposeAsync()
		{
			Disposed = true;
			return ValueTask.CompletedTask;
		}
	}
}
