using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.ContainerRuntimes;

/// <summary>
/// Creates container runtimes by name, or chooses the one that fits the host and what is needed.
/// </summary>
public static class ContainerRuntime
{
	private static readonly TimeSpan _probeTimeout = TimeSpan.FromSeconds(60);

	/// <summary>
	/// Creates the runtime of a name, without asking whether it works.
	/// </summary>
	/// <param name="name"><c>docker</c>, <c>nerdctl</c>, <c>wslc</c>, <c>wsl</c> or <c>windows</c>, compared without case.</param>
	/// <returns>A new runtime.</returns>
	/// <exception cref="ArgumentException">No runtime has the name.</exception>
	/// <exception cref="PlatformNotSupportedException"><c>wslc</c>, <c>wsl</c> or <c>windows</c> is asked for on another host than Windows.</exception>
	public static IContainerRuntime Create(string name) => RuntimeRegistry.Default.Create(name, new CliRunner());

	/// <summary>
	/// Chooses a runtime for Linux containers.
	/// </summary>
	/// <remarks>
	/// A given name, else that of the environment variable <c>GB_BERTH_RUNTIME</c>, wins and is not asked whether it works.
	/// Otherwise the runtimes of the host are tried in turn, on Windows <c>wslc</c> then <c>wsl</c>, elsewhere <c>docker</c>
	/// then <c>nerdctl</c>: those that lack a required capability are skipped, and the first whose engine answers is returned.
	/// </remarks>
	/// <param name="required">The capabilities the runtime must have.</param>
	/// <param name="name">The name of the runtime, or <see langword="null" /> to choose.</param>
	/// <param name="logger">Receives the choice; none if <see langword="null" />.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}" /> that returns a new runtime.</returns>
	/// <exception cref="ArgumentException">No runtime has the given name.</exception>
	/// <exception cref="InvalidOperationException">
	/// The named runtime lacks a required capability, <c>GB_BERTH_RUNTIME</c> names no runtime, or no runtime of the host has
	/// the capabilities and works.
	/// </exception>
	/// <exception cref="PlatformNotSupportedException">A Windows runtime is named on another host.</exception>
	public static Task<IContainerRuntime> SelectAsync(
		RuntimeCapabilities required = RuntimeCapabilities.None,
		string? name = null,
		ILogger? logger = null,
		CancellationToken cancellationToken = default)
		=> new CapabilitySelection(
			OperatingSystem.IsWindows(),
			RuntimeRegistry.Default,
			Create,
			static (runtime, token) => RuntimeProbe.ProbeAsync(runtime, _probeTimeout, token),
			Environment.GetEnvironmentVariable,
			logger ?? NullLogger.Instance).SelectAsync(required, name, cancellationToken);
}
