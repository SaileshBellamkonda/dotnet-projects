namespace GoldBull.ContainerRuntimes.Wsl;

/// <summary>
/// Drives Docker in a WSL2 distribution that the library makes, with the commands of the docker runtime.
/// </summary>
/// <remarks>
/// <para>
/// The client runs inside the distribution and talks to the daemon over its Unix socket; no TCP socket of the engine is
/// opened. The distribution is made and started by the first command.
/// </para>
/// <para>
/// Files of the host, such as env files, build secrets and bind mounts, are reached under <c>/mnt</c>, so they have to be
/// on a drive. A path that starts with a slash is one of the distribution.
/// </para>
/// </remarks>
public sealed class WslRuntime : IContainerRuntime
{
	/// <summary>
	/// The name under which the runtime is registered.
	/// </summary>
	internal const string RUNTIME_NAME = "wsl";

	private const string ENDPOINT = "unix:///var/run/docker.sock";

	private readonly ICliRunner _runner;

	private readonly WslDistribution _distribution;

	/// <summary>
	/// Initializes a new instance of the <see cref="WslRuntime" /> class that runs the <c>wsl.exe</c> command of the host.
	/// </summary>
	[SupportedOSPlatform("windows")]
	public WslRuntime()
		: this(new CliRunner())
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="WslRuntime" /> class.
	/// </summary>
	/// <param name="runner">The runner that starts the commands.</param>
	[SupportedOSPlatform("windows")]
	internal WslRuntime(ICliRunner runner)
		: this(runner, new WslDistribution(runner, WslDistributionOptions.CreateDefault()))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="WslRuntime" /> class with a distribution of its own.
	/// </summary>
	/// <param name="runner">The runner that starts the commands.</param>
	/// <param name="distribution">The distribution the engine runs in.</param>
	[SupportedOSPlatform("windows")]
	internal WslRuntime(ICliRunner runner, WslDistribution distribution)
	{
		ArgumentNullException.ThrowIfNull(runner);
		ArgumentNullException.ThrowIfNull(distribution);

		_runner = runner;

		_distribution = distribution;

		WslDockerRunner docker = new(runner, distribution);

		Containers = new DockerContainerCommands(this, docker);

		// The variables of the host name engines of the host, so only the socket of the distribution is told.
		Images = new DockerImageCommands(this, docker, static name => name == "DOCKER_HOST" ? ENDPOINT : null);
		Networks = new DockerNetworkCommands(docker);
		Volumes = new DockerVolumeCommands(docker);
		System = new DockerSystemCommands(docker);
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
			| RuntimeCapabilities.EngineSocket;

	/// <inheritdoc />
	public Uri? EngineEndpoint { get; } = new(ENDPOINT);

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

	/// <summary>
	/// Gets the name of the WSL distribution the engine runs in.
	/// </summary>
	/// <value>The name <c>wsl.exe</c> knows the distribution by.</value>
	public string DistributionName => _distribution.Name;

	/// <summary>
	/// Makes the distribution, if there is none, and starts its engine, which every command does by itself otherwise.
	/// </summary>
	/// <remarks>Making the distribution downloads files and may take minutes.</remarks>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task" /> that represents the asynchronous operation.</returns>
	public Task StartAsync(CancellationToken cancellationToken = default) => _distribution.EnsureStartedAsync(cancellationToken);

	/// <summary>
	/// Loads the images of a tar file into the engine.
	/// </summary>
	/// <param name="filePath">The file to read, as a path of the host.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task" /> that represents the asynchronous operation.</returns>
	public Task LoadImageAsync(string filePath, CancellationToken cancellationToken = default)
		=> ((IImageLoader)Images).LoadAsync(filePath, cancellationToken);

	/// <inheritdoc />
	/// <remarks>Asks WSL for its status only; the first command makes the distribution, which may take minutes.</remarks>
	public Task ProbeAsync(CancellationToken cancellationToken = default)
		=> WslCli.RunAsync(_runner, WslCli.Command("--status"), "query WSL", cancellationToken);

	/// <inheritdoc />
	CleanupEngine? IContainerRuntime.GetCleanupEngine()
	{
		CliCommand docker = WslCli.Exec(_distribution.Name, "docker");
		return new CleanupEngine(docker.FileName, docker.Arguments) { Environment = docker.Environment! };
	}

	/// <inheritdoc />
	public IReadOnlyList<SettingRejection> GetRejectedSettings(Models.CreateContainerParameters parameters)
		=> DockerCreateArguments.GetRejectedSettings(parameters);

	/// <inheritdoc />
	/// <remarks>
	/// <para>WSL forwards the loopback address of the host to the distribution.</para>
	/// <para>
	/// With NAT networking that relay can stall large transfers that go both ways at once. Where the variable
	/// <c>GB_BERTH_WSL_DIRECT_ADDRESS</c> is <c>true</c>, this is instead the address of the machine of WSL, once the
	/// runtime has run a command.
	/// </para>
	/// </remarks>
	public string GetPublishedPortHost(Models.ContainerInspectResponse? container) => _distribution.PublishedPortHost;

	/// <inheritdoc />
	public string ToRuntimePath(string hostPath)
	{
		ArgumentException.ThrowIfNullOrEmpty(hostPath);

		if (hostPath[0] == '/')
		{
			return hostPath;
		}

		if (hostPath.Length >= 3 && char.IsAsciiLetter(hostPath[0]) && hostPath[1] == ':' && hostPath[2] is '\\' or '/')
		{
			return $"/mnt/{char.ToLowerInvariant(hostPath[0])}/{hostPath[3..].Replace('\\', '/')}";
		}

		throw new RuntimeSettingNotSupportedException(RUNTIME_NAME, new SettingRejection($"Path[{hostPath}]", SupportedByAnotherRuntime: true));
	}

	/// <inheritdoc />
	public string ToBindSource(string source) => ToRuntimePath(source);
}
