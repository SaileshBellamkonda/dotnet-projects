namespace GoldBull.Berth.Runtimes.Selection;

/// <summary>
/// Provides the runtimes of the process: one instance per name.
/// </summary>
internal static class RuntimeProvider
{
	private static readonly TimeSpan _probeTimeout = TimeSpan.FromSeconds(60);

	private static readonly ConcurrentDictionary<string, Lazy<IContainerRuntime>> _runtimes = new(StringComparer.OrdinalIgnoreCase);

	private static readonly ConcurrentDictionary<string, Lazy<Exception?>> _failures = new(StringComparer.OrdinalIgnoreCase);

	/// <summary>
	/// Gets the runtimes by name, as Berth creates them: the docker one with the settings of Berth.
	/// </summary>
	/// <value>The registry.</value>
	public static RuntimeRegistry Registry { get; } = RuntimeRegistry.Default.With(DockerRuntime.RUNTIME_NAME, static runner => DockerEngineEnvironment.CreateRuntime(runner));

	private static readonly RuntimeSelection _selection = new(OperatingSystem.IsWindows(), static name => GetUnavailableReason(name), ConsoleLogger.Instance);

	/// <summary>
	/// Gets the name of the runtime a resource uses.
	/// </summary>
	/// <param name="name">The name the resource was given, or <see langword="null" />.</param>
	/// <returns>The given name, else that of <c>GB_BERTH_RUNTIME</c>, else the runtime found by probing.</returns>
	/// <exception cref="InvalidOperationException">Thrown when <c>GB_BERTH_RUNTIME</c> names no runtime, or none works.</exception>
	public static string ResolveName(string? name)
	{
		string named = Registry.ResolveName(name, string.Empty, Environment.GetEnvironmentVariable);
		return named.Length > 0 ? named : _selection.LinuxRuntime;
	}

	/// <summary>
	/// Gets a value indicating whether the host can run Windows containers.
	/// </summary>
	/// <value><see langword="true" /> on a Windows host whose Windows engine answers.</value>
	public static bool SupportsWindowsContainers => _selection.SupportsWindowsContainers;

	/// <summary>
	/// Words the runtime of a resource for a message, without searching for one.
	/// </summary>
	/// <param name="name">The name the resource was given, or <see langword="null" />.</param>
	/// <returns>The name, or that the runtime is chosen by probing.</returns>
	public static string Describe(string? name)
	{
		if (!string.IsNullOrEmpty(name))
		{
			return name;
		}

		string? variable = Environment.GetEnvironmentVariable(RuntimeRegistry.OVERRIDE_VARIABLE)?.Trim();
		return string.IsNullOrEmpty(variable) ? "chosen by probing" : variable;
	}

	/// <summary>
	/// Returns a runtime.
	/// </summary>
	/// <param name="name">The configured name, or <see langword="null"/> for the default runtime.</param>
	/// <returns>The shared instance of the runtime.</returns>
	/// <exception cref="ArgumentException">Thrown when no runtime has the name.</exception>
	public static IContainerRuntime Get(string? name)
		=> _runtimes.GetOrAdd(ResolveName(name), static key => new Lazy<IContainerRuntime>(() => Registry.Create(key, new CliRunner()))).Value;

	/// <summary>
	/// Returns why the engine of a runtime cannot be reached. The engine is asked once per process.
	/// </summary>
	/// <param name="name">The configured name, or <see langword="null"/> for the default runtime.</param>
	/// <returns>The failure, or <see langword="null"/> when the engine answered.</returns>
	public static Exception? GetUnavailableReason(string? name)
	{
		string resolved;

		try
		{
			resolved = ResolveName(name);
		}
		catch (InvalidOperationException exception)
		{
			return exception;
		}

		return _failures.GetOrAdd(resolved, static key => new Lazy<Exception?>(() => CreateAndProbe(key))).Value;
	}

	// A runtime that the host cannot have is unavailable for that reason, as one whose engine does not answer is.
	private static Exception? CreateAndProbe(string name)
	{
		try
		{
			return RuntimeProbe.Probe(Get(name), _probeTimeout);
		}
		catch (PlatformNotSupportedException exception)
		{
			return exception;
		}
	}
}
