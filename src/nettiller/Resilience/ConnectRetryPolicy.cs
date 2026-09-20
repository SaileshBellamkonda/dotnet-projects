// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Resilience;

/// <summary>
/// The connect retry policy of this package: repeats a retriable failure of the connection, as <see cref="ConnectRetryOptions"/> describes, and reports each repeat as telemetry.
/// </summary>
/// <remarks>
/// <para>
/// Whether a failure is transient is data on the failure (<see cref="NetTillerException.IsRetriable"/> and <see cref="NetTillerException.FailureKind"/>, read from the first NetTiller failure of an aggregate or of a chain of
/// inner exceptions); the policy has no table of its own. A failure of a library under NetTiller, which is not a NetTiller failure, is classified by the failure classifiers of the container when there are any
/// (<see cref="FailureClassifierChain"/>), and is not transient when none knows it. Only a failure of the connection (<see cref="NetTillerFailureKind.ConnectFailed"/> and <see cref="NetTillerFailureKind.ConnectTimeout"/>) is
/// repeated: a read that timed out while the session was prepared is retriable by the failure table but happens after the login, and repeating it repeats the login.
/// </para>
/// <para>
/// The policy only answers questions; the loop belongs to the client. The options are copied when the policy is created. The observer the policy creates (<see cref="CreateObserver"/>) counts each repeat in the retry
/// counter, adds it to the connect span and logs it, so the retry telemetry exists exactly while this policy runs.
/// </para>
/// </remarks>
internal sealed class ConnectRetryPolicy : IConnectRetryPolicy
{
	private readonly int _maxAttempts;

	private readonly TimeSpan _initialDelay;

	private readonly TimeSpan _maxDelay;

	private readonly double _jitter;

	private readonly FailureClassifierChain _classifiers;

	private readonly Func<double> _random;

	/// <summary>Initializes a new instance of the <see cref="ConnectRetryPolicy"/> class.</summary>
	/// <param name="options">The options; they are copied.</param>
	/// <param name="classifiers">The failure classifiers of the container, or <see langword="null"/> for none.</param>
	/// <param name="random">Gives a number from 0 up to, but not including, 1; <see langword="null"/> for <see cref="Random.Shared"/>. A test passes a fixed one.</param>
	/// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
	internal ConnectRetryPolicy(ConnectRetryOptions options, FailureClassifierChain? classifiers = null, Func<double>? random = null)
	{
		ArgumentNullException.ThrowIfNull(options);

		_maxAttempts = Math.Clamp(options.MaxAttempts, 1, ConnectRetryOptions.MAX_ATTEMPTS_LIMIT);
		_initialDelay = options.InitialDelay;
		_maxDelay = options.MaxDelay;
		_jitter = Math.Clamp(options.JitterPercent, 0, 100) / 100.0;
		_classifiers = classifiers ?? new FailureClassifierChain([]);
		_random = random ?? Random.Shared.NextDouble;
	}

	/// <inheritdoc/>
	public int MaxAttempts => _maxAttempts;

	/// <inheritdoc/>
	/// <remarks>Never a cancellation, a failure that is not classified, or a failure after the login.</remarks>
	/// <exception cref="ArgumentNullException"><paramref name="exception"/> is <see langword="null"/>.</exception>
	public bool IsTransient(Exception exception)
	{
		ArgumentNullException.ThrowIfNull(exception);

		return exception is not OperationCanceledException
			&& _classifiers.ClassifyTree(exception) is { IsRetriable: true, Kind: NetTillerFailureKind.ConnectFailed or NetTillerFailureKind.ConnectTimeout };
	}

	/// <inheritdoc/>
	/// <remarks>The initial delay doubled for each attempt after the first, at most the maximum delay, shortened by a random share of up to the jitter. The failure does not change the delay.</remarks>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="attempt"/> is less than 1.</exception>
	public TimeSpan DelayAfter(int attempt, Exception failure)
	{
		ArgumentOutOfRangeException.ThrowIfLessThan(attempt, 1);

		double doubled = _initialDelay.TotalMilliseconds * Math.Pow(2, Math.Min(attempt - 1, 30));
		double bounded = Math.Min(doubled, _maxDelay.TotalMilliseconds);
		double cut = Math.Clamp(_random(), 0, 1) * _jitter;
		return TimeSpan.FromMilliseconds(bounded * (1 - cut));
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="telemetry"/> or <paramref name="deviceType"/> is <see langword="null"/>.</exception>
	public IConnectRetryObserver? CreateObserver(NetTillerTelemetry telemetry, string deviceType, Activity? span, ILogger? logger)
	{
		ArgumentNullException.ThrowIfNull(telemetry);
		ArgumentNullException.ThrowIfNull(deviceType);

		return new ConnectRetryTelemetry(telemetry, deviceType, span, logger);
	}
}
