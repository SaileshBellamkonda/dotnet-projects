namespace GoldBull.ContainerRuntimes.Wsl;

/// <summary>
/// The WSL2 distribution with Docker that the <c>wsl</c> runtime uses. It is made once per version of its files and shared
/// by all processes of the user.
/// </summary>
/// <remarks>
/// <para>
/// The distribution is a pinned Alpine root file system. Docker and its build plugin come from the package repository of Alpine, where <c>apk</c>
/// checks the signatures of the packages; its version is the one the release of Alpine currently serves.
/// </para>
/// <para>
/// <c>GB_BERTH_WSL_ROOTFS</c> names a local file that is used instead of the download. It is not checked. A root file
/// system that already contains <c>dockerd</c>, such as an export of a distribution made before, is used as it is, and
/// nothing is downloaded then.
/// </para>
/// <para>
/// With the mirrored networking of WSL, the connections of Windows arrive on the interface <c>loopback0</c>, and the rules of Docker then leave published
/// ports unanswered. Two rules of <c>iptables</c>, labelled <c>berth</c>, keep those connections out of the rules of Docker. They are added once Docker
/// answers, only in that networking mode. All WSL2 distributions share the network, and the rules stay until WSL stops.
/// </para>
/// </remarks>
internal sealed class WslDistribution
{
	/// <summary>
	/// The variable that names a local root file system.
	/// </summary>
	public const string ROOTFS_VARIABLE = "GB_BERTH_WSL_ROOTFS";

	/// <summary>
	/// The variable that, set to <c>true</c>, names published ports by the address of the machine of WSL.
	/// </summary>
	public const string DIRECT_ADDRESS_VARIABLE = "GB_BERTH_WSL_DIRECT_ADDRESS";

	// How Windows reaches a published port unless the address of the machine is asked for.
	private const string LOOPBACK = "127.0.0.1";

	// Written last, so a distribution that has it is complete.
	private const string MARKER = "/etc/berth-ready";

	private const string DAEMON_LOG = "/var/log/dockerd.log";

	private const string SEARCH_PATH = "PATH=/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin";

	private readonly ICliRunner _runner;

	private readonly WslDistributionOptions _options;

	private readonly WslArtifactStore _artifacts;

	// The traffic of Windows to the ports of this machine, with mirrored networking.
	private const string MIRRORED_RULE = "PREROUTING -i loopback0 -d 127.0.0.0/8 -m comment --comment berth";

	// The command this process holds open, which keeps the distribution from stopping when it is idle.
	private volatile Task<int>? _keepAlive;

	// Set once Docker has answered, so that not every command asks again.
	private volatile bool _ready;

	// Read again at every start, since the machine of WSL gets another address when it starts again.
	private volatile string _publishedPortHost = LOOPBACK;

	/// <summary>
	/// Initializes a new instance of the <see cref="WslDistribution" /> class.
	/// </summary>
	/// <param name="runner">The runner that starts the commands.</param>
	/// <param name="options">The folder, the files and the time limits.</param>
	/// <param name="handler">Sends the download requests; the default handler if <see langword="null" />.</param>
	[SupportedOSPlatform("windows")]
	public WslDistribution(ICliRunner runner, WslDistributionOptions options, HttpMessageHandler? handler = null)
	{
		ArgumentNullException.ThrowIfNull(runner);
		ArgumentNullException.ThrowIfNull(options);

		_runner = runner;
		_options = options;
		_artifacts = new WslArtifactStore(Path.Combine(options.Folder, "downloads"), handler);
	}

	/// <summary>
	/// Gets the name of the distribution, which carries the version of its root file system.
	/// </summary>
	/// <value>The name.</value>
	public string Name => _options.Name;

	/// <summary>
	/// Gets the host under which Windows reaches the published ports of the engine.
	/// </summary>
	/// <value>
	/// The loopback address; the address of the machine of WSL once <see cref="EnsureStartedAsync" /> has read it, where
	/// <see cref="DIRECT_ADDRESS_VARIABLE" /> asks for it.
	/// </value>
	public string PublishedPortHost => _publishedPortHost;

	/// <summary>
	/// Makes the next <see cref="EnsureStartedAsync" /> look again whether Docker answers.
	/// </summary>
	public void Invalidate() => _ready = false;

