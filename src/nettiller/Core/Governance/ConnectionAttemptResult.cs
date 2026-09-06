// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// How an attempt that an <see cref="IConnectionGuard"/> allowed ended, as <see cref="IConnectionGuard.ObserveAsync"/> reports it.
/// </summary>
/// <remarks>
/// <para>The numeric values are fixed, because a guard may store or compare them.</para>
/// </remarks>
public enum ConnectionAttemptResult
{
	/// <summary>The connection was opened.</summary>
	Connected = 0,

	/// <summary>The attempt reached the connect and it failed. <see cref="ConnectionAttemptOutcome.FailureKind"/> says how, and <see cref="ConnectionAttemptOutcome.IsDeviceRefusal"/> whether the device refused the credentials.</summary>
	Failed = 1,

	/// <summary>The caller canceled before the attempt ended: while a later guard decided, or while the connect was running. Nothing is known about what the device would have answered.</summary>
	Cancelled = 2,

	/// <summary>The attempt was allowed by this guard but never made, because a later guard refused it. A guard that reserved something for the attempt (the probe of a half-open breaker, a token) gives it back.</summary>
	NotAttempted = 3,
}
