// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// Why an <see cref="IConnectionGuard"/> refuses a connection, which decides the exception that the client raises for the refusal.
/// </summary>
/// <remarks>
/// <para>
/// A guard never throws its own refusal: it answers with a <see cref="ConnectionGuardDecision"/> and the client builds the exception, with fixed text that names neither the device nor a credential, so that the text of
/// a refusal cannot leak into a log or a report. The two reasons differ in what the caller may do next, and so in the exception.
/// </para>
/// <para>The numeric values are fixed, because a guard may store or compare them.</para>
/// </remarks>
public enum ConnectionRefusal
{
	/// <summary>The device, or the client, is not to be connected to now: a rate limit is used up, a circuit is open, a
	/// quota is spent. The client raises a <see cref="DeviceBusyException"/> (failure kind
	/// <see cref="NetTillerFailureKind.DeviceBusy"/>), which is retriable and which the connect retry does not
	/// repeat.</summary>
	Busy = 0,

	/// <summary>Connecting would go on using credentials that the device refused, and could lock the account. The client
	/// raises a <see cref="DeviceAuthenticationException"/> whose failure kind is
	/// <see cref="NetTillerFailureKind.LockoutGuard"/>; it is not retriable, and
	/// <see cref="DeviceAuthenticationException.IsDeviceRefusal"/> is <see langword="false"/> on it, because the device was
	/// not contacted.</summary>
	LockedOut = 1,
}
