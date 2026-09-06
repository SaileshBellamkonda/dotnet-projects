// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// The unit of the delay that a confirmed commit takes.
/// </summary>
/// <remarks>The platforms differ (IOS-XR reads seconds, Junos reads minutes), and sending the wrong unit rolls the change back far too early or leaves a trial change live far too long.</remarks>
public enum ConfirmUnit
{
	/// <summary>The platform has no confirmed commit.</summary>
	None = 0,

	/// <summary>The delay is a number of seconds.</summary>
	Seconds = 1,

	/// <summary>The delay is a number of minutes.</summary>
	Minutes = 2,
}
