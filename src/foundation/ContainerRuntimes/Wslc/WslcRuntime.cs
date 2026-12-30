namespace GoldBull.ContainerRuntimes.Wslc;

/// <summary>
/// Drives WSL containers through the <c>wslc</c> command.
/// </summary>
public sealed class WslcRuntime : IContainerRuntime
{
	/// <summary>
	/// The name under which the runtime is registered.
	/// </summary>
	internal const string RUNTIME_NAME = "wslc";

	/// <summary>
	/// Initializes a new instance of the <see cref="WslcRuntime" /> class that runs the <c>wslc</c> command of the host.
	/// </summary>
	[SupportedOSPlatform("windows")]
	public WslcRuntime()
		: this(new CliRunner())
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="WslcRuntime" /> class.
	/// </summary>
	/// <param name="runner">The runner that starts the commands.</param>
	[SupportedOSPlatform("windows")]
	internal WslcRuntime(ICliRunner runner)
	{
		ArgumentNullException.ThrowIfNull(runner);

		Containers = new WslcContainerCommands(this, runner);
		Images = new WslcImageCommands(this, runner);
		Networks = new WslcNetworkCommands(runner);
		Volumes = new WslcVolumeCommands(runner);
		System = new WslcSystemCommands(runner);
	}

	/// <inheritdoc />
	public string Name => RUNTIME_NAME;

	/// <inheritdoc />
	public RuntimeCapabilities Capabilities => RuntimeCapabilities.None;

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

	/// <summary>
	/// Writes an image of this engine to a tar file, for example to load it into another engine.
	/// </summary>
	/// <param name="reference">The image.</param>
	/// <param name="filePath">The file to write.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task" /> that represents the asynchronous operation.</returns>
	public Task SaveImageAsync(string reference, string filePath, CancellationToken cancellationToken = default)
		=> ((IImageSaver)Images).SaveAsync(reference, filePath, cancellationToken);

	/// <inheritdoc />
	/// <remarks>The version of <c>wslc</c> is that of the client, so the containers are listed, which needs a session.</remarks>
	public Task ProbeAsync(CancellationToken cancellationToken = default) => Containers.ListAsync(null, cancellationToken);

	/// <inheritdoc />
	CleanupEngine? IContainerRuntime.GetCleanupEngine() => new(WslcCli.EXECUTABLE, [], "list");

	/// <inheritdoc />
	public IReadOnlyList<SettingRejection> GetRejectedSettings(Models.CreateContainerParameters parameters)
		=> WslcCreateArguments.GetRejectedSettings(parameters);

	/// <inheritdoc />
	/// <remarks>Ports are published on the loopback address of the host.</remarks>
	public string GetPublishedPortHost(Models.ContainerInspectResponse? container) => "127.0.0.1";

	/// <inheritdoc />
	public string ToRuntimePath(string hostPath) => hostPath;

	/// <inheritdoc />
	/// <exception cref="RuntimeSettingNotSupportedException">The source is not a Windows path.</exception>
	public string ToBindSource(string source)
	{
		ArgumentNullException.ThrowIfNull(source);

		return WslcCreateArguments.IsWindowsPath(source)
			? source
			: throw new RuntimeSettingNotSupportedException(RUNTIME_NAME, WslcCreateArguments.BindSource);
	}
}
