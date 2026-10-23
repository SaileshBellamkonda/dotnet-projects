// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using DotNet.Testcontainers.Images;

using IContainer = DotNet.Testcontainers.Containers.IContainer;

namespace GoldBull.NetTiller.TestKit.Fixtures;

/// <summary>
/// Finds the real SSH server of the T2 tests, once per test run and only when a test asks for it: a host the developer supplied, else a throwaway OpenSSH
/// container on the Docker engine this machine has, else nothing (the tests then skip with a reason, only because there is no engine).
/// </summary>
/// <remarks>
/// <para>
/// Resolution order: <c>NETTILLER_IT_HOST</c> (bring your own; requires <c>NETTILLER_IT_HOST_KEY</c>, <c>NETTILLER_IT_USER</c> and <c>NETTILLER_IT_PASSWORD</c>; optional
/// <c>NETTILLER_IT_PORT</c> (1 to 65535, default 22), <c>NETTILLER_IT_SECRET</c>, <c>NETTILLER_IT_DEVICE_TYPE</c> (default <c>linux</c>) and <c>NETTILLER_IT_ALLOW_WRITES=1</c>), then a
/// <c>linuxserver/openssh-server</c> container from Testcontainers, then a skip. The container tier needs no switch: it is detected (<see cref="DockerEngineProbe"/> pings the Docker engine once per
/// process), so it runs when an engine answers and skips with a reason when none does. The image can be replaced with <c>NETTILLER_IT_OPENSSH_IMAGE</c> (a value that is not a container image
/// reference is a mistake in the developer's setup and fails; a blank value means the default).
/// </para>
/// <para>
/// The host key is always pinned (Strict): for a bring-your-own host the fingerprint comes from the environment, for the container from
/// <c>ssh-keygen -lf</c> run inside it and cross-checked against what <see cref="INetTillerClient.TestConnectionAsync"/> reports.
/// </para>
/// <para>
/// The fixture never throws, and it tells a skip from a failure. A skip (<see cref="SshTargetResolution.Unavailable"/>) is only for a Docker tier that cannot be provided at all: no Docker engine answers
/// (<see cref="DockerEngineProbe"/>), and no bring-your-own host was named. Everything else is a failure (<see cref="SshTargetResolution.Failed"/>): a bring-your-own host that was asked for and is
/// unusable (missing or malformed settings, an unparsable <c>NETTILLER_IT_PORT</c>, no answer, a rejected pin or login), a malformed <c>NETTILLER_IT_OPENSSH_IMAGE</c>, a container that cannot be started
/// although the engine answered (no image that can be pulled, Testcontainers' resource reaper cannot connect, a start that timed out), a container that started but cannot be reached with its own key
/// or prepared for the tests, and an unexpected error inside the fixture. Reaching a server gets a short, bounded retry for connection-level errors only, because a host key or login failure cannot heal and
/// repeated login failures add up to a source-address penalty on OpenSSH 10.3.
/// </para>
/// <para>
/// On WSL with a Docker socket that Windows exposes (Rancher Desktop), Testcontainers connects to the wrong host and stalls until its reaper times out; the fix is the Testcontainers
/// setting <c>TESTCONTAINERS_HOST_OVERRIDE=127.0.0.1</c> in the environment, which every reason names. This code never sets it itself.
/// </para>
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects the fixture into the constructor of public test classes, which forces it to be public.")]
public sealed class SshTargetFixture : IAsyncLifetime
{
	private const string HOST_VARIABLE = "NETTILLER_IT_HOST";

	private const string ALLOW_WRITES_VARIABLE = "NETTILLER_IT_ALLOW_WRITES";

	private const string PORT_VARIABLE = "NETTILLER_IT_PORT";

	private const string USER_VARIABLE = "NETTILLER_IT_USER";

	private const string PASSWORD_VARIABLE = "NETTILLER_IT_PASSWORD";

	private const string SECRET_VARIABLE = "NETTILLER_IT_SECRET";

	private const string DEVICE_TYPE_VARIABLE = "NETTILLER_IT_DEVICE_TYPE";

	private const string HOST_KEY_VARIABLE = "NETTILLER_IT_HOST_KEY";

	private const string IMAGE_VARIABLE = "NETTILLER_IT_OPENSSH_IMAGE";

	private const string HOST_OVERRIDE_HINT = DockerEngineProbe.HOST_OVERRIDE_HINT;

	private const int SSH_PORT = 2222;

