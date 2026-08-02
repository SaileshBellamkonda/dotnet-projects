// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Docker.DotNet.Models;

using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Configurations;
using DotNet.Testcontainers.Containers;

using Microsoft.Extensions.Logging;
// System.ComponentModel (a repo-wide global using) also declares an IContainer type; an explicit alias disambiguates every use of Testcontainers' own IContainer
// in this file instead of fully qualifying it at every call site. The alias takes priority over both namespace-level usings above for this one identifier.
using IContainer = DotNet.Testcontainers.Containers.IContainer;

namespace GoldBull.ContainerLab.Runner;

/// <summary>
/// Builds, starts, and drives the <c>ghcr.io/srl-labs/clab</c> Testcontainers helper container that runs the real <c>containerlab</c> binary on behalf of this
/// library.
/// </summary>
/// <remarks>
/// <para>
/// Every fact this type relies on was confirmed, reflection- and reproduction-verified, by this library's early Docker spike against the real
/// <c>ghcr.io/srl-labs/clab:0.79.0</c> image and a real Docker daemon (Rancher Desktop/WSL2, dockerd 29.5.3) — not approximated from documentation. Three findings
/// from that spike changed this type from "build it" to "build it with required resilience," reflected directly below:
/// </para>
/// <para>
/// <b>1. The bind-mount race.</b> Applying the helper container's multiple bind mounts (<c>docker.sock</c>, <c>netns</c>, <c>/etc/hosts</c>, the containers
/// directory, and the shared workdir) through a <i>mix</i> of the typed <c>WithBindMount</c> fluent method and <c>HostConfig.Binds</c> (set through
/// <c>WithCreateParameterModifier</c>) intermittently corrupted the <c>docker.sock</c> bind — the daemon sometimes replaced it with an empty auto-created
/// file/directory instead of the real socket (reproduced in 2 of 3 identical runs in one batch; a plain <c>docker run</c> CLI with the same flags worked every
/// time). Every mount for this container is therefore set exactly once, through a single <c>HostConfig.Binds</c> list inside one <c>WithCreateParameterModifier</c>
/// call (<see cref="ConfigureHostConfig"/>) — the typed <c>WithBindMount</c> fluent method is never called on this container, for any mount, for any reason.
/// The residual flakiness on Rancher Desktop for WSL2 was later traced to bind SOURCES that do not exist on the host (<c>/var/run/netns</c>,
/// <c>/var/lib/docker/containers</c>, the workdir): each such bind is turned into a private tmpfs instead of a shared directory, intermittently, and the damage
/// spreads to the other binds of the same container (measured: with those sources absent only 1 to 3 of 8 helpers had working <c>docker.sock</c> and workdir
/// binds; with them created beforehand 32 of 32 did). <see cref="StartAsync"/> therefore creates every source first (see <c>EnsureHostDirectoriesAsync</c>).
/// </para>
/// <para>
/// <b>2. The helper is not verified usable just because <c>StartAsync</c> returned.</b> Because of finding 1, a started container can still have a corrupted
/// mount. <see cref="StartAsync"/> therefore execs a cheap readiness check (<c>sh -c "test -S /var/run/docker.sock"</c>) after every container-creation attempt
/// and retries the whole sequence, with a bounded number of attempts and a fixed delay (<see cref="ContainerLabHostOptions.HelperContainerMaxStartAttempts"/>,
/// <see cref="ContainerLabHostOptions.HelperContainerStartRetryDelay"/>), before giving up. This is required resilience the spike's own evidence demands, not
/// speculative hardening.
/// </para>
/// <para>
/// <b>3. The <c>/etc/hosts</c> single-file bind mount is hard-broken on at least one real, supported Docker setup</b> (reproduced every time on Rancher
/// Desktop/WSL2: <c>error mounting "..." to rootfs at "/etc/hosts": not a directory</c> — a known single-file-bind limitation of that setup). This mount is
/// therefore best-effort: <see cref="StartAsync"/> attempts container creation with every mount including <c>/etc/hosts</c> first; if that specific, precisely
/// detected failure shape occurs (<see cref="IsEtcHostsBindFailure"/>), it logs a warning and retries creation once, for that same attempt, without the
/// <c>/etc/hosts</c> mount. If the retry without <c>/etc/hosts</c> also fails, that new failure (not the original <c>/etc/hosts</c> one) is what surfaces — once
/// the known single-file-bind cause has been ruled out, the new failure is the more useful diagnostic. The consequence of running without this mount is
/// documented, not silently absorbed: inter-node hostname resolution via containerlab's own <c>/etc/hosts</c> entries will not reach the real host's file on such
/// a setup; nodes remain reachable by IP address or published port.
/// </para>
/// </remarks>
/// <seealso cref="ContainerLabHostOptions"/>
/// <seealso cref="ContainerLabException"/>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated only through its own static StartAsync factory, not via DI or reflection; CA1812 cannot see that factory.")]
internal sealed class ContainerLabHelperContainer : IAsyncDisposable
{
	private const string ETC_HOSTS_PATH_MARKER = "/etc/hosts";
	private const string NOT_A_DIRECTORY_MARKER = "not a directory";

