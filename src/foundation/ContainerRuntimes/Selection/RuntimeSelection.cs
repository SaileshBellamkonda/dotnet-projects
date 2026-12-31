using GoldBull.ContainerRuntimes.Nerdctl;

namespace GoldBull.ContainerRuntimes.Selection;

/// <summary>
/// Chooses the runtimes of a host by asking which of them work: on Linux <c>docker</c>, else <c>nerdctl</c>; on Windows
/// <c>wslc</c>, else <c>wsl</c>, for Linux containers, and <c>windows</c> for Windows containers.
/// </summary>
internal sealed partial class RuntimeSelection
{
	private readonly Func<string, Exception?> _probe;

	private readonly ILogger _logger;

	private readonly Lazy<string> _linuxRuntime;

	private readonly Lazy<bool> _supportsWindowsContainers;

	private readonly string[] _linuxCandidates;

	/// <summary>
	/// Initializes a new instance of the <see cref="RuntimeSelection" /> class.
	/// </summary>
	/// <param name="isWindows">Whether the host is Windows.</param>
	/// <param name="probe">Returns why the runtime of a name cannot be used, or <see langword="null" /> when it works.</param>
	/// <param name="logger">Receives the choice and its reason.</param>
	public RuntimeSelection(bool isWindows, Func<string, Exception?> probe, ILogger logger)
	{
		ArgumentNullException.ThrowIfNull(probe);
		ArgumentNullException.ThrowIfNull(logger);

		_probe = probe;
		_logger = logger;
		_linuxCandidates = GetLinuxCandidates(isWindows);

		// A search that fails stays failed, as the probes behind it do.
		_linuxRuntime = new Lazy<string>(() => FindLinuxRuntime(isWindows), LazyThreadSafetyMode.ExecutionAndPublication);
		_supportsWindowsContainers = new Lazy<bool>(() => isWindows && ProbeWindows());
	}

	/// <summary>
	/// Gets the runtimes for Linux containers that a host can have, the preferred one first.
	/// </summary>
	/// <param name="isWindows">Whether the host is Windows.</param>
	/// <returns>The names.</returns>
	public static string[] GetLinuxCandidates(bool isWindows)
		=> isWindows
			? [WslcRuntime.RUNTIME_NAME, WslRuntime.RUNTIME_NAME]
			: [DockerRuntime.RUNTIME_NAME, NerdctlRuntime.RUNTIME_NAME];

	/// <summary>
	/// Gets the name of the runtime for Linux containers, searching for it the first time.
	/// </summary>
	/// <value>The name.</value>
	/// <exception cref="InvalidOperationException">Thrown when no runtime for Linux containers works.</exception>
	public string LinuxRuntime => _linuxRuntime.Value;

	/// <summary>
	/// Gets a value indicating whether a Windows engine answers, so that the <c>windows</c> runtime runs Windows containers.
	/// </summary>
	/// <value><see langword="false" /> on every host but Windows.</value>
	public bool SupportsWindowsContainers => _supportsWindowsContainers.Value;

	private string FindLinuxRuntime(bool isWindows)
	{
		List<string> failures = [];

		foreach (string candidate in _linuxCandidates)
		{
			Exception? failure = _probe(candidate);

			if (failure is null)
			{
				LogSelected(_logger, candidate, failures.Count == 0 ? "it is the first choice on this host" : string.Join("; ", failures));
				return candidate;
			}

			failures.Add($"{candidate}: {failure.Message}");
		}

		string message = $"No runtime for Linux containers is available on this {(isWindows ? "Windows" : "Linux")} host. Probed: {string.Join("; ", failures)}.";

		if (SupportsWindowsContainers)
		{
			message += $" A Windows engine answers: WithRuntime(\"{WindowsRuntime.RUNTIME_NAME}\") runs Windows containers.";
		}

		throw new InvalidOperationException(message);
	}

	private bool ProbeWindows()
	{
		Exception? failure = _probe(WindowsRuntime.RUNTIME_NAME);

		// Nothing else tells why a host that should run Windows containers does not.
		if (failure is not null)
		{
			LogNoWindowsEngine(_logger, failure.Message);
		}

		return failure is null;
	}

	[LoggerMessage(Level = LogLevel.Debug, Message = "No Windows engine answers: {Reason}")]
	private static partial void LogNoWindowsEngine(ILogger logger, string reason);

	[LoggerMessage(Level = LogLevel.Information, Message = "Linux containers run on the {Runtime} runtime: {Reason}")]
	private static partial void LogSelected(ILogger logger, string runtime, string reason);
}