	private const string CONTAINER_USER = "nt";

	private const string HOST_KEY_FILE = "/config/ssh_host_keys/ssh_host_ed25519_key.pub";

	private const string READY_MESSAGE = "\\[ls\\.io-init\\] done\\.";

	// The build of linuxserver/openssh-server the tests were written against (OpenSSH 10.3). A moving tag such as "latest" would make the suite depend on the day it runs.
	private const string DEFAULT_IMAGE = "lscr.io/linuxserver/openssh-server:10.3_p1-r1-ls237";

	private static readonly TimeSpan _startTimeout = TimeSpan.FromSeconds(60);

	private static readonly TimeSpan _defaultStepTimeout = TimeSpan.FromSeconds(20);

	private static readonly TimeSpan _defaultRetryDelay = TimeSpan.FromMilliseconds(500);

	private static readonly TimeSpan _disposeTimeout = TimeSpan.FromSeconds(30);

	private readonly Func<string, string?> _environment;

	private readonly Func<SshTarget, CancellationToken, Task<DeviceProbeResult>> _probe;

	private readonly Func<CancellationToken, Task<DockerEngineStatus>> _engineProbe;

	private readonly TimeSpan _stepTimeout;

	private readonly TimeSpan _retryDelay;

	private readonly Func<string, string, string, IOpenSshContainer> _containerFactory;

	private readonly Lock _sync = new();

	private Task<SshTargetResolution>? _resolution;

	private IOpenSshContainer? _container;

	/// <summary>Initializes a new instance of the <see cref="SshTargetFixture"/> class that reads the real environment, asks the real Docker engine and connects with a real NetTiller client.</summary>
	public SshTargetFixture()
		: this(Environment.GetEnvironmentVariable, ProbeAsync, DockerEngineProbe.CheckAsync)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SshTargetFixture"/> class with its environment, connection probe, Docker engine probe and container supplied, so the resolution rules are testable without touching the process environment, the network or Docker.</summary>
	/// <param name="environment">Reads an environment variable; <see langword="null"/> when it is not set.</param>
	/// <param name="probe">Connects to a target and reports whether it answered with the pinned key.</param>
	/// <param name="engineProbe">Reports whether a Docker engine answers (asked only when no bring-your-own host is named and the image setting is valid). There is no default on purpose: a test that forgot it would reach for the real engine.</param>
	/// <param name="stepTimeout">How long reaching a server may take in all, retries included; <see langword="null"/> for 20 seconds.</param>
	/// <param name="retryDelay">The pause between two attempts to reach a server; <see langword="null"/> for 500 milliseconds.</param>
	/// <param name="containerFactory">Creates the container from the image, the name and the password of the login (it does not start it); <see langword="null"/> for a Testcontainers container.</param>
	internal SshTargetFixture(
		Func<string, string?> environment,
		Func<SshTarget, CancellationToken, Task<DeviceProbeResult>> probe,
		Func<CancellationToken, Task<DockerEngineStatus>> engineProbe,
		TimeSpan? stepTimeout = null,
		TimeSpan? retryDelay = null,
		Func<string, string, string, IOpenSshContainer>? containerFactory = null)
	{
		ArgumentNullException.ThrowIfNull(environment);
		ArgumentNullException.ThrowIfNull(probe);
		ArgumentNullException.ThrowIfNull(engineProbe);

		_environment = environment;
		_probe = probe;
		_engineProbe = engineProbe;
		_stepTimeout = stepTimeout ?? _defaultStepTimeout;
		_retryDelay = retryDelay ?? _defaultRetryDelay;
		_containerFactory = containerFactory ?? CreateDockerContainer;
	}

	/// <summary>Gets the container the fixture started, or <see langword="null"/> when the target is not a container (used by tests that reconfigure the server).</summary>
	public IContainer? Container => _container?.Container;

	/// <inheritdoc/>
	public ValueTask InitializeAsync() => ValueTask.CompletedTask; // Deliberately empty: nothing may start before a test that needs the server asks for it.

	/// <summary>
	/// Gets the SSH server, looking for it on the first call. Later calls, from any test, share the result.
	/// </summary>
	/// <param name="cancellationToken">A token that abandons the wait for the result (the search itself continues, bounded by its own timeouts).</param>
	/// <returns>The resolution: a target, or why there is none.</returns>
	public Task<SshTargetResolution> ResolveAsync(CancellationToken cancellationToken = default)
	{
		Task<SshTargetResolution> resolution;
		lock (_sync)
		{
			_resolution ??= Task.Run(FindAsync, CancellationToken.None);
			resolution = _resolution;
		}

		return resolution.WaitAsync(cancellationToken);
	}

