// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Chaos;

/// <summary>
/// Chaos scenarios: for each race that the engine invariants of <c>docs/dev/nettiller/design-rules.md</c> (section 17.1) name, a deterministic provocation of the adverse interleaving between the engine and a device, a transport or the clock, driven through the public surface of the
/// test-support package (the manual clock, the fault decorator, the in-memory device) and the client. A race here is a chosen interleaving and not a probability: time is the manual clock, a call that must still be running when the test acts is held by a task that the test
/// completes, and a test that has to wait for another call to reach a point waits until it has, for a bounded time, so a regression fails the test and never hangs it. Every scenario asserts exact states and exact times on the manual clock.
/// </summary>
/// <remarks>
/// The scenarios are in partial files by area: the clock, the sessions, the leases, the pool, the prompt and the secrets. The scenarios that need an SSH server to provoke the race are not here (the carrier rules of section 17.2 and the order of the SSH authentication chain).
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The doubles hold nothing to release, and a lease that a scenario holds is disposed by the scenario.")]
public sealed partial class ChaosScenarioTests : IAsyncDisposable
{
	// The longest a scenario may take: a regression that leaves a call waiting for the manual clock to move, or for a gate that nobody releases, fails a scenario that awaits it by this limit instead of hanging the run.
	private const int HANG_GUARD = 60_000;

	// The longest a scenario waits, in real time, for another call to reach a point. A count of yields is no bound: it runs out while the thread of the other call is merely not running, as on a loaded machine.
	private static readonly TimeSpan _reachLimit = TimeSpan.FromSeconds(30);

	// What opening a session costs on the in-memory device on the manual clock: the read of the login and the read of the prompt after the first Enter each end after the setup settle of the platform (200 ms) in which the device is silent.
	private static readonly TimeSpan _openCost = TimeSpan.FromMilliseconds(400);

	// What the graceful close of a session costs: the logout is read to the prompt with the mode-check settle of the platform (200 ms).
	private static readonly TimeSpan _closeCost = TimeSpan.FromMilliseconds(200);

	private readonly ManualTimeProvider _clock = new();

	private readonly List<ServiceProvider> _providers = [];

	private readonly List<DeviceGates> _gates = [];

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		// A scenario that failed may leave a call that is held in a transport, a call that waits for a lease, or a close that waits for its time. The held calls are let go first (a close that starts while the containers are disposed would otherwise wait for a call that nobody
		// releases), then the clock runs on, so that every wait ends and the containers can be disposed.
		foreach (DeviceGates gates in _gates)
		{
			gates.ReleaseAll();
		}

		_clock.Advance(TimeSpan.FromHours(2));
		foreach (ServiceProvider provider in _providers)
		{
			await provider.DisposeAsync();
		}
	}

	private (ServiceProvider Provider, DeviceGates Gates) Host(FaultPlan? faults = null, Action<NetTillerOptions>? configure = null, ISessionTranscriptSink? transcripts = null)
	{
		(ServiceProvider provider, DeviceGates gates) = ChaosHost.Build(_clock, faults, configure, transcripts);
		_providers.Add(provider);
		_gates.Add(gates);
		return (provider, gates);
	}

	// Waits until the condition holds, at most _reachLimit, and fails with the message when it never does.
	private static async Task UntilAsync(Func<bool> condition, string what)
	{
		long started = Stopwatch.GetTimestamp();
		while (!condition() && Stopwatch.GetElapsedTime(started) < _reachLimit)
		{
			await Task.Delay(1, TestContext.Current.CancellationToken);
		}

		Assert.True(condition(), what);
	}

	// Waits until a call is held in the transport (the gate was armed for its line), at most _reachLimit, and fails with a message when it never is.
	private static Task EnteredAsync(DeviceGates gates) => UntilAsync(() => gates.Entered.IsCompleted, "The call never blocked in the transport: the armed line was never written.");

	// Gives whatever the last step scheduled on the pool a fixed number of yields to run before a scenario asserts that something has NOT happened. It proves nothing by itself: the assertion that follows says what did not happen, and a step that must have happened is awaited with UntilAsync.
	private static async Task LetPendingWorkRunAsync()
	{
		for (int turn = 0; turn < 1_000; turn++)
		{
			await Task.Yield();
		}
	}

	private static NetTillerLeaseCounts Leases(IServiceProvider provider) => provider.GetRequiredService<NetTillerHealth>().GetSnapshot().Leases;

	private static NetTillerPoolCounts Pool(IServiceProvider provider) => provider.GetRequiredService<NetTillerHealth>().GetSnapshot().Pool;

	// Runs an operation on one session of the lab device and reports how it ended, whether the engine could still vouch for the shell of the session when it did, and how long the operation took on the manual clock. A failure of the engine or a cancellation is the result;
	// anything else is a defect of the scenario and passes through.
	private async Task<Outcome> RunAsync(ServiceProvider provider, Func<DeviceSession, CancellationToken, Task> operation, CancellationToken callToken)
	{
		Exception? failure = null;
		bool shellStateKnown = true;
		TimeSpan elapsed = TimeSpan.Zero;
		TimeSpan endedAt = TimeSpan.Zero;
		_ = await provider.GetRequiredService<INetTillerClient>().ExecuteAsync(ChaosHost.Target(), async (session, token) =>
		{
			TimeSpan before = _clock.Elapsed;
			try
			{
				await operation(session, token);
			}
			catch (Exception ex) when (ex is NetTillerException or OperationCanceledException)
			{
				failure = ex;
				shellStateKnown = session.IsShellStateKnown;
			}

			endedAt = _clock.Elapsed;
			elapsed = endedAt - before;
			return true;
		}, callToken);
		return new Outcome(failure, shellStateKnown, elapsed, endedAt);
	}

	/// <summary>How an operation on a session ended.</summary>
	/// <param name="Failure">The failure of the engine or the cancellation the operation ended in, or <see langword="null"/> when it succeeded.</param>
	/// <param name="ShellStateKnown">Whether the engine could vouch for the shell of the session when the operation ended.</param>
	/// <param name="Elapsed">How long the operation took on the manual clock.</param>
	/// <param name="EndedAt">The time of the manual clock when the operation ended.</param>
	private sealed record Outcome(Exception? Failure, bool ShellStateKnown, TimeSpan Elapsed, TimeSpan EndedAt);
}
