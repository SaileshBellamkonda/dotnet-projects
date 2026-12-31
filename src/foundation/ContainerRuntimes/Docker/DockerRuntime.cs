namespace GoldBull.ContainerRuntimes.Docker;

/// <summary>
/// Drives a Linux Docker engine through the <c>docker</c> command.
/// </summary>
/// <remarks>The command reads <c>DOCKER_HOST</c> and the current context itself.</remarks>
public sealed class DockerRuntime : IContainerRuntime
{
	/// <summary>
	/// The name under which the runtime is registered.
	/// </summary>
	internal const string RUNTIME_NAME = "docker";

	private readonly Func<string, string?> _getEnvironmentVariable;

	private readonly Func<bool> _isInsideContainer;

	private readonly Lazy<Uri?> _engineEndpoint;

	private readonly TimeSpan _discoveryTimeout;

	/// <summary>
	/// Initializes a new instance of the <see cref="DockerRuntime" /> class that runs the <c>docker</c> command of the host.
	/// </summary>
	/// <param name="variables">
	/// The variables that choose the engine, such as <c>DOCKER_HOST</c> or <c>DOCKER_CONTEXT</c>; they win over those of the
	/// process. Those of the process alone if <see langword="null" />.
	/// </param>
	public DockerRuntime(IReadOnlyDictionary<string, string>? variables = null)
		: this(AddVariables(new CliRunner(), variables), ReadThrough(variables))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="DockerRuntime" /> class.
	/// </summary>
	/// <param name="runner">The runner that starts the commands.</param>
	/// <param name="getEnvironmentVariable">Reads an environment variable; the process environment by default.</param>
	/// <param name="isInsideContainer">Tells whether the test process runs in a container; detected by default.</param>
	/// <param name="discoveryTimeout">The longest time the lookup of the engine address may take; ten seconds by default.</param>
	internal DockerRuntime(ICliRunner runner, Func<string, string?>? getEnvironmentVariable = null, Func<bool>? isInsideContainer = null, TimeSpan? discoveryTimeout = null)
	{
		ArgumentNullException.ThrowIfNull(runner);

		// Reading the current context is local; a command that takes longer hangs.
		_discoveryTimeout = discoveryTimeout ?? TimeSpan.FromSeconds(10);
		_getEnvironmentVariable = getEnvironmentVariable ?? DockerVariables.Read;
		_isInsideContainer = isInsideContainer ?? (static () => File.Exists("/.dockerenv"));
		Containers = new DockerContainerCommands(this, runner);
		Images = new DockerImageCommands(this, runner, _getEnvironmentVariable);
		Networks = new DockerNetworkCommands(runner);
		Volumes = new DockerVolumeCommands(runner);
		System = new DockerSystemCommands(runner);
		_engineEndpoint = new Lazy<Uri?>(() => FindEngineEndpoint(runner));
	}

	/// <inheritdoc />
	public string Name => RUNTIME_NAME;

	/// <summary>
	/// Creates a runtime that passes the variables to every command, through a runner of the caller.
	/// </summary>
	/// <param name="runner">The runner that starts the commands.</param>
	/// <param name="variables">The variables that choose the engine.</param>
	/// <returns>The runtime.</returns>
	internal static DockerRuntime Create(ICliRunner runner, IReadOnlyDictionary<string, string> variables)
		=> new(AddVariables(runner, variables), ReadThrough(variables));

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
	CleanupEngine? IContainerRuntime.GetCleanupEngine()
	{
		Dictionary<string, string> variables = new(StringComparer.Ordinal);

		foreach (string name in new[] { "DOCKER_HOST", "DOCKER_CONTEXT", "DOCKER_CERT_PATH", "DOCKER_TLS_VERIFY", "DOCKER_TLS", "DOCKER_API_VERSION" })
		{
			if (_getEnvironmentVariable(name) is { Length: > 0 } value)
			{
				variables[name] = value;
			}
		}

		return new CleanupEngine(DockerCli.EXECUTABLE, []) { Environment = variables };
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

	private static ICliRunner AddVariables(ICliRunner runner, IReadOnlyDictionary<string, string>? variables)
		=> variables is { Count: > 0 } ? new VariableRunner(runner, variables) : runner;

	private static Func<string, string?> ReadThrough(IReadOnlyDictionary<string, string>? variables)
		=> name => variables is not null && variables.TryGetValue(name, out string? value) ? value : DockerVariables.Read(name);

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

	// The variables of a command win over the configured ones.
	private sealed class VariableRunner(ICliRunner inner, IReadOnlyDictionary<string, string> variables) : ICliRunner
	{
		public Task<int> RunAsync(CliCommand command, Stream standardOutput, Stream standardError, CancellationToken cancellationToken = default)
		{
			Dictionary<string, string> environment = new(variables, StringComparer.Ordinal);

			foreach ((string name, string value) in command.Environment ?? new Dictionary<string, string>())
			{
				environment[name] = value;
			}

			return inner.RunAsync(command with { Environment = environment }, standardOutput, standardError, cancellationToken);
		}
	}
}
