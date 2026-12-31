using GoldBull.ContainerRuntimes.Nerdctl;

namespace GoldBull.ContainerRuntimes.Selection;

/// <summary>
/// Knows the runtimes by name, and which one the environment asks for.
/// </summary>
internal sealed class RuntimeRegistry
{
	/// <summary>
	/// The environment variable that names the runtime for every Linux container.
	/// </summary>
	public const string OVERRIDE_VARIABLE = "GB_BERTH_RUNTIME";

	private readonly Dictionary<string, Func<ICliRunner, IContainerRuntime>> _factories = new(StringComparer.OrdinalIgnoreCase);

	/// <summary>
	/// Initializes a new instance of the <see cref="RuntimeRegistry" /> class.
	/// </summary>
	/// <param name="registrations">The name and the factory of each runtime.</param>
	/// <exception cref="ArgumentException">Two runtimes have the same name.</exception>
	public RuntimeRegistry(params (string Name, Func<ICliRunner, IContainerRuntime> Factory)[] registrations)
	{
		foreach ((string name, Func<ICliRunner, IContainerRuntime> factory) in registrations)
		{
			_factories.Add(name, factory);
		}
	}

	/// <summary>
	/// Gets the registry of the runtimes the library ships.
	/// </summary>
	/// <value>The registry. Each runtime adds its registration here.</value>
	public static RuntimeRegistry Default { get; } = new(
		(DockerRuntime.RUNTIME_NAME, static runner => new DockerRuntime(runner)),
		(WslcRuntime.RUNTIME_NAME, static runner => OperatingSystem.IsWindows() ? new WslcRuntime(runner) : throw NeedsWindows(WslcRuntime.RUNTIME_NAME)),
		(WslRuntime.RUNTIME_NAME, static runner => OperatingSystem.IsWindows() ? new WslRuntime(runner) : throw NeedsWindows(WslRuntime.RUNTIME_NAME)),
		(WindowsRuntime.RUNTIME_NAME, static runner => OperatingSystem.IsWindows() ? new WindowsRuntime(runner) : throw NeedsWindows(WindowsRuntime.RUNTIME_NAME)),
		(NerdctlRuntime.RUNTIME_NAME, static runner => new NerdctlRuntime(runner)));

	/// <summary>
	/// Returns a registry that creates one runtime differently.
	/// </summary>
	/// <param name="name">The name of a registered runtime.</param>
	/// <param name="factory">Creates the runtime.</param>
	/// <returns>The new registry; this one does not change.</returns>
	public RuntimeRegistry With(string name, Func<ICliRunner, IContainerRuntime> factory)
	{
		RuntimeRegistry registry = new([.. _factories.Select(static entry => (entry.Key, entry.Value))]);
		registry._factories[name] = factory;
		return registry;
	}

	/// <summary>
	/// Returns a value indicating whether a runtime is registered.
	/// </summary>
	/// <param name="name">The name of the runtime, compared without case.</param>
	/// <returns><see langword="true"/> when the registry can create the runtime.</returns>
	public bool Contains(string name) => _factories.ContainsKey(name);

	/// <summary>
	/// Creates a runtime.
	/// </summary>
	/// <param name="name">The name of the runtime, compared without case.</param>
	/// <param name="runner">The runner the runtime starts commands with.</param>
	/// <returns>The new runtime.</returns>
	/// <exception cref="ArgumentException">Thrown when no runtime has the name.</exception>
	/// <exception cref="PlatformNotSupportedException">Thrown when <c>wslc</c>, <c>wsl</c> or <c>windows</c> is asked for on another host.</exception>
	public IContainerRuntime Create(string name, ICliRunner runner)
	{
		ArgumentException.ThrowIfNullOrEmpty(name);
		ArgumentNullException.ThrowIfNull(runner);

		return _factories.TryGetValue(name, out Func<ICliRunner, IContainerRuntime>? factory)
			? factory(runner)
			: throw new ArgumentException($"Unknown runtime '{name}'. Registered runtimes: {KnownNames()}.", nameof(name));
	}

	/// <summary>
	/// Returns the name of the runtime to use: the configured one, else the one the override variable names, else the default.
	/// </summary>
	/// <param name="name">The configured name, or <see langword="null"/>.</param>
	/// <param name="defaultName">The name used when nothing else names a runtime.</param>
	/// <param name="getEnvironmentVariable">Reads an environment variable.</param>
	/// <returns>The name of the runtime.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the override variable names no registered runtime.</exception>
	public string ResolveName(string? name, string defaultName, Func<string, string?> getEnvironmentVariable)
	{
		ArgumentNullException.ThrowIfNull(getEnvironmentVariable);

		if (!string.IsNullOrEmpty(name))
		{
			return name;
		}

		string? variable = getEnvironmentVariable(OVERRIDE_VARIABLE)?.Trim();

		if (string.IsNullOrEmpty(variable))
		{
			return defaultName;
		}

		return Contains(variable)
			? variable
			: throw new InvalidOperationException($"{OVERRIDE_VARIABLE} names the unknown runtime '{variable}'. Registered runtimes: {KnownNames()}.");
	}

	private static PlatformNotSupportedException NeedsWindows(string name) => new($"The '{name}' runtime runs on a Windows host only.");

	private string KnownNames() => _factories.Count == 0 ? "none" : string.Join(", ", _factories.Keys.Order(StringComparer.Ordinal));
}
