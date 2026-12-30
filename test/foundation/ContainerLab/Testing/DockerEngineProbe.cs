// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Docker.DotNet;

namespace GoldBull.ContainerLab.Testing;

/// <summary>
/// The outcome of asking whether a Docker engine answers: reachable, or why not.
/// </summary>
/// <param name="IsAvailable">Whether the engine answered a ping.</param>
/// <param name="Reason">Why the engine is not reachable (it always names the <c>TESTCONTAINERS_HOST_OVERRIDE=127.0.0.1</c> hint); <see langword="null"/> when it is.</param>
internal sealed record DockerEngineStatus(bool IsAvailable, string? Reason)
{
	/// <summary>Creates the status of a reachable engine.</summary>
	/// <returns>The status.</returns>
	public static DockerEngineStatus Available() => new(true, null);

	/// <summary>Creates the status of an engine that cannot be reached.</summary>
	/// <param name="reason">Why the engine is not reachable.</param>
	/// <returns>The status.</returns>
	public static DockerEngineStatus Unreachable(string reason) => new(false, reason);
}

/// <summary>
/// Finds out, once per process and endpoint, whether a Docker engine answers: the single test-side question behind every Docker-backed fixture ("is there an engine to run containers on?").
/// A reachable engine means the Docker tier runs, and a container that then cannot be started is a failure; an unreachable one means the tier cannot be provided here, and the tests skip.
/// </summary>
/// <remarks>
/// <para>
/// The check is a Docker API ping with a short time limit, made with <c>new DockerClientBuilder().Build()</c>: the same client that <c>ContainerLabOrphanSweeper</c> and the Docker-backed tests of
/// ContainerLab use, so the probe and those tests always look at the same endpoint (environment variables such as <c>DOCKER_HOST</c>, the active Docker context, then the platform default).
/// Testcontainers' own <c>TestcontainersSettings.OS.DockerEndpointAuthConfig</c> is deliberately not used: it falls back to the platform default socket when <c>DOCKER_HOST</c> points at a dead
/// socket, so the probe would report an engine as reachable that the client of those tests cannot reach, and it resolves once per process and cannot be pointed away from a live engine.
/// </para>
/// <para>
/// The result is cached for the process, keyed by the value of <c>DOCKER_HOST</c> at the time of the call, so a fixture asked by many tests pings once, and a test that changes the variable on purpose
/// (<c>ContainerLabOrphanSweeperDockerDaemonUnavailableTests</c> points it at a socket that cannot exist) can never leave its answer behind for another test. That test also shares a non-parallel
/// collection with every caller of the probe in its assembly, so no caller reads the variable while it is changed. The check never throws: every failure is a status. A caller that gives up waiting
/// does not cancel the check or the cached answer.
/// </para>
/// <para>
/// This code never sets <c>TESTCONTAINERS_HOST_OVERRIDE</c>; the reason only names it, because on WSL with a Docker socket that Windows exposes (Rancher Desktop) the engine answers but Testcontainers
/// connects to the wrong host, which shows up as a container that cannot start (a failure, as intended), and the setting is the fix.
/// </para>
/// </remarks>
internal sealed class DockerEngineProbe
{
	/// <summary>The Testcontainers setting that fixes a Docker socket shared from Windows into WSL, as it is named in every reason.</summary>
	internal const string HOST_OVERRIDE_HINT = "TESTCONTAINERS_HOST_OVERRIDE=127.0.0.1";

	private const string DOCKER_HOST_VARIABLE = "DOCKER_HOST";

	private static readonly TimeSpan _pingTimeout = TimeSpan.FromSeconds(5);

	private static readonly DockerEngineProbe _shared = new(static () => Environment.GetEnvironmentVariable(DOCKER_HOST_VARIABLE), PingEngineAsync, _pingTimeout);

	private readonly Func<string?> _endpoint;

	private readonly Func<CancellationToken, Task> _ping;

	private readonly TimeSpan _timeout;

	private readonly Lock _sync = new();

	private readonly Dictionary<string, Task<DockerEngineStatus>> _cache = new(StringComparer.Ordinal);