	/// <summary>
	/// Returns the SSH server for a test, or ends the test: skipped when no server is available (no Docker engine answers and no host was named), failed when a host that was asked for is unusable,
	/// the container cannot be started on an engine that answers, or the container started but cannot be reached, skipped when the test writes and the server may not be written to.
	/// </summary>
	/// <param name="writes">Whether the test changes the server (uploads, overwrites, elevates, reconfigures).</param>
	/// <returns>The server.</returns>
	public async Task<SshTarget> RequireAsync(bool writes = false)
	{
		SshTargetResolution resolution = await ResolveAsync(TestContext.Current.CancellationToken);
		if (resolution.Target is null)
		{
			if (resolution.IsFailure)
			{
				Assert.Fail(resolution.Reason ?? "The requested SSH host is not usable.");
			}

			Assert.Skip(resolution.Reason ?? "No SSH server is available.");
		}

		SshTarget target = resolution.Target!;
		if (writes && !target.WritesAllowed)
		{
			Assert.Skip($"This test changes the target, and {ALLOW_WRITES_VARIABLE}=1 is not set for the bring-your-own host {target.Host}.");
		}

		return target;
	}

	/// <summary>
	/// Returns the container-backed server, or skips the test when the target is a bring-your-own host (a test that reconfigures the server needs its container).
	/// </summary>
	/// <returns>The server and its container.</returns>
	public async Task<(SshTarget Target, IContainer Container)> RequireContainerAsync()
	{
		SshTarget target = await RequireAsync(writes: true);
		IContainer? container = _container?.Container;
		if (target.Source != SshTargetSource.Container || container is null)
		{
			Assert.Skip("This test reconfigures the SSH server and therefore needs the Testcontainers OpenSSH container, not a bring-your-own host.");
		}

		return (target, container!);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		Task<SshTargetResolution>? resolution;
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
			// A search that is still running at the end of the run is given a moment, then abandoned; its container is disposed by the search itself or by the reaper.
			_ = await resolution.WaitAsync(_disposeTimeout);
		}
		catch (Exception ex) when (ex is TimeoutException or OperationCanceledException)
		{
			_ = ex;
		}

		IOpenSshContainer? container = _container;
		if (container is null)
		{
			return;
		}

