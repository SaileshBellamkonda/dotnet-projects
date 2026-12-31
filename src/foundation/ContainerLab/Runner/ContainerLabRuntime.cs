// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

namespace GoldBull.ContainerLab.Runner;

/// <summary>Chooses the container runtime the labs run on, and the host at which their published ports are reached.</summary>
/// <remarks>
/// A lab needs a privileged helper with the socket of the engine, so only a runtime with both capabilities is chosen: <c>docker</c> on Linux, Docker in WSL
/// (<c>wsl</c>) on Windows, or the runtime <c>GB_BERTH_RUNTIME</c> names. On Windows a set <c>DOCKER_HOST</c> names the engine, which only the <c>docker</c>
/// runtime reaches.
/// </remarks>
internal static class ContainerLabRuntime
{
	/// <summary>The capabilities a runtime needs to run a lab.</summary>
	public const RuntimeCapabilities REQUIRED_CAPABILITIES = RuntimeCapabilities.Privileged | RuntimeCapabilities.EngineSocket;

	private const string RUNTIME_VARIABLE = "GB_BERTH_RUNTIME";

	private const string DOCKER_HOST_VARIABLE = "DOCKER_HOST";

	private const string HOST_OVERRIDE_VARIABLE = "TESTCONTAINERS_HOST_OVERRIDE";

	// Keeps one instance per choice: a runtime of WSL remembers that its distribution has started.
	private static readonly ConcurrentDictionary<string, IContainerRuntime> _selected = new(StringComparer.Ordinal);

	/// <summary>Gets the runtime, choosing it on the first call for the current settings. A failed choice is not remembered.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the runtime.</returns>
	/// <exception cref="InvalidOperationException">Thrown when no runtime that can run a lab is available, or the named one cannot.</exception>
	public static async Task<IContainerRuntime> GetAsync(CancellationToken cancellationToken = default)
	{
		string? name = GetPreferredName(OperatingSystem.IsWindows(), Environment.GetEnvironmentVariable);
		string key = name ?? Environment.GetEnvironmentVariable(RUNTIME_VARIABLE) ?? string.Empty;
		if (_selected.TryGetValue(key, out IContainerRuntime? runtime))
		{
			return runtime;
		}

		runtime = await ContainerRuntime.SelectAsync(REQUIRED_CAPABILITIES, name, cancellationToken: cancellationToken).ConfigureAwait(false);
		return _selected.GetOrAdd(key, runtime);
	}

	/// <summary>Gets the runtime to ask for by name, when the settings of the host call for another than the default.</summary>
	/// <param name="isWindows">Whether the host is Windows.</param>
	/// <param name="getEnvironmentVariable">Reads an environment variable.</param>
	/// <returns><c>docker</c> on Windows when <c>DOCKER_HOST</c> is set and <c>GB_BERTH_RUNTIME</c> is not; otherwise <see langword="null"/>.</returns>
	internal static string? GetPreferredName(bool isWindows, Func<string, string?> getEnvironmentVariable) =>
		isWindows
		&& string.IsNullOrWhiteSpace(getEnvironmentVariable(RUNTIME_VARIABLE))
		&& !string.IsNullOrWhiteSpace(getEnvironmentVariable(DOCKER_HOST_VARIABLE))
			? "docker"
			: null;

	/// <summary>Gets the name or address at which the published ports of a lab are reached.</summary>
	/// <param name="runtime">The runtime the lab runs on.</param>
	/// <param name="getEnvironmentVariable">Reads an environment variable.</param>
	/// <returns>The <c>TESTCONTAINERS_HOST_OVERRIDE</c> variable, else the published-port host of the runtime.</returns>
	internal static string ResolveHostname(IContainerRuntime runtime, Func<string, string?> getEnvironmentVariable)
	{
		string? overridden = getEnvironmentVariable(HOST_OVERRIDE_VARIABLE);
		return string.IsNullOrWhiteSpace(overridden) ? runtime.GetPublishedPortHost(container: null) : overridden.Trim();
	}
}