	/// <summary>Initializes a new instance of the <see cref="DockerEngineProbe"/> class with its endpoint, ping and time limit supplied, so the caching rules are testable without Docker.</summary>
	/// <param name="endpoint">Reads the value of <c>DOCKER_HOST</c> (the cache key); <see langword="null"/> or empty when it is not set.</param>
	/// <param name="ping">Pings the engine; it throws when the engine does not answer, and is given a token that is cancelled when the time limit is up.</param>
	/// <param name="timeout">How long the ping may take.</param>
	internal DockerEngineProbe(Func<string?> endpoint, Func<CancellationToken, Task> ping, TimeSpan timeout)
	{
		ArgumentNullException.ThrowIfNull(endpoint);
		ArgumentNullException.ThrowIfNull(ping);

		_endpoint = endpoint;
		_ping = ping;
		_timeout = timeout;
	}

	/// <summary>
	/// Checks the Docker engine of this process, pinging it on the first call for the current value of <c>DOCKER_HOST</c>. Later calls, from any test, share the result.
	/// </summary>
	/// <param name="cancellationToken">A token that abandons the wait for the result (the check itself continues, bounded by its own time limit).</param>
	/// <returns>The status: reachable, or why not.</returns>
	internal static Task<DockerEngineStatus> CheckAsync(CancellationToken cancellationToken = default) => _shared.ProbeAsync(cancellationToken);

	/// <summary>
	/// Checks the engine this instance was given, pinging it on the first call for the current endpoint value. Later calls with the same value share the result.
	/// </summary>
	/// <param name="cancellationToken">A token that abandons the wait for the result (the check itself continues, bounded by its own time limit).</param>
	/// <returns>The status: reachable, or why not.</returns>
	internal Task<DockerEngineStatus> ProbeAsync(CancellationToken cancellationToken = default)
	{
		string endpoint = _endpoint() ?? string.Empty;
		Task<DockerEngineStatus>? status;
		lock (_sync)
		{
			if (!_cache.TryGetValue(endpoint, out status))
			{
				status = Task.Run(() => PingWithinTheLimitAsync(endpoint), CancellationToken.None);
				_cache[endpoint] = status;
			}
		}

		return status.WaitAsync(cancellationToken);
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The probe must never throw: whatever goes wrong while pinging (a malformed DOCKER_HOST, a refused connection, a missing socket) is the reason the engine is not reachable.")]
	private async Task<DockerEngineStatus> PingWithinTheLimitAsync(string endpoint)
	{
		using CancellationTokenSource limit = new(_timeout);
		try
		{
			await _ping(limit.Token).ConfigureAwait(false);
			return DockerEngineStatus.Available();
		}
		catch (OperationCanceledException) when (limit.IsCancellationRequested)
		{
			return Unreachable(endpoint, $"it did not answer within {_timeout.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture)} s");
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			return Unreachable(endpoint, $"{ex.GetType().Name}: {ex.Message.Split('\n')[0].Trim()}");
		}
	}

	private static DockerEngineStatus Unreachable(string endpoint, string detail)
	{
		string where = endpoint.Length > 0 ? $"{DOCKER_HOST_VARIABLE}={endpoint}" : $"the default Docker endpoint ({DOCKER_HOST_VARIABLE} is not set)";
		return DockerEngineStatus.Unreachable(
			$"No Docker engine is reachable at {where} ({detail}), so the Docker-backed tests cannot run. Start Docker, or point {DOCKER_HOST_VARIABLE} at the engine. If Docker is running and Testcontainers fails with 'Initialization has been cancelled' (its resource reaper is unreachable, which happens on WSL when the Docker socket is shared from Windows, for example Rancher Desktop), set {HOST_OVERRIDE_HINT} in the environment.");
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The client is disposed by the using declaration.")]
	private static async Task PingEngineAsync(CancellationToken cancellationToken)
	{
		// On these runtimes Berth reaches an engine inside WSL, which DOCKER_HOST does not name. A runtime that does not
		// work fails the test that starts its first container.
		if (OperatingSystem.IsWindows() && Environment.GetEnvironmentVariable("GB_BERTH_RUNTIME") is "wsl" or "wslc")
		{
			return;
		}

		using DockerClient client = new DockerClientBuilder().Build();
		await client.System.PingAsync(cancellationToken).ConfigureAwait(false);
	}
}
