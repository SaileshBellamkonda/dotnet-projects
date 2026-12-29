// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf.DTFx;

/// <summary>
/// How a confirmed apply with its read-back ended.
/// </summary>
public enum NetConfApplyWithVerificationOutcome
{
	/// <summary>The running configuration showed the change, and the commit is confirmed.</summary>
	Confirmed = 0,

	/// <summary>The change was not applied: the activity that applies it failed.</summary>
	NotApplied = 1,

	/// <summary>The read-back failed or did not show the change, and the commit was cancelled: the device reverted it.</summary>
	Cancelled = 2,

	/// <summary>The confirmation or the cancel failed. A commit that is still pending reverts at its timeout; read the device to learn which configuration is in effect.</summary>
	Unresolved = 3,
}
