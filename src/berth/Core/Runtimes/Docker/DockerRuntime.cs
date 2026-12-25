#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GoldBull.Berth.Runtimes.Cli;

namespace GoldBull.Berth.Runtimes.Docker;

/// <summary>
/// Drives a Linux Docker engine through the <c>docker</c> command.
/// </summary>
/// <remarks>The command reads <c>DOCKER_HOST</c> and the current context itself.</remarks>
internal sealed class DockerRuntime : IContainerRuntime
{
	/// <summary>
	/// The name under which the runtime is registered.
	/// </summary>
	public const string RuntimeName = "docker";

	private readonly Func<string, string?> _getEnvironmentVariable;

	private readonly Func<bool> _isInsideContainer;

	/// <summary>
	/// Initializes a new instance of the <see cref="DockerRuntime" /> class.
	/// </summary>
	/// <param name="runner">The runner that starts the commands.</param>
	/// <param name="getEnvironmentVariable">Reads an environment variable; the process environment by default.</param>
	/// <param name="isInsideContainer">Tells whether the test process runs in a container; detected by default.</param>
	public DockerRuntime(ICliRunner runner, Func<string, string?>? getEnvironmentVariable = null, Func<bool>? isInsideContainer = null)
	{
		ArgumentNullException.ThrowIfNull(runner);

		_getEnvironmentVariable = getEnvironmentVariable ?? Environment.GetEnvironmentVariable;
		_isInsideContainer = isInsideContainer ?? (static () => File.Exists("/.dockerenv"));
		Containers = new DockerContainerCommands(this, runner);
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
	public IRuntimeContainerOperations Containers { get; }

	/// <inheritdoc />
	public IRuntimeImageOperations Images => throw new NotImplementedException("The docker runtime has no image operations yet.");

	/// <inheritdoc />
	public IRuntimeNetworkOperations Networks => throw new NotImplementedException("The docker runtime has no network operations yet.");

	/// <inheritdoc />
	public IRuntimeVolumeOperations Volumes => throw new NotImplementedException("The docker runtime has no volume operations yet.");

	/// <inheritdoc />
	public IRuntimeSystemOperations System => throw new NotImplementedException("The docker runtime has no engine operations yet.");

	/// <inheritdoc />
	public IReadOnlyList<SettingRejection> GetRejectedSettings(Models.CreateContainerParameters parameters)
		=> DockerCreateArguments.GetRejectedSettings(parameters);

	/// <inheritdoc />
	public string GetPublishedPortHost(Models.ContainerInspectResponse? container)
	{
		if (Uri.TryCreate(_getEnvironmentVariable("DOCKER_HOST"), UriKind.Absolute, out Uri? endpoint)
			&& endpoint.Scheme is "tcp" or "http" or "https" or "ssh"
			&& endpoint.Host.Length > 0)
		{
			return endpoint.Host;
		}

		// From inside a container the published ports are on the host, which the gateway of the network reaches.
		string? gateway = _isInsideContainer() ? container?.NetworkSettings?.Networks?.Values.FirstOrDefault()?.Gateway : null;

		return string.IsNullOrEmpty(gateway) ? "127.0.0.1" : gateway;
	}

	/// <inheritdoc />
	public string ToRuntimePath(string hostPath) => hostPath;

	/// <inheritdoc />
	public string ToBindSource(string source) => source;
}
