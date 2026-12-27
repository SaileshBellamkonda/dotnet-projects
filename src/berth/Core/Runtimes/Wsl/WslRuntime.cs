#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Cleanup;
using GoldBull.Berth.Runtimes.Cli;
using GoldBull.Berth.Runtimes.Docker;

namespace GoldBull.Berth.Runtimes.Wsl;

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
internal sealed class WslRuntime : IContainerRuntime
{
	/// <summary>
	/// The name under which the runtime is registered.
	/// </summary>
	public const string RuntimeName = "wsl";

	private const string Endpoint = "unix:///var/run/docker.sock";

	private readonly ICliRunner _runner;

	private readonly string _distribution;

	/// <summary>
	/// Initializes a new instance of the <see cref="WslRuntime" /> class.
	/// </summary>
	/// <param name="runner">The runner that starts the commands.</param>
	public WslRuntime(ICliRunner runner)
		: this(runner, new WslDistribution(runner, WslDistributionOptions.CreateDefault()))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="WslRuntime" /> class with a distribution of its own.
	/// </summary>
	/// <param name="runner">The runner that starts the commands.</param>
	/// <param name="distribution">The distribution the engine runs in.</param>
	public WslRuntime(ICliRunner runner, WslDistribution distribution)
	{
		ArgumentNullException.ThrowIfNull(runner);
		ArgumentNullException.ThrowIfNull(distribution);

		_runner = runner;

		_distribution = distribution.Name;

		WslDockerRunner docker = new(runner, distribution);

		Containers = new DockerContainerCommands(this, docker);

		// The variables of the host name engines of the host, so only the socket of the distribution is told.
		Images = new DockerImageCommands(this, docker, static name => name == "DOCKER_HOST" ? Endpoint : null);
		Networks = new DockerNetworkCommands(docker);
		Volumes = new DockerVolumeCommands(docker);
		System = new DockerSystemCommands(docker);
	}

	/// <inheritdoc />
	public string Name => RuntimeName;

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
	public Uri? EngineEndpoint { get; } = new(Endpoint);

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
	/// <remarks>Asks WSL for its status only; the first command makes the distribution, which may take minutes.</remarks>
	public Task ProbeAsync(CancellationToken cancellationToken = default)
		=> WslCli.RunAsync(_runner, WslCli.Command("--status"), "query WSL", cancellationToken);

	/// <inheritdoc />
	public CleanupEngine GetCleanupEngine()
	{
		CliCommand docker = WslCli.Exec(_distribution, "docker");
		return new CleanupEngine(docker.FileName, docker.Arguments) { Environment = docker.Environment! };
	}

	/// <inheritdoc />
	public IReadOnlyList<SettingRejection> GetRejectedSettings(Models.CreateContainerParameters parameters)
		=> DockerCreateArguments.GetRejectedSettings(parameters);

	/// <inheritdoc />
	/// <remarks>WSL forwards the loopback address of the host to the distribution.</remarks>
	public string GetPublishedPortHost(Models.ContainerInspectResponse? container) => "127.0.0.1";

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

		throw new RuntimeSettingNotSupportedException(RuntimeName, new SettingRejection($"Path[{hostPath}]", SupportedByAnotherRuntime: true));
	}

	/// <inheritdoc />
	public string ToBindSource(string source) => ToRuntimePath(source);
}
