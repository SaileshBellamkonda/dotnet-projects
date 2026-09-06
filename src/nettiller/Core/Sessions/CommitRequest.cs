// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Sessions;

/// <summary>
/// What a caller asks a commit to be: with a comment, as a trial that the device rolls back unless it is confirmed, or as a check that applies nothing.
/// </summary>
/// <remarks>
/// <para>
/// Passed to <see cref="DeviceSession.CommitAsync(CommitRequest, CancellationToken)"/>. The request says what the caller wants and not how the platform spells it: the commit line is built from
/// the <see cref="CommitSpec"/> of the platform, and a request the platform cannot honour (a comment on a platform without commit comments, a trial commit on a platform that has none) is refused
/// before anything is sent. A comment can hold a secret, so no failure quotes it.
/// </para>
/// <para>
/// The record is immutable, and a negative <see cref="Timeout"/> or a delay that is not positive throws an <see cref="ArgumentOutOfRangeException"/> where it is assigned, because a wait that
/// is refused after the commit line is written would fail as a read error instead of as an unknown commit outcome.
/// </para>
/// </remarks>
public sealed record CommitRequest
{
	/// <summary>Gets the comment of the commit.</summary>
	/// <value>A comment, or <see langword="null"/> (the default) or empty for none.</value>
	public string? Comment { get; init; }

	/// <summary>Gets the time to wait for each reply of the commit.</summary>
	/// <value>
	/// A non-negative duration, or <see langword="null"/> (the default) for <see cref="TimingSpec.CommitTimeout"/> of the platform. <see cref="TimeSpan.Zero"/> waits without a limit; a connection-wide
	/// read timeout override takes precedence over this value. When the wait elapses the outcome of the commit is unknown (<see cref="DeviceCommitOutcomeUnknownException"/>).
	/// </value>
	/// <exception cref="ArgumentOutOfRangeException">The value is negative; <see cref="ArgumentException.ParamName"/> is <c>Timeout</c>.</exception>
	public TimeSpan? Timeout
	{
		get;
		init
		{
			if (value is { } timeout)
			{
				ArgumentOutOfRangeException.ThrowIfLessThan(timeout, TimeSpan.Zero, nameof(Timeout));
			}

			field = value;
		}
	}

	/// <summary>Gets the delay after which the device rolls the commit back unless it is confirmed.</summary>
	/// <value>
	/// A positive duration, or <see langword="null"/> (the default) for an ordinary commit. The engine converts it to the unit of the platform (<see cref="CommitSpec.ConfirmUnit"/>) and rounds it up to a whole
	/// number of units, so a trial never ends sooner than asked; a delay the platform cannot take is refused before anything is sent.
	/// </value>
	/// <exception cref="ArgumentOutOfRangeException">The value is not positive; <see cref="ArgumentException.ParamName"/> is <c>ConfirmDelay</c>.</exception>
	public TimeSpan? ConfirmDelay
	{
		get;
		init
		{
			if (value is { } delay)
			{
				ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(delay, TimeSpan.Zero, nameof(ConfirmDelay));
			}

			field = value;
		}
	}

	/// <summary>Gets whether the commit only validates the candidate and applies nothing.</summary>
	/// <value><see langword="false"/> by default. A check cannot carry a comment or a delay.</value>
	public bool Check { get; init; }
}
