// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Governance;

public sealed partial class ConnectionGuardContractSuiteTests
{
	/// <summary>A harness over a guard that allows every attempt and records how many were in flight at once, to show that the concurrency scenario overlaps its attempts.</summary>
	private sealed class OverlapRecordingHarness : IConnectionGuardContractHarness
	{
		private readonly OverlapRecordingGuard _guard = new();

		/// <inheritdoc/>
		public ConnectionGuardContractCapabilities Capabilities { get; } = new() { CanBeDrivenToRefusal = false };

		/// <inheritdoc/>
		public IConnectionGuard Guard => _guard;

		/// <inheritdoc/>
		public ManualTimeProvider Clock { get; } = new();

		/// <summary>Gets the most attempts that the guard allowed and was not yet told about.</summary>
		public int MostInFlight => _guard.MostInFlight;

		/// <inheritdoc/>
		public ValueTask DriveToRefusalAsync(ConnectionGuardContractDriver driver, string device, CancellationToken cancellationToken) => ValueTask.CompletedTask;

		/// <inheritdoc/>
		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}

	/// <summary>A guard that allows everything and keeps the high-water mark of the attempts it has allowed and not been told about.</summary>
	private sealed class OverlapRecordingGuard : IConnectionGuard
	{
		private int _inFlight;

		private int _most;

		/// <summary>Gets the most attempts in flight at the same moment.</summary>
		public int MostInFlight => Volatile.Read(ref _most);

		/// <inheritdoc/>
		public ValueTask<ConnectionGuardDecision> EvaluateAsync(ConnectionAttempt attempt, CancellationToken cancellationToken)
		{
			int now = Interlocked.Increment(ref _inFlight);
			int seen = Volatile.Read(ref _most);
			while (now > seen && Interlocked.CompareExchange(ref _most, now, seen) != seen)
			{
				seen = Volatile.Read(ref _most);
			}

			return ValueTask.FromResult(ConnectionGuardDecision.Allow());
		}

		/// <inheritdoc/>
		public ValueTask ObserveAsync(ConnectionAttempt attempt, ConnectionAttemptOutcome outcome)
		{
			_ = Interlocked.Decrement(ref _inFlight);
			return ValueTask.CompletedTask;
		}
	}
}
