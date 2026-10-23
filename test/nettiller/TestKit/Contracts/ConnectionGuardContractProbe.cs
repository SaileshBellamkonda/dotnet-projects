// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Contracts;

/// <summary>
/// The recorder that the connection guard scenarios put around the guard under test: it passes every call through and writes down what the guard was asked, what it answered, what it was told, and what it threw.
/// </summary>
/// <remarks>
/// <para>
/// The client hides all of this from a caller: a refusal ends the call, a guard that fails is replaced by a refusal, and what a guard is told after a failed connect is never seen. The recorder sits between the client and the
/// guard, so the scenarios can say what the guard did and not only what the call returned. It changes nothing: an answer, an exception and a cancellation of the guard reach the client as they are.
/// </para>
/// <para>
/// <see cref="ThrowAfterObserving"/> is the one change a scenario can ask for: after the guard has learned an outcome, the recorder throws, to show that a guard that fails while it learns does not change the result of the call.
/// </para>
/// </remarks>
/// <param name="inner">The guard under test.</param>
internal sealed class ConnectionGuardContractProbe(IConnectionGuard inner) : IConnectionGuard
{
	private readonly Lock _gate = new();

	private readonly List<ConnectionAttempt> _attempts = [];

	private readonly List<ConnectionGuardDecision?> _decisions = [];

	private readonly List<(ConnectionAttempt Attempt, ConnectionAttemptOutcome Outcome)> _outcomes = [];

	private readonly List<(string Member, Exception Failure)> _failures = [];

	/// <summary>Gets or sets the text of the exception that the recorder throws after the guard has learned an outcome; <see langword="null"/> throws nothing.</summary>
	/// <value>The message of the injected failure.</value>
	internal string? ThrowAfterObserving { get; set; }

	/// <summary>Gets a snapshot of the attempts the guard was asked about, in order.</summary>
	/// <value>The attempts.</value>
	internal IReadOnlyList<ConnectionAttempt> Attempts
	{
		get
		{
			lock (_gate)
			{
				return [.. _attempts];
			}
		}
	}

	/// <summary>Gets a snapshot of what the guard answered, in order; <see langword="null"/> for an answer of nothing. A guard that threw has no entry.</summary>
	/// <value>The decisions.</value>
	internal IReadOnlyList<ConnectionGuardDecision?> Decisions
	{
		get
		{
			lock (_gate)
			{
				return [.. _decisions];
			}
		}
	}

	/// <summary>Gets a snapshot of the outcomes the guard was told, in order, each with its attempt.</summary>
	/// <value>The outcomes.</value>
	internal IReadOnlyList<(ConnectionAttempt Attempt, ConnectionAttemptOutcome Outcome)> Outcomes
	{
		get
		{
			lock (_gate)
			{
				return [.. _outcomes];
			}
		}
	}

	/// <summary>Gets a snapshot of what the guard threw, in order, with the member it threw from. A cancellation that the guard answers to a cancelled token is not a failure.</summary>
	/// <value>The member (<c>EvaluateAsync</c> or <c>ObserveAsync</c>) and the exception.</value>
	internal IReadOnlyList<(string Member, Exception Failure)> Failures
	{
		get
		{
			lock (_gate)
			{
				return [.. _failures];
			}
		}
	}

	/// <summary>Forgets what was recorded, for a scenario that drives the guard to a state first and then looks at one call.</summary>
	internal void Clear()
	{
		lock (_gate)
		{
			_attempts.Clear();
			_decisions.Clear();
			_outcomes.Clear();
			_failures.Clear();
		}
	}

	/// <inheritdoc/>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The recorder writes down whatever the guard under test throws and rethrows it unchanged.")]
	public async ValueTask<ConnectionGuardDecision> EvaluateAsync(ConnectionAttempt attempt, CancellationToken cancellationToken)
	{
		lock (_gate)
		{
			_attempts.Add(attempt);
		}

		ConnectionGuardDecision? decision;
		try
		{
			decision = await inner.EvaluateAsync(attempt, cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception ex)
		{
			lock (_gate)
			{
				_failures.Add((nameof(IConnectionGuard.EvaluateAsync), ex));
			}

			throw;
		}

		lock (_gate)
		{
			_decisions.Add(decision);
		}

		return decision!;
	}

	/// <inheritdoc/>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The recorder writes down whatever the guard under test throws and rethrows it unchanged.")]
	public async ValueTask ObserveAsync(ConnectionAttempt attempt, ConnectionAttemptOutcome outcome)
	{
		lock (_gate)
		{
			_outcomes.Add((attempt, outcome));
		}

		try
		{
			await inner.ObserveAsync(attempt, outcome).ConfigureAwait(false);
		}
		catch (Exception ex)
		{
			lock (_gate)
			{
				_failures.Add((nameof(IConnectionGuard.ObserveAsync), ex));
			}

			throw;
		}

		if (ThrowAfterObserving is { } message)
		{
			throw new InvalidOperationException(message);
		}
	}
}
