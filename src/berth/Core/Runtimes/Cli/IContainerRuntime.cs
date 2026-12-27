#nullable enable

using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Cleanup;

namespace GoldBull.Berth.Runtimes.Cli;

/// <summary>
/// Drives one container runtime through its command line.
/// </summary>
internal interface IContainerRuntime
{
	/// <summary>
	/// Gets the name of the runtime.
	/// </summary>
	/// <value>The name under which the runtime is registered, for example <c>docker</c>.</value>
	string Name { get; }

	/// <summary>
	/// Gets the optional features of the runtime.
	/// </summary>
	/// <value>The features.</value>
	RuntimeCapabilities Capabilities { get; }

	/// <summary>
	/// Gets the address of the engine the runtime talks to.
	/// </summary>
	/// <value>The address, or <see langword="null"/> when the runtime cannot tell. The first read may run a command.</value>
	Uri? EngineEndpoint { get; }

	/// <summary>
	/// Gets the container operations.
	/// </summary>
	/// <value>The operations.</value>
	IRuntimeContainerOperations Containers { get; }

	/// <summary>
	/// Gets the image operations.
	/// </summary>
	/// <value>The operations.</value>
	IRuntimeImageOperations Images { get; }

	/// <summary>
	/// Gets the network operations.
	/// </summary>
	/// <value>The operations.</value>
	IRuntimeNetworkOperations Networks { get; }

	/// <summary>
	/// Gets the volume operations.
	/// </summary>
	/// <value>The operations.</value>
	IRuntimeVolumeOperations Volumes { get; }

	/// <summary>
	/// Gets the engine operations.
	/// </summary>
	/// <value>The operations.</value>
	IRuntimeSystemOperations System { get; }

	/// <summary>
	/// Gets the settings of a create request that this runtime cannot apply, without creating anything.
	/// </summary>
	/// <param name="parameters">The create request.</param>
	/// <returns>The settings; empty if the runtime can create the container.</returns>
	IReadOnlyList<SettingRejection> GetRejectedSettings(Models.CreateContainerParameters parameters);

	/// <summary>
	/// Gets the host name under which the test process reaches the published ports of a container.
	/// </summary>
	/// <param name="container">The inspected container, or <see langword="null" /> before it exists.</param>
	/// <returns>The host name or address.</returns>
	string GetPublishedPortHost(Models.ContainerInspectResponse? container);

	/// <summary>
	/// Translates the path of a host file that a command reads or writes into the form the command understands.
	/// </summary>
	/// <param name="hostPath">The absolute path on the host.</param>
	/// <returns>The path for the command line.</returns>
	string ToRuntimePath(string hostPath);

	/// <summary>
	/// Translates the source of a bind mount into the form the runtime understands.
	/// </summary>
	/// <param name="source">A path on the host, or a path of the engine such as that of its socket.</param>
	/// <returns>The source for the command line.</returns>
	/// <exception cref="RuntimeSettingNotSupportedException">
	/// The runtime cannot mount the source. It must say so itself where its command would create a folder instead of failing.
	/// </exception>
	string ToBindSource(string source);

	/// <summary>
	/// Asks whether the runtime can be used, without making or downloading anything.
	/// </summary>
	/// <remarks>By default the engine is asked for its version.</remarks>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task" /> that fails when the runtime cannot be used.</returns>
	Task ProbeAsync(CancellationToken cancellationToken = default) => System.GetVersionAsync(cancellationToken);

	/// <summary>
	/// Gets how a process outside of the library reaches the engine, to clean it up.
	/// </summary>
	/// <returns>The command, or <see langword="null" /> when the engine is not cleaned up this way.</returns>
	CleanupEngine? GetCleanupEngine() => null;
}
