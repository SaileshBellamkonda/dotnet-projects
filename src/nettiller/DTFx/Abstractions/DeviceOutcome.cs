// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Identifies whether a per-device orchestration achieved its purpose.
/// </summary>
/// <remarks>
/// A device-level failure is reported as <see cref="Failed"/> together with an error code; it does not fault the
/// orchestration. Only unexpected infrastructure errors fault an orchestration.
/// </remarks>
public enum DeviceOutcome
{
	/// <summary>The operation completed and every step succeeded.</summary>
	Succeeded = 0,

	/// <summary>The operation failed; the result carries the <see cref="DeviceErrorCodes"/> value.</summary>
	Failed = 1,
}