	// Real (non-symlink) paths of the helper's other bind sources, created on the host before the helper mounts them (see EnsureHostDirectoriesAsync).
	// /var/run is a symlink to /run on every mainstream distro, so the netns directory is created through /run.
	private static readonly string[] OptionalBindSourceDirectories = ["/run/netns", "/var/lib/docker/containers"];

	private readonly IContainer _container;
	private bool _disposed;

	private ContainerLabHelperContainer(IContainer container)
	{
		_container = container;
	}

	/// <summary>Gets the helper container's reachable hostname.</summary>
	/// <value>Honors <c>TESTCONTAINERS_HOST_OVERRIDE</c>, exactly as Testcontainers' own <see cref="IContainer.Hostname"/> does — confirmed in the early Docker spike, still required on at least one real Docker setup (Rancher Desktop/WSL2) to reach published ports.</value>
	public string Hostname => _container.Hostname;

	/// <summary>
	/// Starts a containerlab helper container and verifies it is usable before returning it, retrying with bounded backoff on failure.
	/// </summary>
	/// <param name="sharedWorkdirHostPath">
	/// The per-lab-unique host path to bind-mount into the helper container at the same path, so containerlab (running inside the helper, over the
	/// bind-mounted <c>docker.sock</c>) can bind-mount subdirectories of it into the node containers it creates. Chosen and owned by the caller (for example
	/// <c>ContainerLabEnvironment.DeployAsync</c>, a later piece and not part of this layer) — this type never computes or defaults it. The directory is
	/// created from inside the helper: the helper bind-mounts the path's PARENT directory (created on the Docker host beforehand by a throwaway container
	/// that binds an existing ancestor), because a bind source that does not exist on the host is not reliably created there on every Docker setup (see
	/// <c>EnsureHostDirectoriesAsync</c>).
	/// </param>
	/// <param name="labName">
	/// The resolved (per-deploy-unique) lab name to apply as this helper container's own <see cref="ContainerLabEnvironment.OWNERSHIP_LABEL_KEY"/> label
	/// value, so <see cref="ContainerLabOrphanSweeper"/> can identify the helper container as owned by this specific lab, the same way it identifies the
	/// lab's node containers.
	/// </param>
	/// <param name="options">The helper container options.</param>
	/// <param name="logger">An optional logger for the <c>/etc/hosts</c> best-effort fallback warning and per-attempt diagnostics, or <see langword="null"/> to log nothing.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the started, verified-usable helper container.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="sharedWorkdirHostPath"/> or <paramref name="labName"/> is <see langword="null"/>, empty, or whitespace.</exception>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> is <see langword="null"/>.</exception>
	/// <exception cref="ContainerLabException">
	/// Thrown with code <see cref="ContainerLabErrorCodes.HELPER_CONTAINER_UNAVAILABLE"/> when every attempt (up to
	/// <see cref="ContainerLabHostOptions.HelperContainerMaxStartAttempts"/>) fails to produce a container that passes the readiness check.
	/// </exception>
	/// <remarks>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// <para>
	/// See this type's class-level remarks for why the bounded retry, the readiness check, and the <c>/etc/hosts</c> fallback are all required resilience
	/// confirmed by the early Docker spike, not speculative hardening.
	/// </para>
	/// </remarks>
	public static async Task<ContainerLabHelperContainer> StartAsync(
		string sharedWorkdirHostPath,
		string labName,
		ContainerLabHostOptions options,
		ILogger? logger = null,
		CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(sharedWorkdirHostPath);
		ArgumentException.ThrowIfNullOrWhiteSpace(labName);
		ArgumentNullException.ThrowIfNull(options);

		int maxAttempts = Math.Max(1, options.HelperContainerMaxStartAttempts);
		Exception lastFailure = new InvalidOperationException("Unreachable: the startup loop always records a failure before exiting without returning.");

		// The shared workdir's parent must already exist on the Docker host before it is bind-mounted: see EnsureHostDirectoriesAsync.
		await EnsureHostDirectoriesAsync(GetWorkdirParent(sharedWorkdirHostPath), labName, options, cancellationToken).ConfigureAwait(false);

		for (int attempt = 1; attempt <= maxAttempts; attempt++)
		{
			cancellationToken.ThrowIfCancellationRequested();

			IContainer? container = null;
			try
			{
				container = await CreateAndStartAsync(sharedWorkdirHostPath, labName, options, logger, cancellationToken).ConfigureAwait(false);
				if (await IsUsableAsync(container, cancellationToken).ConfigureAwait(false))
				{
					// The helper binds the workdir's PARENT (a directory that exists on the host), so the per-lab directory is created from inside.
					// It is then a real host directory that node containers can bind-mount subpaths of.
					ExecResult mkdir = await container.ExecAsync(["mkdir", "-p", sharedWorkdirHostPath], cancellationToken).ConfigureAwait(false);
					if (mkdir.ExitCode != 0)
					{
						throw ContainerLabException.Create(
							ContainerLabErrorCodes.HELPER_CONTAINER_UNAVAILABLE,
							$"The helper container could not create the shared workdir ('mkdir -p' exited with code {mkdir.ExitCode}): {mkdir.Stderr}");
					}

					return new ContainerLabHelperContainer(container);
				}

				lastFailure = ContainerLabException.Create(
					ContainerLabErrorCodes.HELPER_CONTAINER_UNAVAILABLE,
					$"The helper container started on attempt {attempt} of {maxAttempts} but failed its readiness check ('test -S /var/run/docker.sock' did not succeed).");
			}
			catch (Exception ex) when (ex is not OperationCanceledException)
			{
				lastFailure = ex;
			}

			if (container is not null)
			{
				await container.DisposeAsync().ConfigureAwait(false);
			}

			if (logger is not null)
			{
				ContainerLabRunnerLog.HelperContainerStartAttemptFailed(logger, lastFailure, attempt, maxAttempts);
			}

			if (attempt < maxAttempts)
			{
				await Task.Delay(options.HelperContainerStartRetryDelay, cancellationToken).ConfigureAwait(false);
			}
		}

		throw ContainerLabException.Create(
			ContainerLabErrorCodes.HELPER_CONTAINER_UNAVAILABLE,
			$"The containerlab helper container could not be started and verified usable after {maxAttempts} attempt(s).",
			lastFailure);
	}

