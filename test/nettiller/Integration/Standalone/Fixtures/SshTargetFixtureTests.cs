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
public sealed partial class SshTargetFixtureTests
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