		try
		{
			await container.DisposeAsync().AsTask().WaitAsync(_disposeTimeout);
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			// Disposal is best effort; Ryuk removes the container when the test process ends.
			_ = ex;
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The fixture must never throw: a throwing assembly fixture would fail every test in the assembly, including the ones that need no server. Every failure becomes the reason of a target that is unavailable (a skip) or unusable (a failure).")]
	private async Task<SshTargetResolution> FindAsync()
	{
		try
		{
			string? host = _environment(HOST_VARIABLE);
			if (!string.IsNullOrWhiteSpace(host))
			{
				return await ResolveBringYourOwnAsync(host);
			}

			return await StartContainerAsync();
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			// Not a Docker problem (those are handled where the container starts): a fault in the fixture itself must not hide as a skip.
			return SshTargetResolution.Failed($"Looking for an SSH server failed unexpectedly: {Describe(ex)}");
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The fixture must never throw; whatever goes wrong with a host the developer asked for is reported as a failure of that host.")]
	private async Task<SshTargetResolution> ResolveBringYourOwnAsync(string host)
	{
		string? fingerprint = NormalizeFingerprint(_environment(HOST_KEY_VARIABLE));
		string? user = _environment(USER_VARIABLE);
		string? password = _environment(PASSWORD_VARIABLE);

		if (fingerprint is null)
		{
			return SshTargetResolution.Failed($"{HOST_VARIABLE} is set, but {HOST_KEY_VARIABLE} is missing or is not a SHA-256 fingerprint. The host key of a bring-your-own host must be pinned (for example the output of `ssh-keygen -lf <host key>.pub`, `SHA256:...`); the tests never accept an unknown key.");
		}

		if (string.IsNullOrWhiteSpace(user) || password is null)
		{
			return SshTargetResolution.Failed($"{HOST_VARIABLE} is set, but {USER_VARIABLE} and {PASSWORD_VARIABLE} are not both set.");
		}

		if (!TryReadPort(out int port))
		{
			return SshTargetResolution.Failed($"{PORT_VARIABLE} is set to '{_environment(PORT_VARIABLE)}', which is not a port number (1 to 65535). Unset it to use port 22.");
		}

		string deviceType = _environment(DEVICE_TYPE_VARIABLE) is { Length: > 0 } configured ? configured : "linux";
		SshTarget target = new(
			host,
			port,
			user,
			password,
			_environment(SECRET_VARIABLE) is { Length: > 0 } secret ? secret : null,
			deviceType,
			fingerprint,
			SshTargetSource.BringYourOwn,
			string.Equals(_environment(ALLOW_WRITES_VARIABLE), "1", StringComparison.Ordinal),
			$"bring-your-own host {host}:{port.ToString(CultureInfo.InvariantCulture)} ({deviceType})");

		// A host the developer asked for that does not answer with the pinned key is a failure, not a skip.
		string? unreachable = await WaitUntilReachableAsync(target);
		return unreachable is null
			? SshTargetResolution.Available(target)
			: SshTargetResolution.Failed($"The bring-your-own host {host}:{port.ToString(CultureInfo.InvariantCulture)} cannot be used: {unreachable}");
	}

	/// <summary>Reads <c>NETTILLER_IT_PORT</c>: 22 when it is not set, otherwise a number from 1 to 65535.</summary>
	private bool TryReadPort(out int port)
	{
		string? text = _environment(PORT_VARIABLE);
		if (string.IsNullOrWhiteSpace(text))
		{
			port = 22;
			return true;
		}

		return int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out port) && port is >= 1 and <= 65_535;
	}

	/// <summary>
	/// Connects to the target until it answers with the pinned key, for at most the step timeout (see <see cref="PollUntilAnsweredAsync"/>).
	/// </summary>
	/// <returns><see langword="null"/> when the target answered; otherwise why it did not.</returns>
	private Task<string?> WaitUntilReachableAsync(SshTarget target) => PollUntilAnsweredAsync(token => _probe(target, token), _stepTimeout, _retryDelay);

	/// <summary>
	/// Repeats a connection attempt until it succeeds, for at most <paramref name="timeout"/>. Connection-level errors (refused, timed out, no prompt yet, a tunnel that is not open yet) are
	/// retried after a short pause; a host key or login failure ends the wait at once, because it cannot heal and repeated login failures count against the source address on OpenSSH 10.3.
	/// </summary>
	/// <remarks>
	/// The same rules serve every wait of the fixtures: for a server to come up, and for the jump host container to answer through the bastion after it reloaded <c>sshd</c>. A pause after
	/// the reload would prove nothing (a connection can still reach the old process); only a connection that works does.
	/// </remarks>
	/// <param name="attempt">Makes one connection attempt and reports how it ended; it is given a token that is cancelled when the time is up.</param>
	/// <param name="timeout">How long the whole wait, attempts and pauses included, may take.</param>
	/// <param name="retryDelay">The pause between two attempts.</param>
	/// <returns><see langword="null"/> when an attempt succeeded; otherwise why the wait ended without one.</returns>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever the attempt throws is the reason the target is not usable.")]
	internal static async Task<string?> PollUntilAnsweredAsync(Func<CancellationToken, Task<DeviceProbeResult>> attempt, TimeSpan timeout, TimeSpan retryDelay)
	{
		ArgumentNullException.ThrowIfNull(attempt);

		using CancellationTokenSource limit = new(timeout);
		string last = "no attempt finished";
		try
		{
			while (true)
			{
				DeviceProbeResult probe = await attempt(limit.Token);
				if (probe.Connected)
				{
					return null;
				}

				last = $"{probe.ErrorKind}: {probe.Error}";
				if (probe.ErrorKind is nameof(DeviceHostKeyException) or nameof(DeviceAuthenticationException))
				{
					return last;
				}

				await Task.Delay(retryDelay, limit.Token);
			}
		}
		catch (OperationCanceledException) when (limit.IsCancellationRequested)
		{
			return $"no answer within {timeout.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture)} s (last attempt: {last})";
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			return $"the connection attempt failed unexpectedly: {Describe(ex)} (last attempt: {last})";
		}
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The container is owned by the fixture and disposed in DisposeAsync, or here when the start fails.")]
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The fixture must never throw: no Docker engine is a skip, a container that cannot be started on an engine that answers, or one that started but is unusable, is a failure.")]
	private async Task<SshTargetResolution> StartContainerAsync()
	{
		string? configuredImage = _environment(IMAGE_VARIABLE);
		string image = string.IsNullOrWhiteSpace(configuredImage) ? DEFAULT_IMAGE : configuredImage.Trim();
		try
		{
			_ = new DockerImage(image);
		}
		catch (ArgumentException ex)
		{
			// Not a Docker problem: parsing a reference needs no daemon, so a value that does not parse is a mistake in the developer's setup, and a skip would hide it.
			return SshTargetResolution.Failed($"{IMAGE_VARIABLE} is set to '{image}', which is not a valid container image reference ({Describe(ex)}). Unset it to use the default image ({DEFAULT_IMAGE}).");
		}

		// Only now is Docker asked about: a bring-your-own host and a malformed image setting never need the engine. No engine is the one thing that makes this tier a skip.
		DockerEngineStatus engine = await _engineProbe(CancellationToken.None);
		if (!engine.IsAvailable)
		{
			return SshTargetResolution.Unavailable($"{engine.Reason} Set {HOST_VARIABLE} (with {HOST_KEY_VARIABLE}, {USER_VARIABLE}, {PASSWORD_VARIABLE}) to test against your own server instead.");
		}

		string password = Convert.ToHexString(RandomNumberGenerator.GetBytes(12));
		string name = "nt-it-standalone-" + Guid.NewGuid().ToString("N")[..8];
		IOpenSshContainer? container = null;

		try
		{
			try
			{
				container = _containerFactory(image, name, password);

				using CancellationTokenSource start = new(_startTimeout);
				await container.StartAsync(start.Token);
			}
			catch (Exception ex) when (ex is not OutOfMemoryException)
			{
				// The engine answered, so this is not a missing Docker: no image that can be pulled, an unreachable resource reaper, a start that timed out. The tier must not silently disappear.
				return SshTargetResolution.Failed(
					$"No OpenSSH container could be started although the Docker engine is reachable ({Describe(ex)}). {Hint()} Set {HOST_VARIABLE} (with {HOST_KEY_VARIABLE}, {USER_VARIABLE}, {PASSWORD_VARIABLE}) to test against your own server instead.");
			}

			try
			{
				using CancellationTokenSource exec = new(_stepTimeout);
				ExecResult keyResult = await container.ExecAsync(["ssh-keygen", "-lf", HOST_KEY_FILE], exec.Token);
				string? fingerprint = keyResult.ExitCode == 0 ? NormalizeFingerprint(keyResult.Stdout.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(static part => part.StartsWith("SHA256:", StringComparison.Ordinal))) : null;
				if (fingerprint is null)
				{
					return SshTargetResolution.Failed($"The OpenSSH container {name} started, but `ssh-keygen -lf {HOST_KEY_FILE}` in it did not print a SHA256 fingerprint (exit code {keyResult.ExitCode}): {keyResult.Stderr}");
				}

				SshTarget target = new(
					container.Hostname,
					container.GetMappedPublicPort(SSH_PORT),
					CONTAINER_USER,
					password,
					password,
					"linux",
					fingerprint,
					SshTargetSource.Container,
					WritesAllowed: true,
					$"container {name} ({image})");

				// Cross-check: the key the server presents over the wire is the key `ssh-keygen` printed from inside the container, pinned Strict. sshd may still be starting: retried briefly.
				string? unreachable = await WaitUntilReachableAsync(target);
				if (unreachable is not null)
				{
					return SshTargetResolution.Failed($"The OpenSSH container {name} started, but a pinned connection to it failed: {unreachable}. {StartedHint()}");
				}

				_container = container;
				container = null;
				return SshTargetResolution.Available(target);
			}
			catch (Exception ex) when (ex is not OutOfMemoryException)
			{
				// The container runs, so this is not a missing Docker: something about the server or the fixture is broken, and the tier must not silently disappear.
				return SshTargetResolution.Failed($"The OpenSSH container {name} started, but it could not be prepared for the tests: {Describe(ex)}. {StartedHint()}");
			}
		}
		finally
		{
			if (container is not null)
			{
				try
				{
					await container.DisposeAsync().AsTask().WaitAsync(_disposeTimeout);
				}
				catch (Exception ex) when (ex is not OutOfMemoryException)
				{
					_ = ex;
				}
			}
		}
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller owns the container and disposes it.")]
	private static DockerOpenSshContainer CreateDockerContainer(string image, string name, string password) => new(new ContainerBuilder(image)
		.WithName(name)
		.WithLabel("goldbull.nettiller.it", "standalone-tests")
		.WithEnvironment("PUID", "1000")
		.WithEnvironment("PGID", "1000")
		.WithEnvironment("TZ", "Etc/UTC")
		.WithEnvironment("PASSWORD_ACCESS", "true")
		.WithEnvironment("USER_NAME", CONTAINER_USER)
		.WithEnvironment("USER_PASSWORD", password)
		.WithEnvironment("SUDO_ACCESS", "true")
		.WithPortBinding(SSH_PORT, true)
		.WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged(READY_MESSAGE))
		.Build());

	private static async Task<DeviceProbeResult> ProbeAsync(SshTarget target, CancellationToken cancellationToken)
	{
		ServiceCollection services = new();
		services.AddNetTillerWithDefaultDrivers(target.Apply).UseSshProtocol(target.ApplySsh);
		using ServiceProvider provider = services.BuildServiceProvider();
		return await provider.GetRequiredService<INetTillerClient>().TestConnectionAsync(target.ToDeviceTarget(), cancellationToken);
	}

	internal static string? NormalizeFingerprint(string? value)
	{
		if (string.IsNullOrWhiteSpace(value))
		{
			return null;
		}

		string trimmed = value.Trim();
		if (trimmed.StartsWith("SHA256:", StringComparison.OrdinalIgnoreCase))
		{
			trimmed = trimmed["SHA256:".Length..];
		}

		trimmed = trimmed.TrimEnd('=');
		return trimmed.Length == 43 ? trimmed : null;
	}

	private static string Describe(Exception exception) => exception is OperationCanceledException
		? "timed out"
		: exception.GetType().Name + ": " + exception.Message.Split('\n')[0].Trim();

	private static string StartedHint() =>
		$"If the container's published port is not reachable from this machine (a Docker daemon on another host, or one that WSL shares from Windows), set {HOST_OVERRIDE_HINT} in the environment.";

	private static string Hint() =>
		$"If Docker is running and Testcontainers fails with 'Initialization has been cancelled' (its resource reaper is unreachable, which happens on WSL when the Docker socket is shared from Windows, for example Rancher Desktop), set {HOST_OVERRIDE_HINT} in the environment.";
}

/// <summary>
/// The part of a throwaway OpenSSH container that <see cref="SshTargetFixture"/> uses, so that what the fixture does when the container cannot be started, prepared or reached is testable
/// without Docker.
/// </summary>
internal interface IOpenSshContainer : IAsyncDisposable
{
	/// <summary>Gets the Testcontainers container behind this one, for the tests that reconfigure the server; <see langword="null"/> for a test double.</summary>
	IContainer? Container { get; }

	/// <summary>Gets the host name to reach the published ports at.</summary>
	string Hostname { get; }

	/// <summary>Gets the host port that a container port is published on.</summary>
	/// <param name="containerPort">The port inside the container.</param>
	/// <returns>The port on the host.</returns>
	int GetMappedPublicPort(int containerPort);

	/// <summary>Starts the container and waits until it is ready.</summary>
	/// <param name="cancellationToken">A token that abandons the start.</param>
	/// <returns>A task that completes when the container is ready.</returns>
	Task StartAsync(CancellationToken cancellationToken);

	/// <summary>Runs a command inside the container.</summary>
	/// <param name="command">The command and its arguments.</param>
	/// <param name="cancellationToken">A token that abandons the command.</param>
	/// <returns>Its output and exit code.</returns>
	Task<ExecResult> ExecAsync(IList<string> command, CancellationToken cancellationToken);
}

/// <summary>An <see cref="IOpenSshContainer"/> that is a real Testcontainers container.</summary>
/// <param name="container">The container.</param>
internal sealed class DockerOpenSshContainer(IContainer container) : IOpenSshContainer
{
	/// <inheritdoc/>
	public IContainer? Container => container;

	/// <inheritdoc/>
	public string Hostname => container.Hostname;

	/// <inheritdoc/>
	public int GetMappedPublicPort(int containerPort) => container.GetMappedPublicPort(containerPort);

	/// <inheritdoc/>
	public Task StartAsync(CancellationToken cancellationToken) => container.StartAsync(cancellationToken);

	/// <inheritdoc/>
	public Task<ExecResult> ExecAsync(IList<string> command, CancellationToken cancellationToken) => container.ExecAsync(command, cancellationToken);

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => container.DisposeAsync();
}
