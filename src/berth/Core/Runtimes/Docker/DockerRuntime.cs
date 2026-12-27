#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

using GoldBull.Berth.Cleanup;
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

	private readonly Lazy<Uri?> _engineEndpoint;

	private readonly TimeSpan _discoveryTimeout;

	/// <summary>
	/// Initializes a new instance of the <see cref="DockerRuntime" /> class.
	/// </summary>
	/// <param name="runner">The runner that starts the commands.</param>
	/// <param name="getEnvironmentVariable">Reads an environment variable; the process environment by default.</param>
	/// <param name="isInsideContainer">Tells whether the test process runs in a container; detected by default.</param>
	/// <param name="discoveryTimeout">The longest time the lookup of the engine address may take; ten seconds by default.</param>
	public DockerRuntime(ICliRunner runner, Func<string, string?>? getEnvironmentVariable = null, Func<bool>? isInsideContainer = null, TimeSpan? discoveryTimeout = null)
	{
		ArgumentNullException.ThrowIfNull(runner);

		// Reading the current context is local; a command that takes longer hangs.
		_discoveryTimeout = discoveryTimeout ?? TimeSpan.FromSeconds(10);
		_getEnvironmentVariable = getEnvironmentVariable ?? Environment.GetEnvironmentVariable;
		_isInsideContainer = isInsideContainer ?? (static () => File.Exists("/.dockerenv"));
		Containers = new DockerContainerCommands(this, runner);
		Images = new DockerImageCommands(this, runner, _getEnvironmentVariable);
		Networks = new DockerNetworkCommands(runner);
		Volumes = new DockerVolumeCommands(runner);
		System = new DockerSystemCommands(runner);
		_engineEndpoint = new Lazy<Uri?>(() => FindEngineEndpoint(runner));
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

	/// <inheritdoc/>
	public Uri? EngineEndpoint => _engineEndpoint.Value;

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
	{
		Dictionary<string, string> variables = new(StringComparer.Ordinal);

		foreach (string name in new[] { "DOCKER_HOST", "DOCKER_CONTEXT", "DOCKER_CERT_PATH", "DOCKER_TLS_VERIFY", "DOCKER_TLS", "DOCKER_API_VERSION" })
		{
			if (_getEnvironmentVariable(name) is { Length: > 0 } value)
			{
				variables[name] = value;
			}
		}

		return new CleanupEngine(DockerCli.Executable, []) { Environment = variables };
	}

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

	// DOCKER_HOST wins over the current context, as it does for the command itself.
	private Uri? FindEngineEndpoint(ICliRunner runner)
	{
		string? host = _getEnvironmentVariable("DOCKER_HOST");

		if (string.IsNullOrEmpty(host))
		{
			using CancellationTokenSource timeout = new(_discoveryTimeout);

			try
			{
				// Task.Run keeps a caller with a synchronization context from blocking itself.
				host = Task.Run(() => DockerCli.RunAsync(runner, ["context", "inspect", "--format", "{{.Endpoints.docker.Host}}"], CliResource.Container, timeout.Token))
					.GetAwaiter()
					.GetResult()
					.OutputText
					.Trim();
			}
			catch (Exception exception) when (exception is Models.DockerApiException or OperationCanceledException or global::System.ComponentModel.Win32Exception)
			{
				return null;
			}
		}

		return Uri.TryCreate(host, UriKind.Absolute, out Uri? endpoint) ? endpoint : null;
	}
}
