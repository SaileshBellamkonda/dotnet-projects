#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Cleanup;
using GoldBull.Berth.Runtimes.Cli;

namespace GoldBull.Berth.Runtimes.Wslc;

/// <summary>
/// Drives WSL containers through the <c>wslc</c> command.
/// </summary>
internal sealed class WslcRuntime : IContainerRuntime
{
	/// <summary>
	/// The name under which the runtime is registered.
	/// </summary>
	public const string RuntimeName = "wslc";

	/// <summary>
	/// Initializes a new instance of the <see cref="WslcRuntime" /> class.
	/// </summary>
	/// <param name="runner">The runner that starts the commands.</param>
	public WslcRuntime(ICliRunner runner)
	{
		ArgumentNullException.ThrowIfNull(runner);

		Containers = new WslcContainerCommands(this, runner);
		Images = new WslcImageCommands(this, runner);
		Networks = new WslcNetworkCommands(runner);
		Volumes = new WslcVolumeCommands(runner);
		System = new WslcSystemCommands(runner);
	}

	/// <inheritdoc />
	public string Name => RuntimeName;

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

	/// <inheritdoc />
	/// <remarks>The version of <c>wslc</c> is that of the client, so the containers are listed, which needs a session.</remarks>
	public Task ProbeAsync(CancellationToken cancellationToken = default) => Containers.ListAsync(null, cancellationToken);

	/// <inheritdoc />
	public CleanupEngine GetCleanupEngine() => new(WslcCli.Executable, [], "list");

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
			: throw new RuntimeSettingNotSupportedException(RuntimeName, WslcCreateArguments.BindSource);
	}
}
