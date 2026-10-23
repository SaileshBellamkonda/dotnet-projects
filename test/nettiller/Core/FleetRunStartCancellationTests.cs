// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// The stress test of a <see cref="FleetRun{T}"/> whose token is cancelled while it starts.
/// </summary>
/// <remarks>
/// <para>
/// The test hands over between two threads many thousands of times, so it needs both of them to run. It belongs to <see cref="FleetRunStartCancellationCollectionDefinition"/> so that it never shares the process with other tests: the
/// pauses of the garbage collections that they cause suspend both threads, and can take nearly all of the time limit of the test.
/// </para>
/// <para>
/// A machine with more threads to run than processors, whatever runs them, makes a hand-over wait for a processor. The test therefore stops starting runs after a budget that is far inside its time limit, and has then made fewer of them.
/// </para>
/// </remarks>
[Collection(FleetRunStartCancellationCollectionDefinition.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1069:Test methods with a Timeout should reference TestContext.Current.CancellationToken", Justification = "The timeout is a guard against a hang, because a hung test would hold the shared test lock.")]
public sealed class FleetRunStartCancellationTests
{
	private static async Task<int> WaitForTheCancellation(DeviceTarget target, DeviceSession session, CancellationToken cancellationToken)
	{
		await new TaskCompletionSource().Task.WaitAsync(cancellationToken);
		return 1;
	}

	// Never sleeps. The default spin sleeps for a millisecond or more every so often, and the other thread answers within microseconds: the sleeps were nearly all of the time of the test, and a canceller that woke from one
	// cancelled long after the offset it was meant to cancel at.
	private static void SpinUntilAtLeast(ref int counter, int value)
	{
		SpinWait spinner = default;
		while (Volatile.Read(ref counter) < value)
		{
			spinner.SpinOnce(sleep1Threshold: -1);
		}
	}

	/// <summary>
	/// Verifies that a run whose token is cancelled from another thread while the run starts always completes. The cancellation can land between the registration of the callback that fills the empty slots and the check of the
	/// token: the callback may then never run, because the registration is disposed first, so the starting thread has to fill the slots itself. The window is a few instructions wide, so the test is a stress test: it cancels at a
	/// different offset in each of many starts, as many as fit its budget, and a run that does not complete after both threads are done fails it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 180_000)]
	public async Task Start_WhenTheTokenIsCancelledFromAnotherThreadWhileTheRunStarts_AlwaysCompletesTheRun()
	{
		// Arrange
		const int ITERATIONS = 50_000;
		const int OFFSETS = 48;
		TimeSpan budget = TimeSpan.FromSeconds(30);
		FleetClientDouble client = new();
		DeviceTarget[] targets = [new("device-0.example.com")];
		CancellationTokenSource? current = null;
		int offset = 0;
		int armed = 0;
		int cancelled = 0;
		int incomplete = 0;
		bool finished = false;

		Task canceller = Task.Factory.StartNew(
			() =>
			{
				for (int iteration = 1; ; iteration++)
				{
					SpinUntilAtLeast(ref armed, iteration);
					if (Volatile.Read(ref finished))
					{
						return;
					}

					for (int step = 0; step < offset; step++)
					{
						Thread.SpinWait(1);
					}

					current!.Cancel();
					Volatile.Write(ref cancelled, iteration);
				}
			},
			CancellationToken.None,
			TaskCreationOptions.LongRunning,
			TaskScheduler.Default);

		// Act
		long started = Stopwatch.GetTimestamp();
		int next;
		for (next = 1; next <= ITERATIONS && Stopwatch.GetElapsedTime(started) < budget; next++)
		{
			using CancellationTokenSource source = new();
			FleetRun<int> run = new(client, TimeProvider.System, targets, WaitForTheCancellation, new FleetOptions(), source.Token);
			current = source;
			offset = next % OFFSETS;
			Volatile.Write(ref armed, next);
			run.Start();
			SpinUntilAtLeast(ref cancelled, next);
			if (!run.IsCompleted)
			{
				incomplete++;
			}
		}

		// The canceller waits for the next start: tell it that there is none.
		Volatile.Write(ref finished, true);
		Volatile.Write(ref armed, next);
		await canceller;

		// Assert
		Assert.Equal(0, incomplete);
	}
}
