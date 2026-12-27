#nullable enable

using System;
using System.Collections.Generic;

using GoldBull.Berth.Cleanup;
using GoldBull.Berth.Runtimes.Cli;
using GoldBull.Berth.Runtimes.Docker;

namespace GoldBull.Berth.Runtimes.Windows;

/// <summary>
/// Runs Windows containers with <c>docker.exe</c> and a Windows engine, with the commands of the docker runtime.
/// </summary>
/// <remarks>Paths of the host, named pipes included, reach the engine as they are.</remarks>
internal sealed class WindowsRuntime : IContainerRuntime
{
	/// <summary>
	/// The name under which the runtime is registered.
	/// </summary>
	public const string RuntimeName = "windows";

	private readonly WindowsEngine _engine;

	private readonly Lazy<string> _hostImageTag;

	/// <summary>
	/// Initializes a new instance of the <see cref="WindowsRuntime" /> class.
	/// </summary>
	/// <param name="runner">The runner that starts the commands.</param>
	/// <param name="getEnvironmentVariable">Reads the environment; that of the process if <see langword="null" />.</param>
	/// <param name="hostVersion">The version of the host; that of the machine if <see langword="null" />.</param>
	/// <param name="probeTimeout">The longest time one engine may take to answer; ten seconds if <see langword="null" />.</param>
	public WindowsRuntime(ICliRunner runner, Func<string, string?>? getEnvironmentVariable = null, Version? hostVersion = null, TimeSpan? probeTimeout = null)
	{
		ArgumentNullException.ThrowIfNull(runner);

		Func<string, string?> read = getEnvironmentVariable ?? Environment.GetEnvironmentVariable;

		_engine = new WindowsEngine(runner, read, probeTimeout ?? TimeSpan.FromSeconds(10));
		_hostImageTag = new Lazy<string>(() => WindowsHostImage.TagFor(hostVersion ?? Environment.OSVersion.Version));
		Containers = new DockerContainerCommands(this, _engine);
		Images = new DockerImageCommands(this, _engine, name => name == "DOCKER_HOST" ? _engine.GetHostVariable() : read(name));
		Networks = new DockerNetworkCommands(_engine);
		Volumes = new DockerVolumeCommands(_engine);
		System = new DockerSystemCommands(_engine);
	}

	/// <summary>
	/// Gets the tag of the Windows base images that fits the host.
	/// </summary>
	/// <value><c>ltsc2025</c> or <c>ltsc2022</c>.</value>
	/// <exception cref="NotSupportedException">Thrown when the host is older than Windows Server 2022.</exception>
	public string HostImageTag => _hostImageTag.Value;

	/// <inheritdoc />
	public string Name => RuntimeName;

	/// <inheritdoc />
	public RuntimeCapabilities Capabilities
		=> RuntimeCapabilities.ExtraHosts
			| RuntimeCapabilities.MacAddress
			| RuntimeCapabilities.Platform;

	/// <inheritdoc />
	public Uri? EngineEndpoint => _engine.GetEndpoint();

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
	public CleanupEngine GetCleanupEngine()
		=> new(WindowsEngine.Executable, [])
		{
			Environment = _engine.GetHostVariable() is { Length: > 0 } host
				? new Dictionary<string, string>(StringComparer.Ordinal) { ["DOCKER_HOST"] = host }
				: new Dictionary<string, string>(),
		};

	/// <inheritdoc />
	public IReadOnlyList<SettingRejection> GetRejectedSettings(Models.CreateContainerParameters parameters)
		=> DockerCreateArguments.GetRejectedSettings(parameters);

	/// <inheritdoc />
	public string GetPublishedPortHost(Models.ContainerInspectResponse? container)
		=> EngineEndpoint is { Scheme: "tcp" or "http" or "https" or "ssh", Host.Length: > 0 } remote ? remote.Host : "127.0.0.1";

	/// <inheritdoc />
	public string ToRuntimePath(string hostPath) => hostPath;

	/// <inheritdoc />
	public string ToBindSource(string source) => source;
}
