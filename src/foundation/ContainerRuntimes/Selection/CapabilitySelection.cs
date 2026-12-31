namespace GoldBull.ContainerRuntimes.Selection;

/// <summary>
/// Chooses the runtime for Linux containers that has the required capabilities.
/// </summary>
/// <param name="isWindows">Whether the host is Windows.</param>
/// <param name="registry">The runtimes by name.</param>
/// <param name="create">Returns the runtime of a name.</param>
/// <param name="probe">Returns why a runtime cannot be used, or <see langword="null" /> when it works.</param>
/// <param name="getEnvironmentVariable">Reads an environment variable.</param>
/// <param name="logger">Receives the choice and its reason.</param>
internal sealed partial class CapabilitySelection(
	bool isWindows,
	RuntimeRegistry registry,
	Func<string, IContainerRuntime> create,
	Func<IContainerRuntime, CancellationToken, Task<Exception?>> probe,
	Func<string, string?> getEnvironmentVariable,
	ILogger logger)
{
	/// <summary>
	/// Returns the named runtime, else the one <c>GB_BERTH_RUNTIME</c> names, else the first candidate of the host that has
	/// the capabilities and works.
	/// </summary>
	/// <param name="required">The capabilities the runtime must have.</param>
	/// <param name="name">The name of the runtime, or <see langword="null" />.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}" /> that returns the runtime.</returns>
	/// <exception cref="InvalidOperationException">
	/// The named runtime lacks a capability, the variable names no runtime, or no candidate has the capabilities and works.
	/// </exception>
	public async Task<IContainerRuntime> SelectAsync(RuntimeCapabilities required, string? name, CancellationToken cancellationToken = default)
	{
		string named = registry.ResolveName(name, string.Empty, getEnvironmentVariable);

		if (named.Length > 0)
		{
			IContainerRuntime chosen = create(named);
			RuntimeCapabilities missing = required & ~chosen.Capabilities;

			if (missing == RuntimeCapabilities.None)
			{
				return chosen;
			}

			string origin = string.IsNullOrEmpty(name) ? $", which {RuntimeRegistry.OVERRIDE_VARIABLE} names," : string.Empty;
			throw new InvalidOperationException($"The '{chosen.Name}' runtime{origin} lacks the required capabilities: {missing}.");
		}

		List<string> failures = [];

		foreach (string candidate in RuntimeSelection.GetLinuxCandidates(isWindows))
		{
			IContainerRuntime runtime = create(candidate);
			RuntimeCapabilities missing = required & ~runtime.Capabilities;

			if (missing != RuntimeCapabilities.None)
			{
				failures.Add($"{candidate}: lacks {missing}");
				continue;
			}

			Exception? failure = await probe(runtime, cancellationToken)
				.ConfigureAwait(false);

			if (failure is null)
			{
				LogSelected(logger, candidate, required);
				return runtime;
			}

			failures.Add($"{candidate}: {failure.Message}");
		}

		throw new InvalidOperationException($"No runtime for Linux containers with the capabilities '{required}' is available on this {(isWindows ? "Windows" : "Linux")} host. Tried: {string.Join("; ", failures)}.");
	}

	[LoggerMessage(Level = LogLevel.Debug, Message = "Selected the {Runtime} runtime for the capabilities {Capabilities}")]
	private static partial void LogSelected(ILogger logger, string runtime, RuntimeCapabilities capabilities);
}
