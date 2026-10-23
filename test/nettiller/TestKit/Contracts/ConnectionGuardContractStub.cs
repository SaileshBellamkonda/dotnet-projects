// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Contracts;

/// <summary>
/// The second guard of a scenario: it stands behind the guard under test in the chain and decides as the scenario tells it, so that the scenario can end an attempt that the guard under test allowed (a refusal that
/// comes later, a guard that fails, a decision that waits for the caller to cancel).
/// </summary>
/// <remarks>
/// The client asks the guards in registration order, so the guard under test has already allowed the attempt when the stub is asked. The stub learns outcomes and ignores them; <see cref="Observations"/> counts them, to show that
/// a guard that never allowed an attempt is never told about it.
/// </remarks>
internal sealed class ConnectionGuardContractStub : IConnectionGuard
{
	private int _observations;

	private volatile Func<ConnectionAttempt, CancellationToken, ValueTask<ConnectionGuardDecision>> _evaluate = static (_, _) => ValueTask.FromResult(ConnectionGuardDecision.Allow());

	/// <summary>Gets how many outcomes the stub was told.</summary>
	/// <value>The number of outcomes so far.</value>
	internal int Observations => Volatile.Read(ref _observations);

	/// <summary>Makes the stub decide with a function from now on.</summary>
	/// <param name="evaluate">The decision; it receives the attempt and the token of the caller.</param>
	internal void Decide(Func<ConnectionAttempt, CancellationToken, ValueTask<ConnectionGuardDecision>> evaluate)
	{
		ArgumentNullException.ThrowIfNull(evaluate);

		_evaluate = evaluate;
	}

	/// <summary>Makes the stub allow every attempt from now on.</summary>
	internal void Allow() => Decide(static (_, _) => ValueTask.FromResult(ConnectionGuardDecision.Allow()));

	/// <summary>Makes the stub refuse every attempt from now on.</summary>
	/// <param name="reasonCode">The reason code of the refusal.</param>
	internal void Refuse(string reasonCode) => Decide((_, _) => ValueTask.FromResult(ConnectionGuardDecision.Deny(reasonCode)));

	/// <inheritdoc/>
	public ValueTask<ConnectionGuardDecision> EvaluateAsync(ConnectionAttempt attempt, CancellationToken cancellationToken)
	{
		return _evaluate(attempt, cancellationToken);
	}

	/// <inheritdoc/>
	public ValueTask ObserveAsync(ConnectionAttempt attempt, ConnectionAttemptOutcome outcome)
	{
		_ = Interlocked.Increment(ref _observations);
		return ValueTask.CompletedTask;
	}
}