	/// <summary>
	/// Runs a command inside the helper container.
	/// </summary>
	/// <param name="command">The command and its arguments, as separate argv elements (see <see cref="ContainerLabArgumentBuilder"/>).</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the exec result: standard output, standard error, and exit code.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="command"/> is <see langword="null"/>.</exception>
	/// <exception cref="ObjectDisposedException">Thrown when this instance has already been disposed.</exception>
	/// <remarks>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	public async Task<ExecResult> ExecAsync(IList<string> command, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(command);
		ObjectDisposedException.ThrowIf(_disposed, this);

		return await _container.ExecAsync(command, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Writes content into the helper container's filesystem (and, when the target path falls under the shared workdir bind mount, onto the real
	/// daemon-host filesystem at the same path).
	/// </summary>
	/// <param name="content">The content to write.</param>
	/// <param name="path">The absolute destination path inside the helper container.</param>
	/// <param name="owner">The destination file's owning user ID.</param>
	/// <param name="group">The destination file's owning group ID.</param>
	/// <param name="permissions">The destination file's permissions.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="content"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="path"/> is <see langword="null"/>, empty, or whitespace.</exception>
	/// <exception cref="ObjectDisposedException">Thrown when this instance has already been disposed.</exception>
	/// <remarks>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// <para>
	/// Confirmed in the early Docker spike: a file written here under the shared workdir path is visible, by reading it back through a second, independent helper
	/// container mounting the same host path, because the shared workdir is a real daemon-host bind mount, not a container-private layer.
	/// </para>
	/// </remarks>
	public async Task CopyAsync(byte[] content, string path, uint owner, uint group, UnixFileModes permissions, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(content);
		ArgumentException.ThrowIfNullOrWhiteSpace(path);
		ObjectDisposedException.ThrowIf(_disposed, this);

		await _container.CopyAsync(content, path, owner, group, permissions, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Stops and removes the helper container.
	/// </summary>
	/// <returns>A <see cref="ValueTask"/> representing the asynchronous operation.</returns>
	/// <remarks>
	/// <para>
	/// This method accepts no <see cref="CancellationToken"/>, matching <see cref="IAsyncDisposable"/>'s own contract: disposal always runs to completion.
	/// </para>
	/// <para>
	/// Idempotent: calling this more than once after the first call has no further effect. Removing the shared workdir this container's caller bind-mounted
	/// into it, and the per-lab/label orphan sweep, are concerns of <c>DeployedContainerLab</c> (a later piece, not part of this layer), not this method.
	/// </para>
	/// </remarks>
	public async ValueTask DisposeAsync()
	{
		if (_disposed)
		{
			return;
		}

		_disposed = true;
		await _container.DisposeAsync().ConfigureAwait(false);
	}

	/// <summary>
	/// Determines whether an exception matches the known, reproduced-every-time failure shape of the helper container's best-effort <c>/etc/hosts</c> bind
	/// mount: Docker's own error text when it tries to bind a single file over a path the container image expects to be a directory (a known Rancher
	/// Desktop/WSL2 single-file-bind limitation, reproduced in the early Docker spike).
	/// </summary>
	/// <param name="exception">The exception to inspect, or <see langword="null"/>. The inner-exception chain is also searched, to a bounded depth.</param>
	/// <returns><see langword="true"/> if <paramref name="exception"/> or an exception in its inner-exception chain carries the known failure text; otherwise, <see langword="false"/>.</returns>
	/// <remarks>
	/// <para>
	/// A pure text match with no Docker/process coupling, factored out specifically so it is unit-testable without Docker. The two substrings this checks for
	/// (<c>/etc/hosts</c> and <c>not a directory</c>) were captured from the early Docker spike's reproduction of the raw runc/OCI runtime error (<code>error mounting
	/// "..." to rootfs at "/etc/hosts": not a directory</code>) and may not match every Docker version's wording of the same underlying error.
	/// </para>
	/// <para>
	/// Deliberately escape-agnostic: <c>Docker.DotNet</c>'s own <c>DockerApiException</c> carries the raw HTTP response body in its message, which embeds this
	/// text as a JSON string value — so the quotes around <c>/etc/hosts</c> arrive backslash-escaped (<c>\"/etc/hosts\"</c>), not as the plain, unescaped form a
	/// `docker` CLI error would show. Matching two plain substrings with no quote characters at all works unchanged whichever form the message carries.
	/// </para>
	/// </remarks>
	internal static bool IsEtcHostsBindFailure(Exception? exception) => ContainsEtcHostsFailureMarker(exception, 0);

	private static bool ContainsEtcHostsFailureMarker(Exception? exception, int depth)
	{
		if (exception is null || depth > 8)
		{
			return false;
		}

		bool matches = exception.Message.Contains(ETC_HOSTS_PATH_MARKER, StringComparison.Ordinal)
			&& exception.Message.Contains(NOT_A_DIRECTORY_MARKER, StringComparison.Ordinal);

		return matches || ContainsEtcHostsFailureMarker(exception.InnerException, depth + 1);
	}

	private static async Task<IContainer> CreateAndStartAsync(string sharedWorkdirHostPath, string labName, ContainerLabHostOptions options, ILogger? logger, CancellationToken cancellationToken)
	{
		try
		{
			return await BuildAndStartAsync(sharedWorkdirHostPath, labName, options, includeEtcHosts: true, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is not OperationCanceledException && IsEtcHostsBindFailure(ex))
		{
			if (logger is not null)
			{
				ContainerLabRunnerLog.EtcHostsBindMountUnavailable(logger);
			}

			return await BuildAndStartAsync(sharedWorkdirHostPath, labName, options, includeEtcHosts: false, cancellationToken).ConfigureAwait(false);
		}
	}

	private static async Task<IContainer> BuildAndStartAsync(string sharedWorkdirHostPath, string labName, ContainerLabHostOptions options, bool includeEtcHosts, CancellationToken cancellationToken)
	{
		ContainerBuilder builder = new ContainerBuilder(options.ImageTag)
			.WithPrivileged(true)
			.WithEntrypoint("sleep")
			.WithCommand("infinity")
			.WithLabel(ContainerLabEnvironment.OWNERSHIP_LABEL_KEY, labName)
			.WithCreateParameterModifier(parameters => ConfigureHostConfig(parameters, sharedWorkdirHostPath, options, includeEtcHosts));

		foreach (KeyValuePair<string, string> label in options.ExtraLabels)
		{
			builder = builder.WithLabel(label.Key, label.Value);
		}

		IContainer container = builder.Build();
		try
		{
			await container.StartAsync(cancellationToken).ConfigureAwait(false);
			return container;
		}
		catch (Exception ex) when (ex is not OperationCanceledException)
		{
			// The mount-related failures this type exists to handle (the bind-mount race, the /etc/hosts shape) are raised by the container runtime at start
			// time, after Docker has already created the container — so a failed StartAsync still leaves a real, orphaned container behind unless it is
			// disposed here. Guarded so a failure during this best-effort cleanup can never mask the original failure being propagated.
			try
			{
				await container.DisposeAsync().ConfigureAwait(false);
			}
			catch (Exception disposeEx) when (disposeEx is not OperationCanceledException)
			{
				// Best-effort: the original exception rethrown below is what the caller needs to see and act on.
			}

			throw;
		}
	}

	// Every mount for this container is set here, once, through HostConfig.Binds — never through the typed WithBindMount fluent method on this same
	// container. See this type's class-level remarks (finding 1) for the real, reproduced race that mixing the two mechanisms causes.
	private static void ConfigureHostConfig(CreateContainerParameters parameters, string sharedWorkdirHostPath, ContainerLabHostOptions options, bool includeEtcHosts)
	{
		parameters.HostConfig ??= new HostConfig();
		HostConfig hostConfig = parameters.HostConfig;
		hostConfig.NetworkMode = "host";
		hostConfig.PidMode = "host";

		List<string> binds =
		[
			"/var/run/docker.sock:/var/run/docker.sock",
			"/var/run/netns:/var/run/netns",
			"/var/lib/docker/containers:/var/lib/docker/containers",
			$"{GetWorkdirParent(sharedWorkdirHostPath)}:{GetWorkdirParent(sharedWorkdirHostPath)}",
		];

		if (includeEtcHosts)
		{
			binds.Add("/etc/hosts:/etc/hosts");
		}

		binds.AddRange(options.ExtraBindMounts);

		hostConfig.Binds = binds;
	}

	/// <summary>Gets the directory the helper bind-mounts so the per-lab shared workdir lives inside it: the workdir path's parent.</summary>
	/// <param name="sharedWorkdirHostPath">The per-lab shared workdir host path.</param>
	/// <returns>The parent directory of <paramref name="sharedWorkdirHostPath"/>, without a trailing separator; the path itself when it has no parent below the root.</returns>
	/// <remarks>Internal and unit-tested directly, since it touches no Docker or process state.</remarks>
	internal static string GetWorkdirParent(string sharedWorkdirHostPath)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(sharedWorkdirHostPath);

		string trimmed = sharedWorkdirHostPath.TrimEnd('/');
		int lastSeparator = trimmed.LastIndexOf('/');
		return lastSeparator > 0 ? trimmed[..lastSeparator] : trimmed;
	}

	/// <summary>Gets the first path segment of an absolute path, the directory a bootstrap container binds so it can create the rest.</summary>
	/// <param name="path">An absolute host path.</param>
	/// <returns>The top-level directory, for example <c>/tmp</c> for <c>/tmp/goldbull-containerlab</c>.</returns>
	/// <remarks>Internal and unit-tested directly, since it touches no Docker or process state.</remarks>
	internal static string GetTopLevelDirectory(string path)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(path);

		string trimmed = path.TrimStart('/');
		int firstSeparator = trimmed.IndexOf('/', StringComparison.Ordinal);
		return "/" + (firstSeparator < 0 ? trimmed : trimmed[..firstSeparator]);
	}

	// Rancher Desktop for WSL2 turns a bind-mount whose host source does not exist into a PRIVATE per-container tmpfs instead of creating the directory on
	// the host (measured: two containers bound to the same absent path never see each other's files), and an absent source also makes the OTHER binds of the same
	// container (docker.sock, the workdir) fail intermittently. The shared workdir only works if the node containers containerlab creates (SR Linux's topology.yml,
	// VyOS's config directory, ...) bind sources the helper wrote, so every source must really exist on the host before the helper mounts it. A throwaway
	// container binds the EXISTING top-level ancestors (/tmp, /run, /var) with one bind each, which is reliable, and creates the directories through them.
	// The workdir's parent is mandatory; the netns and containers directories are best-effort (a native daemon creates them itself, and a rootless one cannot).
	// Harmless where the daemon creates missing sources on the host itself.
	private static async Task EnsureHostDirectoriesAsync(string workdirParent, string labName, ContainerLabHostOptions options, CancellationToken cancellationToken)
	{
		List<string> mandatory = GetDirectoriesToCreate([workdirParent]);
		List<string> optional = GetDirectoriesToCreate(OptionalBindSourceDirectories);
		List<string> ancestors = [.. mandatory.Concat(optional).Select(GetTopLevelDirectory).Distinct(StringComparer.Ordinal)];
		if (ancestors.Count == 0)
		{
			return;
		}

		IContainer bootstrap = new ContainerBuilder(options.ImageTag)
			.WithEntrypoint("sleep")
			.WithCommand("infinity")
			.WithLabel(ContainerLabEnvironment.OWNERSHIP_LABEL_KEY, labName)
			.WithCreateParameterModifier(parameters =>
			{
				parameters.HostConfig ??= new HostConfig();
				parameters.HostConfig.Binds = [.. ancestors.Select(a => $"{a}:{a}")];
			})
			.Build();

		try
		{
			await bootstrap.StartAsync(cancellationToken).ConfigureAwait(false);

			if (mandatory.Count > 0)
			{
				ExecResult result = await bootstrap.ExecAsync(["mkdir", "-p", .. mandatory], cancellationToken).ConfigureAwait(false);
				if (result.ExitCode != 0)
				{
					throw ContainerLabException.Create(
						ContainerLabErrorCodes.HELPER_CONTAINER_UNAVAILABLE,
						$"The shared workdir base directory could not be created on the Docker host ('mkdir -p' exited with code {result.ExitCode}): {result.Stderr}");
				}
			}

			if (optional.Count > 0)
			{
				// Best-effort: the exit code is deliberately ignored (see the comment above).
				_ = await bootstrap.ExecAsync(["mkdir", "-p", .. optional], cancellationToken).ConfigureAwait(false);
			}
		}
		finally
		{
			await bootstrap.DisposeAsync().ConfigureAwait(false);
		}
	}

	// A top-level directory (/tmp, /run, ...) exists by definition and is the thing the bootstrap container binds, so only deeper paths need creating.
	private static List<string> GetDirectoriesToCreate(IEnumerable<string> directories) =>
		[.. directories.Where(d => !string.Equals(GetTopLevelDirectory(d), d, StringComparison.Ordinal))];

	private static async Task<bool> IsUsableAsync(IContainer container, CancellationToken cancellationToken)
	{
		try
		{
			ExecResult result = await container.ExecAsync(["sh", "-c", "test -S /var/run/docker.sock"], cancellationToken).ConfigureAwait(false);
			return result.ExitCode == 0;
		}
		catch (Exception ex) when (ex is not OperationCanceledException)
		{
			return false;
		}
	}
}
