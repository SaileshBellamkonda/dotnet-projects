// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Counts the faults of tasks that nobody read, so a test can prove that the failure of work which was given up on is read and dropped instead of being reported by the runtime when the task is finalized.
/// </summary>
/// <remarks>
/// <para>
/// The runtime raises <see cref="TaskScheduler.UnobservedTaskException"/> on the finalizer thread, for a faulted task whose exception was never read, once the task has been collected. So a scenario has to
/// run in a method of its own that returns when the work is abandoned (<c>[MethodImpl(MethodImplOptions.NoInlining)]</c>), so that no local holds the task, and the test has to
/// <see cref="SettleAsync"/> afterwards. The event is raised for every task of the process, so only a fault whose message is the marker of the scenario is counted: give each scenario a message of its own.
/// </para>
/// </remarks>
internal sealed class UnobservedFaultWatch : IDisposable
{
	private readonly string _marker;

	private int _count;

	/// <summary>Initializes a new instance of the <see cref="UnobservedFaultWatch"/> class and starts to watch.</summary>
	/// <param name="marker">The message of the exception that the scenario faults with; no other test uses it.</param>
	public UnobservedFaultWatch(string marker)
	{
		ArgumentException.ThrowIfNullOrEmpty(marker);
		_marker = marker;

		// A task that faulted and was dropped reports its exception when it is finalized, so the garbage of earlier tests is collected before the scenario starts.
		Collect();
		TaskScheduler.UnobservedTaskException += OnUnobserved;
	}

	/// <summary>Gets how many unobserved faults with the marker were reported so far.</summary>
	/// <value>The number of faults.</value>
	public int Count => Volatile.Read(ref _count);

	/// <summary>Lets the work of the scenario end and then collects the garbage, so that every fault nobody read has been reported when this returns.</summary>
	/// <param name="cancellationToken">A token to observe while waiting.</param>
	/// <returns>A task that completes when the garbage has been collected.</returns>
	public static async Task SettleAsync(CancellationToken cancellationToken)
	{
		await Task.Delay(50, cancellationToken).ConfigureAwait(false);
		Collect();
	}

	/// <inheritdoc/>
	public void Dispose() => TaskScheduler.UnobservedTaskException -= OnUnobserved;

	private static void Collect()
	{
		for (int round = 0; round < 3; round++)
		{
			GC.Collect();
			GC.WaitForPendingFinalizers();
		}
	}

	private void OnUnobserved(object? sender, UnobservedTaskExceptionEventArgs args)
	{
		if (args.Exception.InnerExceptions.Any(inner => string.Equals(inner.Message, _marker, StringComparison.Ordinal)))
		{
			_ = Interlocked.Increment(ref _count);
			args.SetObserved();
		}
	}
}
