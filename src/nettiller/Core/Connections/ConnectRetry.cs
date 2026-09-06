// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// One repeat of a connect step.
/// </summary>
/// <remarks>
/// A plain struct, not a record: the text of a record lists every member, and the failure of an attempt can carry the address or the words of a device, which only the sanitized description of a failure may record. The text of a repeat
/// is the name of its type.
/// </remarks>
[SuppressMessage("Performance", "CA1815:Override equals and operator equals on value types", Justification = "A repeat is handed to an observer to record and is never compared; the failure it carries is an exception, which has no value equality.")]
public readonly struct ConnectRetry
{
	/// <summary>Initializes a new instance of the <see cref="ConnectRetry"/> struct.</summary>
	/// <param name="attempt">The number of the attempt that failed, from 1.</param>
	/// <param name="maxAttempts">The most attempts the step makes.</param>
	/// <param name="delay">How long the step waits before the next attempt.</param>
	/// <param name="failure">The failure of the attempt; only its sanitized description may be recorded.</param>
	/// <exception cref="ArgumentNullException"><paramref name="failure"/> is <see langword="null"/>.</exception>
	public ConnectRetry(int attempt, int maxAttempts, TimeSpan delay, Exception failure)
	{
		ArgumentNullException.ThrowIfNull(failure);

		Attempt = attempt;
		MaxAttempts = maxAttempts;
		Delay = delay;
		Failure = failure;
	}

	/// <summary>Gets the number of the attempt that failed.</summary>
	/// <value>The attempt, from 1.</value>
	public int Attempt { get; }

	/// <summary>Gets the most attempts the step makes.</summary>
	/// <value>The attempts the policy allows, above 1 for a step that repeats.</value>
	public int MaxAttempts { get; }

	/// <summary>Gets how long the step waits before the next attempt.</summary>
	/// <value>The wait; zero or more.</value>
	public TimeSpan Delay { get; }

	/// <summary>Gets the failure of the attempt.</summary>
	/// <value>The exception the attempt failed with; only its sanitized description may be recorded.</value>
	public Exception Failure { get; }
}
