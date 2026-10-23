// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// Tests of the connection guard at the client: a guard is asked once for every attempt to connect, after the lease of the device is taken and before the transport is created, learns how each attempt ended, and refuses an attempt
/// without creating a transport.
/// </summary>
/// <remarks>
/// <para>
/// The class is split: <c>ConnectionGuardTests.Client.cs</c> holds the calls of the client that connect (commands, probes, detections, leases, the pool), <c>ConnectionGuardTests.Chain.cs</c> the order of the guards, the
/// failure of a guard and what a guard is told, <c>ConnectionGuardTests.Transfer.cs</c> the transfers of files, <c>ConnectionGuardTests.Container.cs</c> the container, <c>ConnectionGuardTests.Verbs.cs</c> the verbs, and
/// <c>ConnectionGuardTests.Types.cs</c> the types of the contract.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class ConnectionGuardTests
{
	private const string DENIED_CODE = "guard.rate-limited";

	// The real-time bound of a test that waits for a call that a guard which hangs could hold: a call that is held fails the test at this bound instead of hanging it.
	private static readonly TimeSpan _hangBound = TimeSpan.FromSeconds(5);

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static DeviceTarget Target => ClientRig.Target;

	// A connect retry policy through the public seam of the core: the attempts the test asks for, and a wait of 100 milliseconds that doubles up to one second.
	private static TestConnectRetryPolicy Retry(int attempts) => TestConnectRetryPolicy.Backoff(attempts);

	private static void Pooled(NetTillerOptions options)
	{
		options.SessionPoolEnabled = true;
		options.SessionPoolIdleTimeout = TimeSpan.FromSeconds(10);
		options.SessionPoolMaxLifetime = TimeSpan.FromMinutes(5);
		options.MaxConcurrentSessionsPerDevice = 2;
	}

	/// <summary>A guard that records every attempt it was asked about and every outcome it was told, and answers with the functions it was given; without them it allows every attempt and learns silently.</summary>
	/// <param name="name">The name that the events of the guard carry.</param>
	/// <param name="events">The log that receives <c>name:evaluate</c> and <c>name:observe:Result</c>, or <see langword="null"/>.</param>
	private sealed class RecordingGuard(string name = "guard", EventLog? events = null) : IConnectionGuard
	{
		private readonly Lock _gate = new();

		private readonly List<ConnectionAttempt> _attempts = [];

		private readonly List<(ConnectionAttempt Attempt, ConnectionAttemptOutcome Outcome)> _outcomes = [];

		/// <summary>Gets or sets how the guard decides; <see langword="null"/> allows every attempt.</summary>
		public Func<ConnectionAttempt, CancellationToken, ValueTask<ConnectionGuardDecision>>? OnEvaluate { get; init; }

		/// <summary>Gets or sets what the guard does when it is told an outcome; <see langword="null"/> does nothing.</summary>
		public Func<ConnectionAttempt, ConnectionAttemptOutcome, ValueTask>? OnObserve { get; init; }

		/// <summary>Gets the attempts the guard was asked about, in order.</summary>
		public IReadOnlyList<ConnectionAttempt> Attempts
		{
			get
			{
				lock (_gate)
				{
					return [.. _attempts];
				}
			}
		}

		/// <summary>Gets the outcomes the guard was told, in order, with their attempts.</summary>
		public IReadOnlyList<(ConnectionAttempt Attempt, ConnectionAttemptOutcome Outcome)> Outcomes
		{
			get
			{
				lock (_gate)
				{
					return [.. _outcomes];
				}
			}
		}

		/// <summary>Creates a guard that refuses every attempt.</summary>
		/// <param name="refusal">Why it refuses.</param>
		/// <param name="code">The reason code.</param>
		/// <param name="name">The name of the guard.</param>
		/// <param name="events">The log of the events, or <see langword="null"/>.</param>
		/// <returns>The guard.</returns>
		public static RecordingGuard Denying(ConnectionRefusal refusal = ConnectionRefusal.Busy, string code = DENIED_CODE, string name = "guard", EventLog? events = null) =>
			new(name, events) { OnEvaluate = (_, _) => ValueTask.FromResult(ConnectionGuardDecision.Deny(code, refusal)) };

		/// <inheritdoc/>
		public ValueTask<ConnectionGuardDecision> EvaluateAsync(ConnectionAttempt attempt, CancellationToken cancellationToken)
		{
			lock (_gate)
			{
				_attempts.Add(attempt);
			}

			events?.Add($"{name}:evaluate");
			return OnEvaluate is null ? ValueTask.FromResult(ConnectionGuardDecision.Allow()) : OnEvaluate(attempt, cancellationToken);
		}

		/// <inheritdoc/>
		public ValueTask ObserveAsync(ConnectionAttempt attempt, ConnectionAttemptOutcome outcome)
		{
			lock (_gate)
			{
				_outcomes.Add((attempt, outcome));
			}

			events?.Add($"{name}:observe:{outcome.Result}");
			return OnObserve is null ? ValueTask.CompletedTask : OnObserve(attempt, outcome);
		}
	}
}
