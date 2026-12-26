#nullable enable

using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Runtimes.Cli;

namespace GoldBull.Berth.Runtimes.Wsl;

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
/// <c>BERTH_WSL_ROOTFS</c> names a local file that is used instead of the download. It is not checked. A root file
/// system that already contains <c>dockerd</c>, such as an export of a distribution made before, is used as it is, and
/// nothing is downloaded then.
/// </para>
/// </remarks>
internal sealed class WslDistribution
{
	/// <summary>
	/// The variable that names a local root file system.
	/// </summary>
	public const string RootfsVariable = "BERTH_WSL_ROOTFS";

	// Written last, so a distribution that has it is complete.
	private const string Marker = "/etc/berth-ready";

	private const string DaemonLog = "/var/log/dockerd.log";

	private const string SearchPath = "PATH=/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin";

	private readonly ICliRunner _runner;

	private readonly WslDistributionOptions _options;

	private readonly WslArtifactStore _artifacts;

	// The command this process holds open, which keeps the distribution from stopping when it is idle.
	private volatile Task<int>? _keepAlive;

	// Set once Docker has answered, so that not every command asks again.
	private volatile bool _ready;

	/// <summary>
	/// Initializes a new instance of the <see cref="WslDistribution" /> class.
	/// </summary>
	/// <param name="runner">The runner that starts the commands.</param>
	/// <param name="options">The folder, the files and the time limits.</param>
	/// <param name="handler">Sends the download requests; the default handler if <see langword="null" />.</param>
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
			CliResult marker = await _runner.CaptureAsync(WslCli.Exec(Name, "/usr/bin/test", "-f", Marker), cancellationToken)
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

		_ = await WslCli.RunAsync(_runner, WslCli.Exec(Name, "/bin/touch", Marker), "finish the distribution", cancellationToken)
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
		CliResult found = await _runner.CaptureAsync(WslCli.Exec(Name, "/usr/bin/env", SearchPath, "which", program), cancellationToken)
			.ConfigureAwait(false);

		return found.ExitCode == 0;
	}

	private async Task<string> GetRootfsAsync(CancellationToken cancellationToken)
	{
		string? local = _options.GetEnvironmentVariable(RootfsVariable);

		if (string.IsNullOrEmpty(local))
		{
			return await _artifacts.GetAsync(_options.Rootfs, cancellationToken)
				.ConfigureAwait(false);
		}

		return File.Exists(local)
			? Path.GetFullPath(local)
			: throw new InvalidOperationException($"{RootfsVariable} names a file that does not exist: {local}");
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
		Task<int> daemon = Hold("/bin/sh", "-c", $"export {SearchPath}; exec dockerd >>{DaemonLog} 2>&1");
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

		CliResult log = await _runner.CaptureAsync(WslCli.Exec(Name, "/usr/bin/tail", "-n", "20", DaemonLog), cancellationToken)
			.ConfigureAwait(false);

		throw new InvalidOperationException($"Docker did not start in the WSL distribution '{Name}'. The last lines of {DaemonLog}: {log.OutputText.Trim()}");
	}

	// Not cancelled or awaited: ending the command would stop Docker under other processes that use it.
	private Task<int> Hold(params string[] program)
		=> _runner.RunAsync(WslCli.Exec(Name, program), Stream.Null, Stream.Null, CancellationToken.None);

	private async Task<bool> IsAnsweringAsync(CancellationToken cancellationToken)
	{
		// It fails while no server answers, unlike docker info, which prints what the client knows.
		CliResult version = await _runner.CaptureAsync(WslCli.Exec(Name, "/usr/bin/env", SearchPath, "docker", "version"), cancellationToken)
			.ConfigureAwait(false);

		return version.ExitCode == 0;
	}
}
