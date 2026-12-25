#nullable enable

using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Runtimes.Docker;

namespace GoldBull.Berth.Runtimes.Cli;

/// <summary>
/// Provides the runtimes of the process: one instance per name.
/// </summary>
internal static class RuntimeProvider
{
	private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(60);

	private static readonly ConcurrentDictionary<string, Lazy<IContainerRuntime>> Runtimes = new(StringComparer.OrdinalIgnoreCase);

	private static readonly ConcurrentDictionary<string, Lazy<Exception?>> Failures = new(StringComparer.OrdinalIgnoreCase);

	/// <summary>
	/// Returns the name of the runtime to use.
	/// </summary>
	/// <param name="name">The configured name, or <see langword="null"/> to use the override variable or the docker runtime.</param>
	/// <returns>The name of the runtime.</returns>
	public static string ResolveName(string? name)
		=> RuntimeRegistry.Default.ResolveName(name, DockerRuntime.RuntimeName, Environment.GetEnvironmentVariable);

	/// <summary>
	/// Returns a runtime.
	/// </summary>
	/// <param name="name">The configured name, or <see langword="null"/> for the default runtime.</param>
	/// <returns>The shared instance of the runtime.</returns>
	/// <exception cref="ArgumentException">Thrown when no runtime has the name.</exception>
	public static IContainerRuntime Get(string? name)
		=> Runtimes.GetOrAdd(ResolveName(name), static key => new Lazy<IContainerRuntime>(() => RuntimeRegistry.Default.Create(key, new CliRunner()))).Value;

	/// <summary>
	/// Returns why the engine of a runtime cannot be reached. The engine is asked once per process.
	/// </summary>
	/// <param name="name">The configured name, or <see langword="null"/> for the default runtime.</param>
	/// <returns>The failure, or <see langword="null"/> when the engine answered.</returns>
	public static Exception? GetUnavailableReason(string? name)
		=> Failures.GetOrAdd(ResolveName(name), static key => new Lazy<Exception?>(() => Probe(Get(key), ProbeTimeout))).Value;

	/// <summary>
	/// Asks the engine of a runtime for its version.
	/// </summary>
	/// <param name="runtime">The runtime.</param>
	/// <param name="timeout">The longest time the engine may take to answer.</param>
	/// <returns>The failure, or <see langword="null"/> when the engine answered in time.</returns>
	internal static Exception? Probe(IContainerRuntime runtime, TimeSpan timeout)
	{
		using CancellationTokenSource source = new(timeout);

		try
		{
			// Task.Run keeps a caller with a synchronization context from blocking itself.
			_ = Task.Run(() => runtime.System.GetVersionAsync(source.Token)).GetAwaiter().GetResult();
			return null;
		}
		catch (OperationCanceledException exception) when (source.IsCancellationRequested)
		{
			return new TimeoutException($"The engine did not answer within {timeout.TotalSeconds:0.###} seconds.", exception);
		}
#pragma warning disable CA1031 // Any failure means that the engine cannot be used; it is reported to the caller.
		catch (Exception exception)
#pragma warning restore CA1031
		{
			return exception;
		}
	}
}
