#nullable enable

using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Configurations;
using GoldBull.Berth.Containers;
using GoldBull.Berth.Runtimes.Cli;

using Microsoft.Extensions.Logging;

namespace GoldBull.Berth.Cleanup;

/// <summary>
/// Sees to it that what a session makes on an engine is removed: before the first resource, a watchdog is started and what
/// ended sessions left is swept.
/// </summary>
internal static partial class SessionCleanup
{
	// For each of the two steps by itself.
	private static readonly TimeSpan Limit = TimeSpan.FromMinutes(1);

	private static readonly ConcurrentDictionary<string, Lazy<Task>> Started = new(StringComparer.Ordinal);

	/// <summary>
	/// Prepares the cleanup of an engine for a resource of the session, once per engine and label.
	/// </summary>
	/// <remarks>Does nothing for a resource that is not cleaned up, or when the reaper is turned off.</remarks>
	/// <param name="sessionId">The session id of the resource.</param>
	/// <param name="runtime">The engine the resource is made on.</param>
	/// <param name="logger">Receives failures, which do not stop the resource.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task" /> that represents the asynchronous operation.</returns>
	public static Task StartAsync(Guid sessionId, IContainerRuntime runtime, ILogger logger, CancellationToken cancellationToken = default)
		=> StartAsync(sessionId, runtime, $"{ResourceReaper.ResourceReaperSessionLabel}={ResourceReaper.DefaultSessionId:D}", logger, cancellationToken);

	/// <summary>
	/// As the other overload, for what carries a label of its own, such as the project of a compose file.
	/// </summary>
	/// <param name="sessionId">The session id of the resource.</param>
	/// <param name="runtime">The engine the resource is made on.</param>
	/// <param name="label">The label, as <c>name=value</c>.</param>
	/// <param name="logger">Receives failures, which do not stop the resource.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task" /> that represents the asynchronous operation.</returns>
	public static Task StartAsync(Guid sessionId, IContainerRuntime runtime, string label, ILogger logger, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(runtime);

		if (!TestcontainersSettings.ResourceReaperEnabled || sessionId != ResourceReaper.DefaultSessionId || runtime.GetCleanupEngine() is not { } engine)
		{
			return Task.CompletedTask;
		}

		// Shared by all callers, so it does not end with the token of one of them.
		return Started.GetOrAdd($"{runtime.Name}\n{label}", _ => new Lazy<Task>(() => PrepareAsync(runtime, engine, label, new CliRunner(), Limit, logger))).Value.WaitAsync(cancellationToken);
	}

	/// <summary>
	/// Starts the watchdog and then sweeps, each within <paramref name="limit" />. A failure of one is logged and does not
	/// keep the other from running.
	/// </summary>
	/// <remarks>
	/// The watchdog is first: a sweep takes as long as there is something left to remove, and this session is to be removed
	/// however that goes. The caller waits for the sweep too, so that what a killed run left under a fixed name or host
	/// port is gone before the first resource is made.
	/// </remarks>
	/// <param name="runtime">The engine.</param>
	/// <param name="engine">How the watchdog reaches the engine.</param>
	/// <param name="label">The label, as <c>name=value</c>, of what the watchdog removes.</param>
	/// <param name="launcher">Runs the launcher of the watchdog.</param>
	/// <param name="limit">The time each step has.</param>
	/// <param name="logger">Receives the failures.</param>
	/// <returns>A <see cref="Task" /> that represents the asynchronous operation.</returns>
	internal static async Task PrepareAsync(IContainerRuntime runtime, CleanupEngine engine, string label, ICliRunner launcher, TimeSpan limit, ILogger logger)
	{
#pragma warning disable CA1031 // Cleaning up must not keep a test from running.
		try
		{
			using CancellationTokenSource timeout = new(limit);

			await Watchdog.StartAsync(launcher, engine, label, timeout.Token)
				.ConfigureAwait(false);
		}
		catch (Exception exception)
		{
			LogWatchdogFailed(logger, runtime.Name, exception);
		}

		try
		{
			using CancellationTokenSource timeout = new(limit);

			await SessionSweep.SweepAsync(runtime, SessionOwner.IsGone, timeout.Token)
				.ConfigureAwait(false);
		}
		catch (Exception exception)
		{
			LogSweepFailed(logger, runtime.Name, exception);
		}
#pragma warning restore CA1031
	}

	[LoggerMessage(Level = LogLevel.Warning, Message = "Could not remove what earlier sessions left on the {Runtime} runtime")]
	private static partial void LogSweepFailed(ILogger logger, string runtime, Exception exception);

	[LoggerMessage(Level = LogLevel.Warning, Message = "No watchdog runs for the {Runtime} runtime: what this session leaves there is removed by the next one")]
	private static partial void LogWatchdogFailed(ILogger logger, string runtime, Exception exception);
}
