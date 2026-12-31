namespace GoldBull.ContainerRuntimes.Nerdctl;

/// <summary>
/// Drives containerd through <c>nerdctl</c>, with the commands of the docker runtime.
/// </summary>
/// <remarks>There is no Docker API socket, so nothing that needs one runs here.</remarks>
public sealed class NerdctlRuntime : IContainerRuntime
{
	/// <summary>
	/// The name under which the runtime is registered.
	/// </summary>
	internal const string RUNTIME_NAME = "nerdctl";

	/// <summary>
	/// Initializes a new instance of the <see cref="NerdctlRuntime" /> class that runs the <c>nerdctl</c> command of the host.
	/// </summary>
	public NerdctlRuntime()
		: this(new CliRunner())
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="NerdctlRuntime" /> class.
	/// </summary>
	/// <param name="runner">The runner that starts the commands.</param>
	internal NerdctlRuntime(ICliRunner runner)
	{
		ArgumentNullException.ThrowIfNull(runner);

		NerdctlRunner nerdctl = new(runner);

		Containers = new DockerContainerCommands(this, nerdctl);

		// A pull asks for the current context unless it is told an engine; nerdctl has neither.
		Images = new DockerImageCommands(this, nerdctl, static name => name == "DOCKER_HOST" ? "unix:///run/containerd/containerd.sock" : null);
		Networks = new DockerNetworkCommands(nerdctl);
		Volumes = new DockerVolumeCommands(nerdctl);
		System = new NerdctlSystemCommands(nerdctl);
	}

	/// <inheritdoc />
	public string Name => RUNTIME_NAME;

	/// <inheritdoc />
	public RuntimeCapabilities Capabilities
		=> RuntimeCapabilities.Pause
			| RuntimeCapabilities.Privileged
			| RuntimeCapabilities.ExtraHosts
			| RuntimeCapabilities.CgroupNamespace
			| RuntimeCapabilities.MacAddress
			| RuntimeCapabilities.Platform
			| RuntimeCapabilities.NetworksAtCreationOnly;

	/// <inheritdoc />
	public Uri? EngineEndpoint => null;

	/// <inheritdoc />
	public IRuntimeContainerOperations Containers { get; }

	/// <inheritdoc />
	public IRuntimeImageOperations Images { get; }

	/// <inheritdoc />
	public IRuntimeNetworkOperations Networks { get; }

	/// <inheritdoc />
	public IRuntimeVolumeOperations Volumes { get; }

	/// <inheritdoc />
	public IRuntimeSystemOperations System { get; }

	/// <inheritdoc />
	CleanupEngine? IContainerRuntime.GetCleanupEngine() => new("nerdctl", []);

	/// <inheritdoc />
	public IReadOnlyList<SettingRejection> GetRejectedSettings(Models.CreateContainerParameters parameters)
	{
		ArgumentNullException.ThrowIfNull(parameters);

		ICollection<Models.EndpointSettings> endpoints = parameters.NetworkingConfig?.EndpointsConfig?.Values ?? [];
		List<SettingRejection> rejected = [.. DockerCreateArguments.GetRejectedSettings(parameters)];

		if (endpoints.Any(static endpoint => endpoint.Aliases is { Count: > 0 }))
		{
			rejected.Add(new SettingRejection("NetworkingConfig.EndpointsConfig.Aliases", SupportedByAnotherRuntime: true));
		}

		if (endpoints.Count > 1 && endpoints.Any(static endpoint => !string.IsNullOrEmpty(endpoint.IPAddress) || !string.IsNullOrEmpty(endpoint.MacAddress)))
		{
			rejected.Add(new SettingRejection("NetworkingConfig.EndpointsConfig", SupportedByAnotherRuntime: true));
		}

		return rejected;
	}

	/// <inheritdoc />
	public string GetPublishedPortHost(Models.ContainerInspectResponse? container) => "127.0.0.1";

	/// <inheritdoc />
	public string ToRuntimePath(string hostPath) => hostPath;

	/// <inheritdoc />
	public string ToBindSource(string source) => source;
}
