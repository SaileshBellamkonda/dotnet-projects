// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Exceptions;

/// <summary>
/// What a failed operation did to the state of the device, as far as NetTiller can tell.
/// </summary>
/// <remarks>
/// <para>
/// It answers a different question than <see cref="NetTillerException.IsRetriable"/>. Retriability says whether repeating the operation can succeed; the impact says whether repeating it is
/// safe. A configuration retrieval that timed out is retriable (the device may answer next time) and has the impact <see cref="Unknown"/> (the request reached the device), so a caller that repeats operations which are not idempotent retries only
/// when the impact is <see cref="None"/>, and otherwise reads the device state back first. A failure after a command of the caller that was not declared as reading, a configuration line, a commit or a save was sent is not retriable.
/// </para>
/// </remarks>
public enum DeviceStateImpact
{
	/// <summary>The failure happened before anything was sent that could change the device, so repeating the operation cannot apply a change twice.</summary>
	None = 0,

	/// <summary>The device may or may not have changed: a request was written and the answer is missing or unusable. Read the state back before repeating a non-idempotent operation.</summary>
	Unknown = 1,

	/// <summary>The device is known to hold a change from the failed operation: for example lines that were accepted, or a commit that completed before a later step failed.</summary>
	Changed = 2,
}