	/// <summary>
	/// Makes the distribution if it does not exist yet and starts Docker in it if it does not answer.
	/// </summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task" /> that completes when Docker answers.</returns>
	/// <exception cref="InvalidOperationException">Thrown when a step fails or a download has the wrong SHA-256.</exception>
	/// <exception cref="TimeoutException">Thrown when the whole takes longer than the time limit.</exception>
	public async Task EnsureStartedAsync(CancellationToken cancellationToken = default)
	{
		if (_ready && _keepAlive is { IsCompleted: false })
		{
			return;
		}

		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		limit.CancelAfter(_options.Timeout);

		try
		{
			// One process at a time makes or starts the distribution; the others then find it ready.
			using IDisposable held = await WslFileLock.AcquireAsync(Path.Combine(_options.Folder, Name + ".lock"), limit.Token)
				.ConfigureAwait(false);

			// Another command of this process may have looked while this one waited for the lock.
			if (_ready && _keepAlive is { IsCompleted: false })
			{
				return;
			}

			await ProvisionAsync(limit.Token)
				.ConfigureAwait(false);

			await StartDaemonAsync(limit.Token)
				.ConfigureAwait(false);

			// After Docker, which adds its own rules while it starts.
			await ReachPublishedPortsAsync(limit.Token)
				.ConfigureAwait(false);

			_ready = true;
		}
		catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested && limit.IsCancellationRequested)
		{
			throw new TimeoutException($"The WSL distribution '{Name}' was not ready within {_options.Timeout.TotalSeconds:0.###} seconds.", exception);
		}
	}

	private async Task ProvisionAsync(CancellationToken cancellationToken)
	{
		if (await IsRegisteredAsync(cancellationToken).ConfigureAwait(false))
		{
			CliResult marker = await _runner.CaptureAsync(WslCli.Exec(Name, "/usr/bin/test", "-f", MARKER), cancellationToken)
				.ConfigureAwait(false);

			if (marker.ExitCode == 0)
			{
				return;
			}

			// Only the answer "no such file" removes it; a distribution that does not start may be a passing fault.
			if (marker.ExitCode != 1)
			{
				throw new InvalidOperationException($"The WSL distribution '{Name}' does not run commands (code {marker.ExitCode}). {marker.OutputText.Trim()} {marker.ErrorText.Trim()}");
			}

			_ = await WslCli.RunAsync(_runner, WslCli.Command("--unregister", Name), "remove the unfinished distribution", cancellationToken)
				.ConfigureAwait(false);
		}

		string rootfs = await GetRootfsAsync(cancellationToken)
			.ConfigureAwait(false);

		string folder = Path.Combine(_options.Folder, Name);
		_ = Directory.CreateDirectory(folder);

		_ = await WslCli.RunAsync(_runner, WslCli.Command("--import", Name, folder, rootfs, "--version", "2"), "import the distribution", cancellationToken)
			.ConfigureAwait(false);

		if (!await HasAsync("dockerd", cancellationToken).ConfigureAwait(false))
		{
			_ = await WslCli.RunAsync(_runner, WslCli.Exec(Name, "/sbin/apk", "add", "--no-cache", "docker", "docker-cli-buildx"), "install Docker", cancellationToken)
				.ConfigureAwait(false);
		}

		_ = await WslCli.RunAsync(_runner, WslCli.Exec(Name, "/bin/touch", MARKER), "finish the distribution", cancellationToken)
			.ConfigureAwait(false);
	}

	private async Task<bool> IsRegisteredAsync(CancellationToken cancellationToken)
	{
		// With no distribution at all the command fails; importing then reports what is wrong, if anything is.
		CliResult list = await _runner.CaptureAsync(WslCli.Command("--list", "--quiet"), cancellationToken)
			.ConfigureAwait(false);

		return list.ExitCode == 0
			&& list.OutputText.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Contains(Name, StringComparer.OrdinalIgnoreCase);
	}

	private async Task<bool> HasAsync(string program, CancellationToken cancellationToken)
	{
		CliResult found = await _runner.CaptureAsync(WslCli.Exec(Name, "/usr/bin/env", SEARCH_PATH, "which", program), cancellationToken)
			.ConfigureAwait(false);

		return found.ExitCode == 0;
	}

	private async Task<string> GetRootfsAsync(CancellationToken cancellationToken)
	{
		string? local = _options.GetEnvironmentVariable(ROOTFS_VARIABLE);

		if (string.IsNullOrEmpty(local))
		{
			return await _artifacts.GetAsync(_options.Rootfs, cancellationToken)
				.ConfigureAwait(false);
		}

		return File.Exists(local)
			? Path.GetFullPath(local)
			: throw new InvalidOperationException($"{ROOTFS_VARIABLE} names a file that does not exist: {local}");
	}

	private async Task StartDaemonAsync(CancellationToken cancellationToken)
	{
		if (await IsAnsweringAsync(cancellationToken).ConfigureAwait(false))
		{
			// Another process started Docker; this one holds a command of its own, since that process may end first.
			if (_keepAlive is null or { IsCompleted: true })
			{
				_keepAlive = Hold("/bin/sleep", "infinity");
			}

			return;
		}

		// The daemon writes into a file, so that nothing depends on the pipes of this process.
		Task<int> daemon = Hold("/bin/sh", "-c", $"export {SEARCH_PATH}; exec dockerd >>{DAEMON_LOG} 2>&1");
		_keepAlive = daemon;

		long started = Stopwatch.GetTimestamp();

		while (true)
		{
			// Asked before the check, so that a daemon that ended at once is still given one.
			bool ended = daemon.IsCompleted;

			if (await IsAnsweringAsync(cancellationToken).ConfigureAwait(false))
			{
				return;
			}

			if (ended || Stopwatch.GetElapsedTime(started) > _options.StartTimeout)
			{
				break;
			}

			await Task.Delay(_options.PollInterval, cancellationToken)
				.ConfigureAwait(false);
		}

		CliResult log = await _runner.CaptureAsync(WslCli.Exec(Name, "/usr/bin/tail", "-n", "20", DAEMON_LOG), cancellationToken)
			.ConfigureAwait(false);

		throw new InvalidOperationException($"Docker did not start in the WSL distribution '{Name}'. The last lines of {DAEMON_LOG}: {log.OutputText.Trim()}");
	}

	private async Task ReachPublishedPortsAsync(CancellationToken cancellationToken)
	{
		// A WSL too old for wslinfo has no mirrored networking either.
		CliResult mode = await _runner.CaptureAsync(WslCli.Exec(Name, "/usr/bin/env", SEARCH_PATH, "wslinfo", "--networking-mode"), cancellationToken)
			.ConfigureAwait(false);

		if (mode.ExitCode != 0 || !string.Equals(mode.OutputText.Trim(), "mirrored", StringComparison.OrdinalIgnoreCase))
		{
			// With mirrored networking the machine has the addresses of Windows, so there is no other one to use.
			if (string.Equals(_options.GetEnvironmentVariable(DIRECT_ADDRESS_VARIABLE), "true", StringComparison.OrdinalIgnoreCase))
			{
				_publishedPortHost = await ReadAddressAsync(cancellationToken)
					.ConfigureAwait(false);
			}

			return;
		}

		// The check first, so that the rules are there once however often this runs.
		string script = $"export {SEARCH_PATH}; set -e; "
			+ $"iptables -w -t raw -C {MIRRORED_RULE} -j ACCEPT 2>/dev/null || iptables -w -t raw -I {MIRRORED_RULE} -j ACCEPT; "
			+ $"iptables -w -t nat -C {MIRRORED_RULE} -j RETURN 2>/dev/null || iptables -w -t nat -I {MIRRORED_RULE} -j RETURN";

		_ = await WslCli.RunAsync(_runner, WslCli.Exec(Name, "/bin/sh", "-c", script), "open the published ports with mirrored networking", cancellationToken)
			.ConfigureAwait(false);
	}

	// The source address of the route to the outside, as in "1.1.1.1 via 172.20.0.1 dev eth0 src 172.20.1.2".
	private async Task<string> ReadAddressAsync(CancellationToken cancellationToken)
	{
		CliResult result = await WslCli.RunAsync(_runner, WslCli.Exec(Name, "/usr/bin/env", SEARCH_PATH, "ip", "-4", "route", "get", "1.1.1.1"), "read the address of WSL", cancellationToken)
			.ConfigureAwait(false);

		string route = result.OutputText.Trim();
		string[] words = route.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		int source = Array.IndexOf(words, "src");

		return source >= 0 && source + 1 < words.Length
			? words[source + 1]
			: throw new InvalidOperationException($"{DIRECT_ADDRESS_VARIABLE} asks for the address of WSL, and the distribution '{Name}' names none: {route}");
	}

	// Not cancelled or awaited: ending the command would stop Docker under other processes that use it.
	private Task<int> Hold(params string[] program)
		=> _runner.RunAsync(WslCli.Exec(Name, program), Stream.Null, Stream.Null, CancellationToken.None);

	private async Task<bool> IsAnsweringAsync(CancellationToken cancellationToken)
	{
		// It fails while no server answers, unlike docker info, which prints what the client knows.
		CliResult version = await _runner.CaptureAsync(WslCli.Exec(Name, "/usr/bin/env", SEARCH_PATH, "docker", "version"), cancellationToken)
			.ConfigureAwait(false);

		return version.ExitCode == 0;
	}
}
