#nullable enable

using System;
using System.Collections.Generic;

using GoldBull.Berth.Runtimes.Cli;

namespace GoldBull.Berth.Runtimes.Wsl;

/// <summary>
/// Drives Docker in a WSL2 distribution that the library makes.
/// </summary>
/// <remarks>
/// The distribution can be made and started. The engine operations are missing so far and throw a
/// <see cref="NotSupportedException" />.
/// </remarks>
internal sealed class WslRuntime : IContainerRuntime
{
	/// <summary>
	/// The name under which the runtime is registered.
	/// </summary>
	public const string RuntimeName = "wsl";

	/// <summary>
	/// Initializes a new instance of the <see cref="WslRuntime" /> class.
	/// </summary>
	/// <param name="runner">The runner that starts the commands.</param>
	public WslRuntime(ICliRunner runner)
	{
		ArgumentNullException.ThrowIfNull(runner);

		Distribution = new WslDistribution(runner, WslDistributionOptions.CreateDefault());
	}

	/// <summary>
	/// Gets the distribution the engine runs in.
	/// </summary>
	/// <value>The distribution.</value>
	public WslDistribution Distribution { get; }

	/// <inheritdoc />
	public string Name => RuntimeName;

	/// <inheritdoc />
	public RuntimeCapabilities Capabilities => RuntimeCapabilities.None;

	/// <inheritdoc />
	public Uri? EngineEndpoint => null;

	/// <inheritdoc />
	public IRuntimeContainerOperations Containers => throw NotAvailable("Container");

	/// <inheritdoc />
	public IRuntimeImageOperations Images => throw NotAvailable("Image");

	/// <inheritdoc />
	public IRuntimeNetworkOperations Networks => throw NotAvailable("Network");

	/// <inheritdoc />
	public IRuntimeVolumeOperations Volumes => throw NotAvailable("Volume");

	/// <inheritdoc />
	public IRuntimeSystemOperations System => throw NotAvailable("System");

	/// <inheritdoc />
	public IReadOnlyList<SettingRejection> GetRejectedSettings(Models.CreateContainerParameters parameters)
		=> throw NotAvailable("Container");

	/// <inheritdoc />
	public string GetPublishedPortHost(Models.ContainerInspectResponse? container) => throw NotAvailable("Container");

	/// <inheritdoc />
	public string ToRuntimePath(string hostPath) => throw NotAvailable("Container");

	/// <inheritdoc />
	public string ToBindSource(string source) => throw NotAvailable("Container");

	private static NotSupportedException NotAvailable(string kind)
		=> new($"{kind} operations are not available on the {RuntimeName} runtime yet.");
}
