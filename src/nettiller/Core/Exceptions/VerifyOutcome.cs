// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Exceptions;

/// <summary>
/// The result of reading device state back to check an operation, for example the configuration after a commit whose outcome was not reported.
/// </summary>
/// <remarks>
/// <para>
/// A verification that could not read the whole state must not claim success or failure: output that was cut at the output limit (<see cref="DeviceOutputLimitExceededException"/>, or a
/// truncated read) proves nothing in either direction, so it yields <see cref="Unverifiable"/>. A guard that refuses to proceed on <see cref="Mismatch"/> must decide explicitly what it does on
/// <see cref="Unverifiable"/>; the safe default is to treat it as not verified.
/// </para>
/// <para>
/// This type is a result value, not a property of <see cref="NetTillerException"/>: a verification that ran and changed what is known about the device is reflected in
/// <see cref="NetTillerException.DeviceStateImpact"/> by the code that ran it.
/// </para>
/// </remarks>
public enum VerifyOutcome
{
	/// <summary>The state that was read matches what the operation should have produced.</summary>
	Verified = 0,

	/// <summary>The state could not be read completely or reliably enough to decide (truncated output, a read that failed, a platform that cannot display it).</summary>
	Unverifiable = 1,

	/// <summary>The state was read completely and differs from what the operation should have produced.</summary>
	Mismatch = 2,
}
