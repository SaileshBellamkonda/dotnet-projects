// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// How an attempt that an <see cref="IConnectionGuard"/> allowed ended: what a circuit breaker or a lockout guard learns from.
/// </summary>
/// <remarks>
/// <para>
/// The outcome says what happened and never why in words: it carries the category of a failure and whether the device refused the credentials, and no message, host or credential. The members are init-only and the type is
/// not positional, so a member can be added in a later release without breaking a caller that creates or copies outcomes.
/// </para>
/// </remarks>
public sealed record ConnectionAttemptOutcome
{
	/// <summary>Gets how the attempt ended.</summary>
	/// <value>The result of the attempt.</value>
	public required ConnectionAttemptResult Result { get; init; }

	/// <summary>Gets the category of the failure.</summary>
	/// <value>The category of the exception that ended the attempt, when <see cref="Result"/> is <see cref="ConnectionAttemptResult.Failed"/> and the exception is classified (an exception of NetTiller, or one that a failure classifier of the container knows); otherwise <see langword="null"/>.</value>
	public NetTillerFailureKind? FailureKind { get; init; }

	/// <summary>Gets whether the device itself refused the credentials it was given.</summary>
	/// <value><see langword="true"/> when the failure is a <see cref="DeviceAuthenticationException"/> with
	/// <see cref="DeviceAuthenticationException.IsDeviceRefusal"/> set, found in the exception or in the exceptions it
	/// wraps. This is the only failure that a lockout guard counts: a secret that could not be resolved, a login that timed
	/// out and a refusal by another guard are not.</value>
	public bool IsDeviceRefusal { get; init; }
}
